using System.Numerics;
using Content.Shared._BlackM.WalkBob;
using Content.Shared._BlackM.Rappel;
using Content.Shared.Damage.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Standing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.WalkBob;

public sealed partial class WalkBobSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private const float KickCooldown = 0.05f;
    private const float FallbackSprintThreshold = 3.5f;
    private const float SpringStep = 1f / 120f;
    private const float CullDistance = 24f;
    private const float TeleportDistance = 2f;

    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<InputMoverComponent> _moverQuery;
    private EntityQuery<StaminaComponent> _staminaQuery;
    private EntityQuery<MovementSpeedModifierComponent> _speedQuery;
    private EntityQuery<PullableComponent> _pullableQuery;
    private EntityQuery<BuckleComponent> _buckleQuery;
    private EntityQuery<MobStateComponent> _mobStateQuery;
    private EntityQuery<RappellingComponent> _rappelQuery;

    public override void Initialize()
    {
        base.Initialize();

        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _moverQuery = GetEntityQuery<InputMoverComponent>();
        _staminaQuery = GetEntityQuery<StaminaComponent>();
        _speedQuery = GetEntityQuery<MovementSpeedModifierComponent>();
        _pullableQuery = GetEntityQuery<PullableComponent>();
        _buckleQuery = GetEntityQuery<BuckleComponent>();
        _mobStateQuery = GetEntityQuery<MobStateComponent>();
        _rappelQuery = GetEntityQuery<RappellingComponent>();
        UpdatesBefore.Add(typeof(Content.Client._BlackM.Rappel.RappelSystem));

        _overlays.AddOverlay(new WalkBobOverlay(this));
        SubscribeLocalEvent<WalkBobComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<GunComponent, GunShotEvent>(OnGunShot);
        SubscribeNetworkEvent<MuzzleFlashEvent>(OnMuzzleFlash);
        SubscribeLocalEvent<PickupReachEvent>(OnPickupReach);
    }

    public override void Shutdown()
    {
        EndDraw();
        _poses.Clear();
        _overlays.RemoveOverlay<WalkBobOverlay>();
        base.Shutdown();
    }

    private void OnShutdown(EntityUid uid, WalkBobComponent component, ComponentShutdown args)
    {
        for (var i = _drawn.Count - 1; i >= 0; i--)
        {
            if (_drawn[i].Uid != uid)
                continue;

            _drawn[i].Restore();
            _drawn.RemoveAt(i);
        }

        ResetMotion(uid, component);
    }

    private void OnPickupReach(PickupReachEvent ev)
    {
        EntityUid? best = null;
        var bestDist = 0.5f;

        var query = EntityQueryEnumerator<WalkBobComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != ev.MapId)
                continue;

            var dist = (_transform.GetWorldPosition(xform) - ev.To).Length();
            if (dist >= bestDist)
                continue;

            best = uid;
            bestDist = dist;
        }

        if (best is { } user)
            Reach(user, ev.To, ev.From);
    }

    public void Reach(EntityUid user, Vector2 userWorldPos, Vector2 targetWorldPos)
    {
        if (!TryComp<WalkBobComponent>(user, out var bob) || !CanAnimate(user))
            return;

        var dir = WorldToScreen(new MapCoordinates(userWorldPos, Transform(user).MapID), targetWorldPos - userWorldPos);
        bob.ReachDirection = dir.LengthSquared() > 0.0225f ? Vector2.Normalize(dir) : Vector2.Zero;
        bob.ReachTimeLeft = bob.ReachDuration;
    }

    public void Throw(EntityUid user, Vector2 worldDir)
    {
        if (!TryComp<WalkBobComponent>(user, out var bob) || !CanAnimate(user))
            return;

        var dir = WorldToScreen(_transform.GetMapCoordinates(user), worldDir);
        if (dir.LengthSquared() < 0.0001f)
            return;

        bob.ThrowDirection = Vector2.Normalize(dir);
        bob.ThrowTimeLeft = bob.ThrowDuration;
    }

    private void OnGunShot(EntityUid gunUid, GunComponent gun, ref GunShotEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        var user = args.User;
        if (!HasComp<WalkBobComponent>(user))
            return;

        var dir = Vector2.Zero;
        if (gun.ShootCoordinates is { } coords && coords.IsValid(EntityManager))
            dir = _transform.ToMapCoordinates(coords).Position - _transform.GetMapCoordinates(user).Position;

        if (dir.LengthSquared() < 0.0001f)
            dir = FacingVector(user);

        Kick(user, Vector2.Normalize(dir), GunStrength(gun));
    }

    private void OnMuzzleFlash(MuzzleFlashEvent ev)
    {
        var gun = GetEntity(ev.Uid);
        if (!Exists(gun))
            return;

        var user = Transform(gun).ParentUid;
        if (!HasComp<WalkBobComponent>(user))
            return;

        var strength = TryComp<GunComponent>(gun, out var gunComp) ? GunStrength(gunComp) : 1f;
        Kick(user, FacingVector(user), strength);
    }

    private static float GunStrength(GunComponent gun)
    {
        var recoil = Math.Clamp(gun.CameraRecoilScalarModified, 0.5f, 1.5f);
        var rate = gun.FireRateModified > 0.01f ? gun.FireRateModified : gun.FireRate;
        var rateFactor = rate > 0.01f ? Math.Clamp(MathF.Sqrt(4f / rate), 0.6f, 1.2f) : 1f;
        return recoil * rateFactor;
    }

    private void Kick(EntityUid user, Vector2 worldDir, float strength)
    {
        if (!TryComp<WalkBobComponent>(user, out var bob) || !CanAnimate(user))
            return;

        if (_timing.CurTime < bob.NextKickTime)
            return;
        bob.NextKickTime = _timing.CurTime + TimeSpan.FromSeconds(KickCooldown);

        var dir = WorldToScreen(_transform.GetMapCoordinates(user), worldDir);
        if (dir.LengthSquared() < 0.0001f)
            return;
        dir = Vector2.Normalize(dir);

        var boost = MathF.Tau * bob.RecoilReturn * MathF.E;
        bob.RecoilVelocity -= dir * bob.RecoilKick * strength * boost;
        bob.RecoilRotationVelocity += dir.X * bob.RecoilTilt * strength * boost;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        EndDraw();
        _poses.Clear();

        var dt = Math.Clamp(frameTime, 0.0001f, 0.1f);

        var eye = _eye.CurrentEye;
        var eyePos = eye.Position;
        var cull = CullDistance * MathF.Max(1f, MathF.Max(eye.Zoom.X, eye.Zoom.Y));
        var cullSq = cull * cull;

        var query = EntityQueryEnumerator<WalkBobComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var bob, out var sprite, out var xform))
            UpdateBob(uid, bob, sprite, xform, dt, eyePos, cullSq);
    }

    internal void UpdateBob(EntityUid uid, WalkBobComponent bob, SpriteComponent sprite, TransformComponent xform,
        float dt, MapCoordinates eyePos, float cullSq)
    {
        if (!sprite.Visible || xform.MapID != eyePos.MapId)
        {
            ResetMotion(uid, bob);
            return;
        }

        var mapCoords = _transform.GetMapCoordinates(uid, xform);
        if (Vector2.DistanceSquared(mapCoords.Position, eyePos.Position) > cullSq ||
            !CanAnimate(uid) ||
            bob.LastPosition is { } previous &&
            (previous.MapId != mapCoords.MapId ||
             Vector2.DistanceSquared(previous.Position, mapCoords.Position) > TeleportDistance * TeleportDistance))
        {
            ResetMotion(uid, bob);
            return;
        }

        bob.LastPosition = mapCoords;
        var k = 1f - MathF.Exp(-bob.Smoothing * dt);

        var velocity = Vector2.Zero;
        var sprinting = false;
        if (bob.VisualSpeedOverride is { } over)
        {
            velocity = WorldToScreen(mapCoords, FacingVector(uid)) * over;
        }
        else if (IsSelfMoving(uid) && _physicsQuery.TryComp(uid, out var physics))
        {
            var parentRot = xform.ParentUid.IsValid() ? _transform.GetWorldRotation(xform.ParentUid) : Angle.Zero;
            velocity = WorldToScreen(mapCoords, parentRot.RotateVec(physics.LinearVelocity));
            sprinting = _moverQuery.TryComp(uid, out var mover) && mover.Sprinting && mover.HasDirectionalMovement;
        }

        var speed = velocity.Length();
        if (speed > bob.MaxAnimatedSpeed)
        {
            velocity = Vector2.Zero;
            speed = 0f;
        }

        var moving = speed > bob.MinSpeedThreshold;
        var gait = moving ? GetGait(uid, bob, speed, sprinting) : 0f;

        bob.ActiveWeight = Lerp(bob.ActiveWeight, 1f, k);
        bob.MoveWeight = Lerp(bob.MoveWeight, moving ? 1f : 0f, k);
        bob.RunWeight = Lerp(bob.RunWeight, gait, k);

        if (moving)
            bob.Phase = (bob.Phase + speed * dt * bob.PhasePerMeter * Lerp(1f, bob.RunStrideMult, bob.RunWeight)) % MathF.Tau;
        else if (bob.MoveWeight < 0.02f)
            bob.Phase = 0f;

        var kick = 0f;
        if (moving != bob.WasMoving)
            kick = bob.SquashStartStop * (moving ? 1f : 0.5f + 0.5f * bob.RunWeight);
        bob.WasMoving = moving;
        bob.SquashVelocity += kick * MathF.Tau * bob.SquashFrequency;
        Spring(ref bob.Squash, ref bob.SquashVelocity, 0f, bob.SquashFrequency, bob.SquashDamping, dt);
        var stepWave = 0.5f - 0.5f * MathF.Cos(2f * bob.Phase);
        var stepSquash = Lerp(bob.SquashWalk, bob.SquashRun, bob.RunWeight) * bob.MoveWeight * (stepWave - 0.3f);
        var totalSquash = Math.Clamp(bob.Squash + stepSquash, -bob.SquashMax * 0.5f, bob.SquashMax);

        if (gait > 0.5f)
            bob.Exertion = MathF.Min(1f, bob.Exertion + dt * (gait - 0.4f) / 0.6f / MathF.Max(bob.ExertionBuildTime, 0.01f));
        else
            bob.Exertion = MathF.Max(0f, bob.Exertion - dt / MathF.Max(bob.ExertionRecoverTime, 0.01f));

        var exertion = bob.Exertion;
        if (_staminaQuery.TryComp(uid, out var stamina) && stamina.CritThreshold > 0f)
            exertion = MathF.Max(exertion, Math.Clamp(stamina.StaminaDamage / stamina.CritThreshold * bob.StaminaExertion, 0f, 1f));

        if (!bob.BreathSeeded)
        {
            bob.BreathPhase = uid.Id * 0.7f % MathF.Tau;
            bob.BreathSeeded = true;
        }

        bob.BreathPhase = (bob.BreathPhase + Lerp(bob.BreathRate, bob.BreathRateExerted, exertion) * dt) % MathF.Tau;

        var omega = MathF.Tau * bob.RecoilReturn;
        CriticalSpring(ref bob.RecoilOffset.X, ref bob.RecoilVelocity.X, omega, dt);
        CriticalSpring(ref bob.RecoilOffset.Y, ref bob.RecoilVelocity.Y, omega, dt);
        CriticalSpring(ref bob.RecoilRotation, ref bob.RecoilRotationVelocity, omega, dt);

        if (bob.RecoilOffset.LengthSquared() > bob.RecoilMax * bob.RecoilMax)
            bob.RecoilOffset = Vector2.Normalize(bob.RecoilOffset) * bob.RecoilMax;

        var reach = 0f;
        if (bob.ReachTimeLeft > 0f)
        {
            bob.ReachTimeLeft = MathF.Max(0f, bob.ReachTimeLeft - dt);
            var u = 1f - bob.ReachTimeLeft / MathF.Max(bob.ReachDuration, 0.01f);
            reach = MathF.Sin(MathF.PI * MathF.Pow(u, 0.6f)) * bob.ActiveWeight;
        }

        var swing = 0f;
        if (bob.ThrowTimeLeft > 0f)
        {
            bob.ThrowTimeLeft = MathF.Max(0f, bob.ThrowTimeLeft - dt);
            var u = 1f - bob.ThrowTimeLeft / MathF.Max(bob.ThrowDuration, 0.01f);
            swing = MathF.Sin(MathF.PI * MathF.Pow(u, 0.35f)) * bob.ActiveWeight;
        }

        var w = bob.MoveWeight;
        var squash = totalSquash * bob.ActiveWeight;

        var bp = bob.BreathPhase;
        var breath = 0.5f - 0.5f * MathF.Cos(bp + 0.35f * MathF.Sin(bp));
        var breathAmp = Lerp(bob.BreathAmplitude, bob.BreathAmplitudeExerted, exertion)
                        * Lerp(1f, bob.BreathWhileMoving, w) * bob.ActiveWeight;

        var scaleY = (1f + breath * breathAmp) * (1f - squash) * (1f - bob.ReachDip * reach);
        var scaleX = (1f + breath * breathAmp * 0.25f) * (1f + squash * 0.6f);

        var rotDeg = bob.RecoilRotation
                     - bob.ReachDirection.X * bob.ReachAngle * reach
                     - bob.ThrowDirection.X * bob.ThrowAngle * swing;
        rotDeg = Math.Clamp(rotDeg, -bob.MaxRotation, bob.MaxRotation);

        var theta = rotDeg * MathF.PI / 180f;
        var foot = bob.FootOffset * scaleY;

        var offset = bob.RecoilOffset
                     + bob.ReachDirection * bob.ReachShift * reach
                     + bob.ThrowDirection * bob.ThrowShift * swing
                     + new Vector2(
                         -foot * MathF.Sin(theta),
                         -bob.FootOffset + foot * MathF.Cos(theta));

        _poses[uid] = new Pose(sprite, bob, mapCoords.MapId, new Vector2(scaleX, scaleY), offset, theta);
    }

    private float GetGait(EntityUid uid, WalkBobComponent bob, float speed, bool sprinting)
    {
        if (sprinting)
            return 1f;

        var walk = 2.5f;
        var run = FallbackSprintThreshold + 1f;
        if (_speedQuery.TryComp(uid, out var mod))
        {
            walk = mod.CurrentWalkSpeed;
            run = mod.CurrentSprintSpeed;
        }

        if (bob.SprintSpeedThreshold is { } threshold)
            run = threshold;

        if (run <= walk * 1.05f)
            return Math.Clamp(speed / MathF.Max(run, 0.1f), 0f, 1f) * 0.6f;

        var gait = Math.Clamp((speed - walk) / (run - walk), 0f, 1f) * 0.6f;
        if (speed > run * 1.1f)
            gait = MathF.Max(gait, 0.6f + 0.4f * Math.Clamp((speed - run) / MathF.Max(run * 0.35f, 0.1f), 0f, 1f));

        return gait;
    }

    private bool IsSelfMoving(EntityUid uid)
    {
        return !_pullableQuery.TryComp(uid, out var pullable) || !pullable.BeingPulled;
    }

    private bool CanAnimate(EntityUid uid)
    {
        if (_mobStateQuery.TryComp(uid, out var mobState) && mobState.CurrentState != MobState.Alive)
            return false;

        if (_buckleQuery.TryComp(uid, out var buckle) && buckle.Buckled)
            return false;

        if (_rappelQuery.TryComp(uid, out var rappel) && rappel.LifeStage <= ComponentLifeStage.Running)
            return false;

        return !_standing.IsDown(uid);
    }

    private void ResetMotion(EntityUid uid, WalkBobComponent bob)
    {
        _poses.Remove(uid);
        bob.LastPosition = null;
        bob.ActiveWeight = 0f;
        bob.MoveWeight = 0f;
        bob.RunWeight = 0f;
        bob.Phase = 0f;
        bob.WasMoving = false;
        bob.Squash = 0f;
        bob.SquashVelocity = 0f;
        bob.Exertion = 0f;
        bob.RecoilOffset = Vector2.Zero;
        bob.RecoilVelocity = Vector2.Zero;
        bob.RecoilRotation = 0f;
        bob.RecoilRotationVelocity = 0f;
        bob.NextKickTime = TimeSpan.Zero;
        bob.ReachDirection = Vector2.Zero;
        bob.ThrowDirection = Vector2.Zero;
        bob.ReachTimeLeft = 0f;
        bob.ThrowTimeLeft = 0f;
    }

    private static void Spring(ref float x, ref float v, float target, float frequency, float damping, float dt)
    {
        var w = MathF.Tau * frequency;
        var steps = Math.Max(1, (int) MathF.Ceiling(dt / SpringStep));
        var h = dt / steps;

        for (var i = 0; i < steps; i++)
        {
            var acc = -w * w * (x - target) - 2f * damping * w * v;
            v += acc * h;
            x += v * h;
        }
    }

    private static void CriticalSpring(ref float x, ref float v, float omega, float dt)
    {
        var steps = Math.Max(1, (int) MathF.Ceiling(dt / SpringStep));
        var h = dt / steps;

        for (var i = 0; i < steps; i++)
        {
            var acc = -omega * omega * x - 2f * omega * v;
            v += acc * h;
            x += v * h;
        }

        if (MathF.Abs(x) < 1e-5f && MathF.Abs(v) < 1e-4f)
        {
            x = 0f;
            v = 0f;
        }
    }

    private Vector2 WorldToScreen(MapCoordinates origin, Vector2 worldVec)
    {
        var length = worldVec.Length();
        if (length < 1e-5f)
            return Vector2.Zero;

        if (origin.MapId != _eye.CurrentEye.Position.MapId)
            return (-_eye.CurrentEye.Rotation).RotateVec(worldVec);

        var a = _eye.MapToScreen(origin).Position;
        var b = _eye.MapToScreen(new MapCoordinates(origin.Position + worldVec / length, origin.MapId)).Position;
        var screen = new Vector2(b.X - a.X, a.Y - b.Y);

        return screen.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(screen) * length;
    }

    private Vector2 FacingVector(EntityUid uid)
    {
        return _transform.GetWorldRotation(uid).GetDir().ToVec();
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
