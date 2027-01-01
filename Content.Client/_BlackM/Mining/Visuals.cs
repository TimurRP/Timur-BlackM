using System.Numerics;
using Content.Shared.Mobs.Systems;
using Content.Shared._BlackM.Mining;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp.PixelFormats;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._BlackM.Mining;

public sealed partial class BMAntlionVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<BMAntlionAnimEvent>(OnAnim);
    }

    private void OnAnim(BMAntlionAnimEvent ev)
    {
        var uid = GetEntity(ev.Antlion);
        if (!TryComp<BMAntlionComponent>(uid, out var comp) || !TryComp<SpriteComponent>(uid, out var sprite)
            || !_mobState.IsAlive(uid))
            return;

        if (comp.Playing == BMAntlionAnim.Scream && ev.Anim != BMAntlionAnim.Scream)
            return;

        var (state, length) = ev.Anim switch
        {
            BMAntlionAnim.Attack => (comp.AttackState, comp.AttackLength),
            BMAntlionAnim.Spit => (comp.SpitState, comp.SpitLength),
            _ => (comp.ScreamState, comp.ScreamLength),
        };

        Entity<SpriteComponent?> ent = (uid, sprite);
        if (!_sprite.LayerMapTryGet(ent, comp.ActionLayer, out var actionLayer, false) ||
            _sprite.LayerGetEffectiveRsi(ent, actionLayer)?.TryGetState(state, out _) != true)
            return;

        _sprite.LayerSetRsiState(ent, comp.ActionLayer, state);
        _sprite.LayerSetAutoAnimated(ent, comp.ActionLayer, true);
        _sprite.LayerSetAnimationTime(ent, comp.ActionLayer, 0f);
        _sprite.LayerSetVisible(ent, comp.ActionLayer, true);

        if (_sprite.LayerMapTryGet(ent, comp.ActionGlowLayer, out var glowLayer, false))
        {
            var glowState = state + comp.GlowSuffix;
            var hasGlow = _sprite.LayerGetEffectiveRsi(ent, glowLayer)?.TryGetState(glowState, out _) == true;
            if (hasGlow)
            {
                _sprite.LayerSetRsiState(ent, comp.ActionGlowLayer, glowState);
                _sprite.LayerSetAutoAnimated(ent, comp.ActionGlowLayer, true);
                _sprite.LayerSetAnimationTime(ent, comp.ActionGlowLayer, 0f);
            }

            _sprite.LayerSetVisible(ent, comp.ActionGlowLayer, hasGlow);
        }

        SetMovementVisible(ent, comp, false);

        comp.Playing = ev.Anim;
        comp.PlayingEnd = _timing.RealTime + TimeSpan.FromSeconds(length);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.RealTime;
        var query = EntityQueryEnumerator<BMAntlionComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var comp, out var sprite))
        {
            if (comp.Playing == null)
                continue;

            if (now < comp.PlayingEnd && _mobState.IsAlive(uid))
                continue;

            Finish((uid, sprite), comp);
        }
    }

    private void Finish(Entity<SpriteComponent?> ent, BMAntlionComponent comp)
    {
        comp.Playing = null;

        if (_sprite.LayerMapTryGet(ent, comp.ActionLayer, out _, false))
            _sprite.LayerSetVisible(ent, comp.ActionLayer, false);
        if (_sprite.LayerMapTryGet(ent, comp.ActionGlowLayer, out _, false))
            _sprite.LayerSetVisible(ent, comp.ActionGlowLayer, false);

        SetMovementVisible(ent, comp, true);
    }

    private void SetMovementVisible(Entity<SpriteComponent?> ent, BMAntlionComponent comp, bool visible)
    {
        SetMovementLayerVisible(ent, comp.BaseLayer, visible);
        SetMovementLayerVisible(ent, comp.GlowLayer, visible);
    }

    private void SetMovementLayerVisible(Entity<SpriteComponent?> ent, string key, bool visible)
    {
        if (!_sprite.LayerMapTryGet(ent, key, out _, false))
            return;
        _sprite.LayerSetVisible(ent, key, visible);

        if (visible)
            _sprite.LayerSetAutoAnimated(ent, key, true);
    }
}

public sealed partial class BMMineCageVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string CloneProto = "ClientsideClone";
    private const float StepOutTime = 0.35f;
    private const float StepOutHop = 0.12f;

    private sealed class RideVisual
    {
        public EntityUid Car;
        public EntityUid Front;

        public EntityUid? Mask;
        public string? FrontState;
        public readonly Dictionary<EntityUid, RiderClone> Riders = new();
    }

    private sealed class RiderClone
    {
        public EntityUid Clone;
        public Vector2 BaseOffset;
        public Vector2 BaseScale;
        public Color BaseColor;
    }

    private sealed class StepOut
    {
        public EntityUid Rider;
        public RiderClone Clone = default!;
        public TimeSpan Start;
        public Vector2 FromOffset;
        public bool Started;
    }

    private readonly Dictionary<EntityUid, RideVisual> _rides = new();
    private readonly List<StepOut> _stepOuts = new();
    private readonly Dictionary<EntityUid, List<(EntityUid Rider, Vector2 Slot)>> _ridersByCage = new();
    private readonly Stack<List<(EntityUid Rider, Vector2 Slot)>> _riderLists = new();
    private readonly List<EntityUid> _toRemove = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMMineRiderStartedEvent>(OnRiderStarted);
        SubscribeLocalEvent<BMMineRiderStoppedEvent>(OnRiderStopped);
        SubscribeLocalEvent<BMMineCageComponent, ComponentShutdown>(OnCageShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var ride in _rides.Values)
            DeleteRide(ride);
        _rides.Clear();
        foreach (var step in _stepOuts)
            QueueDel(step.Clone.Clone);
        _stepOuts.Clear();
        _ridersByCage.Clear();
        _riderLists.Clear();
    }

    private void OnRiderStarted(ref BMMineRiderStartedEvent args)
    {
        var uid = args.Rider;
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.SetVisible((uid, sprite), false);
    }

    private void OnRiderStopped(ref BMMineRiderStoppedEvent args)
    {
        var uid = args.Rider;

        foreach (var ride in _rides.Values)
        {
            if (!ride.Riders.Remove(uid, out var clone))
                continue;

            _stepOuts.Add(new StepOut
            {
                Rider = uid,
                Clone = clone,
                Start = _timing.CurTime,
            });
            return;
        }

        ShowRider(uid);
    }

    private void ShowRider(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || HasComp<BMMineRiderComponent>(uid) && Comp<BMMineRiderComponent>(uid).LifeStage <= ComponentLifeStage.Running)
            return;

        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.SetVisible((uid, sprite), true);
    }

    private RiderClone? MakeRiderClone(EntityUid rider, EntityCoordinates coords)
    {
        if (!TryComp<SpriteComponent>(rider, out var source))
            return null;

        var clone = Spawn(CloneProto, coords);
        var sprite = EnsureComp<SpriteComponent>(clone);
        _sprite.CopySprite((rider, source), (clone, sprite));
        _sprite.SetVisible((clone, sprite), true);
        _transform.SetLocalRotationNoLerp(clone, Angle.Zero);

        return new RiderClone
        {
            Clone = clone,
            BaseOffset = sprite.Offset,
            BaseScale = sprite.Scale,
            BaseColor = sprite.Color,
        };
    }

    private void OnCageShutdown(EntityUid uid, BMMineCageComponent comp, ComponentShutdown args)
    {
        if (_rides.Remove(uid, out var ride))
            DeleteRide(ride);
    }

    private void DeleteRide(RideVisual ride)
    {
        QueueDel(ride.Car);
        QueueDel(ride.Front);
        if (ride.Mask is { } mask)
            QueueDel(mask);
        foreach (var (rider, clone) in ride.Riders)
        {
            QueueDel(clone.Clone);
            ShowRider(rider);
        }

        ride.Riders.Clear();
    }

    private RideVisual MakeRide(BMMineCageComponent cage, EntityCoordinates coords)
    {
        var ride = new RideVisual
        {
            Car = Spawn(CloneProto, coords),
            Front = Spawn(CloneProto, coords),
        };

        var car = EnsureComp<SpriteComponent>(ride.Car);
        foreach (var state in cage.CarStates)
            _sprite.AddLayer((ride.Car, car), new SpriteSpecifier.Rsi(cage.Rsi, state));
        _sprite.SetDrawDepth((ride.Car, car), (int) DrawDepth.BelowMobs);

        var front = EnsureComp<SpriteComponent>(ride.Front);
        _sprite.AddLayer((ride.Front, front), new SpriteSpecifier.Rsi(cage.Rsi, cage.GateState));
        _sprite.SetDrawDepth((ride.Front, front), (int) DrawDepth.OverMobs);

        if (cage.Top && cage.MaskState is { } maskState)
        {
            var maskUid = Spawn(CloneProto, coords);
            var mask = EnsureComp<SpriteComponent>(maskUid);
            _sprite.AddLayer((maskUid, mask), new SpriteSpecifier.Rsi(cage.Rsi, maskState));
            _sprite.SetDrawDepth((maskUid, mask), (int) DrawDepth.Overdoors);
            ride.Mask = maskUid;
        }

        return ride;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;

        foreach (var list in _ridersByCage.Values)
        {
            list.Clear();
            _riderLists.Push(list);
        }
        _ridersByCage.Clear();
        var riders = EntityQueryEnumerator<BMMineRiderComponent, TransformComponent>();
        while (riders.MoveNext(out var uid, out var rider, out var xform))
        {
            if (TryComp<SpriteComponent>(uid, out var riderSprite) && riderSprite.Visible)
                _sprite.SetVisible((uid, riderSprite), false);

            if (rider.Cage is not { } cageUid || xform.MapID == MapId.Nullspace)
                continue;

            if (!_ridersByCage.TryGetValue(cageUid, out var list))
                _ridersByCage[cageUid] = list = _riderLists.TryPop(out var cached) ? cached : new();
            list.Add((uid, rider.Slot));
        }

        var cages = EntityQueryEnumerator<BMMineCageComponent, SpriteComponent, TransformComponent>();
        while (cages.MoveNext(out var uid, out var cage, out var sprite, out var xform))
        {
            UpdateCage((uid, cage, sprite, xform), now);
        }

        _toRemove.Clear();
        foreach (var uid in _rides.Keys)
        {
            if (TerminatingOrDeleted(uid))
                _toRemove.Add(uid);
        }

        foreach (var uid in _toRemove)
        {
            if (_rides.Remove(uid, out var ride))
                DeleteRide(ride);
        }

        UpdateStepOuts(now);
    }

    private void UpdateCage(Entity<BMMineCageComponent, SpriteComponent, TransformComponent> ent, TimeSpan now)
    {
        var (uid, cage, sprite, xform) = ent;

        var parked = cage.Phase == BMCagePhase.Parked;
        foreach (var key in cage.ParkedLayers)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), key, out _, false))
                _sprite.LayerSetVisible((uid, sprite), key, parked);
        }

        var animated = cage.Phase is BMCagePhase.Boarding or BMCagePhase.Departing or BMCagePhase.Arriving
            or BMCagePhase.Unloading or BMCagePhase.Returning;

        if (!animated || xform.MapID == MapId.Nullspace)
        {
            if (_rides.Remove(uid, out var old))
                DeleteRide(old);
            return;
        }

        if (!_rides.TryGetValue(uid, out var ride))
            _rides[uid] = ride = MakeRide(cage, xform.Coordinates);

        var length = MathF.Max(0.01f, cage.PhaseLength);
        var t = Math.Clamp((float) (now - cage.PhaseStart).TotalSeconds / length, 0f, 1f);
        var (scale, offset, bright, alpha) = Evaluate(cage, t);

        string? frontState = cage.Phase switch
        {
            BMCagePhase.Boarding => cage.GateCloseState,
            BMCagePhase.Unloading => cage.GateOpenState,
            BMCagePhase.Returning => null,
            _ => cage.GateState,
        };

        if (TryComp<SpriteComponent>(ride.Front, out var front))
        {
            if (frontState != ride.FrontState)
            {
                ride.FrontState = frontState;
                if (frontState != null)
                {
                    _sprite.LayerSetRsiState((ride.Front, front), 0, frontState);
                    _sprite.LayerSetAnimationTime((ride.Front, front), 0, 0f);
                }
            }

            _sprite.SetVisible((ride.Front, front), frontState != null);
            Apply((ride.Front, front), Vector2.Zero, Vector2.One, Color.White, scale, offset, bright, alpha);
        }

        if (TryComp<SpriteComponent>(ride.Car, out var car))
            Apply((ride.Car, car), Vector2.Zero, Vector2.One, Color.White, scale, offset, bright, alpha);

        if (ride.Mask is { } maskUid && TryComp<SpriteComponent>(maskUid, out var maskSprite))
        {
            _sprite.SetVisible((maskUid, maskSprite),
                cage.Phase is BMCagePhase.Departing or BMCagePhase.Arriving or BMCagePhase.Returning);
        }

        _toRemove.Clear();
        foreach (var rider in ride.Riders.Keys)
        {
            _toRemove.Add(rider);
        }

        if (cage.Phase != BMCagePhase.Returning && _ridersByCage.TryGetValue(uid, out var list))
        {
            foreach (var (rider, slot) in list)
            {
                _toRemove.Remove(rider);
                if (!ride.Riders.TryGetValue(rider, out var clone))
                {
                    if (MakeRiderClone(rider, xform.Coordinates) is not { } made)
                        continue;
                    ride.Riders[rider] = clone = made;
                }

                if (TryComp<SpriteComponent>(clone.Clone, out var cloneSprite))
                {
                    Apply((clone.Clone, cloneSprite), clone.BaseOffset + slot, clone.BaseScale, clone.BaseColor,
                        scale, offset, bright, alpha);
                }
            }
        }

        foreach (var rider in _toRemove)
        {
            if (ride.Riders.Remove(rider, out var clone))
                QueueDel(clone.Clone);
        }
    }

    private static (float Scale, Vector2 Offset, float Bright, float Alpha) Evaluate(BMMineCageComponent cage, float t)
    {
        switch (cage.Phase)
        {
            case BMCagePhase.Departing:
                return cage.Top ? Sink(cage, t) : Rise(cage, t);

            case BMCagePhase.Arriving:
            case BMCagePhase.Returning:
            {
                var (s, o, b, a) = cage.Top ? Sink(cage, 1f - t) : Rise(cage, 1f - t);
                if (t > 0.88f)
                    o.Y -= 0.035f * MathF.Sin(MathF.PI * (t - 0.88f) / 0.12f);
                return (s, o, b, a);
            }

            case BMCagePhase.Boarding:
            {
                var o = Vector2.Zero;
                if (t > 0.8f)
                    o.Y = 0.02f * MathF.Sin(MathF.PI * (t - 0.8f) / 0.2f);
                return (1f, o, 1f, 1f);
            }

            default:
                return (1f, Vector2.Zero, 1f, 1f);
        }
    }

    private static (float, Vector2, float, float) Sink(BMMineCageComponent cage, float t)
    {
        var e = t * t;
        var offset = new Vector2(0f, -cage.SinkDepth * e);
        var bright = 1f - 0.9f * e;
        var alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        return (1f, offset, bright, alpha);
    }

    private static (float, Vector2, float, float) Rise(BMMineCageComponent cage, float t)
    {
        var e = t * t;
        var offset = new Vector2(0f, cage.RiseHeight * e);
        var bright = 1f - 0.55f * e;
        var alpha = t < 0.5f ? 1f : 1f - (t - 0.5f) / 0.5f;
        return (1f, offset, bright, alpha);
    }

    private void Apply(Entity<SpriteComponent> ent, Vector2 baseOffset, Vector2 baseScale, Color baseColor,
        float scale, Vector2 offset, float bright, float alpha)
    {
        _sprite.SetOffset(ent.AsNullable(), baseOffset * scale + offset);
        _sprite.SetScale(ent.AsNullable(), baseScale * scale);
        _sprite.SetColor(ent.AsNullable(), new Color(
            baseColor.R * bright, baseColor.G * bright, baseColor.B * bright, baseColor.A * Math.Clamp(alpha, 0f, 1f)));
    }

    private void UpdateStepOuts(TimeSpan now)
    {
        for (var i = _stepOuts.Count - 1; i >= 0; i--)
        {
            var step = _stepOuts[i];
            var cloneUid = step.Clone.Clone;

            if (TerminatingOrDeleted(step.Rider) || TerminatingOrDeleted(cloneUid) ||
                !TryComp<SpriteComponent>(cloneUid, out var sprite))
            {
                Finish(i, step);
                continue;
            }

            var riderXform = Transform(step.Rider);
            var cloneXform = Transform(cloneUid);
            if (riderXform.MapID != cloneXform.MapID)
            {
                Finish(i, step);
                continue;
            }

            if (!step.Started)
            {
                step.Started = true;
                step.Start = now;
                step.FromOffset = sprite.Offset;
                _sprite.SetScale((cloneUid, sprite), step.Clone.BaseScale);
                _sprite.SetColor((cloneUid, sprite), step.Clone.BaseColor);
            }

            var t = Math.Clamp((float) (now - step.Start).TotalSeconds / StepOutTime, 0f, 1f);
            var target = _transform.GetWorldPosition(riderXform) - _transform.GetWorldPosition(cloneXform)
                         + step.Clone.BaseOffset;
            var eased = 1f - (1f - t) * (1f - t);
            var hop = new Vector2(0f, 4f * t * (1f - t) * StepOutHop);
            _sprite.SetOffset((cloneUid, sprite), Vector2.Lerp(step.FromOffset, target, eased) + hop);

            if (t >= 1f)
                Finish(i, step);
        }
    }

    private void Finish(int index, StepOut step)
    {
        _stepOuts.RemoveAt(index);
        QueueDel(step.Clone.Clone);
        ShowRider(step.Rider);
    }
}

public sealed partial class BMMineDrillVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private const string BodyLayer = "body";
    private const string LightsLayer = "lights";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMMineDrillComponent, AppearanceChangeEvent>(OnAppearance);
    }

    private void OnAppearance(Entity<BMMineDrillComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        if (!_appearance.TryGetData<BMMineDrillState>(ent.Owner, BMMineDrillVisuals.State, out var state, args.Component))
            state = BMMineDrillState.Off;

        var rsiState = state switch
        {
            BMMineDrillState.Moving => "moving",
            BMMineDrillState.Spinning => "running",
            BMMineDrillState.SpinningMoving => "running_moving",
            BMMineDrillState.Drilling => "drilling",
            _ => "base",
        };

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), BodyLayer, out var body, false))
            _sprite.LayerSetRsiState((ent.Owner, sprite), body, rsiState);

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), LightsLayer, out var lights, false))
            _sprite.LayerSetVisible((ent.Owner, sprite), lights, state != BMMineDrillState.Off);
    }
}

public sealed partial class BMMineTurretVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float CullRange = 32f;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var eye = _eye.CurrentEye;
        var eyeRot = eye.Rotation;
        var eyePos = eye.Position;
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMMineTurretComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var turret, out var sprite, out var xform))
        {
            var (worldPos, entRot) = _transform.GetWorldPositionRotation(xform);
            if (xform.MapID != eyePos.MapId || (worldPos - eyePos.Position).LengthSquared() > CullRange * CullRange)
            {
                turret.LastShotCount = turret.ShotCount;
                turret.RecoilLeft = 0f;
                continue;
            }

            var current = turret.VisualAim ?? turret.Aim;

            if (turret.Active)
            {
                var step = Angle.FromDegrees(turret.RotationSpeed).Theta * frameTime;
                Angle goal;
                if (turret.Target is { } target && Exists(target))
                {
                    var delta = _transform.GetWorldPosition(target) - worldPos;
                    goal = delta.LengthSquared() > 0.0001f ? delta.ToWorldAngle() - entRot : current;
                }
                else
                {
                    goal = BMMineTurretMath.SweepGoal(turret, now, GetNetEntity(uid).Id);
                    step *= 0.5;
                }

                current = BMMineTurretMath.RotateTowards(current, goal, step);
            }

            turret.VisualAim = current;

            if (turret.LastShotCount != turret.ShotCount)
            {
                if (turret.LastShotCount != null)
                    turret.RecoilLeft = turret.RecoilTime;
                turret.LastShotCount = turret.ShotCount;
            }

            turret.RecoilLeft = MathF.Max(0f, turret.RecoilLeft - frameTime);

            var screen = new Angle(current.Theta + entRot.Theta + eyeRot.Theta);

            var barrel = screen.RotateVec(new Vector2(0f, -1f));
            var k = turret.RecoilTime > 0f ? turret.RecoilLeft / turret.RecoilTime : 0f;

            var recoil = -barrel * (turret.RecoilDistance * k * 32f);
            var offset = new Vector2(MathF.Round(recoil.X), MathF.Round(recoil.Y)) / 32f;

            SetHead(uid, sprite, BMMineTurretLayers.Head, screen, offset);
            SetHead(uid, sprite, BMMineTurretLayers.HeadLights, screen, offset);
            SetHead(uid, sprite, BMMineTurretLayers.Flash, screen, offset);

            if (_sprite.LayerMapTryGet((uid, sprite), BMMineTurretLayers.Flash, out var flash, false))
                _sprite.LayerSetVisible((uid, sprite), flash, turret.Active && turret.RecoilLeft > turret.RecoilTime * 0.45f);
        }
    }

    private void SetHead(EntityUid uid, SpriteComponent sprite, BMMineTurretLayers key, Angle rotation, Vector2 offset)
    {
        if (!_sprite.LayerMapTryGet((uid, sprite), key, out var layer, false))
            return;
        _sprite.LayerSetRotation((uid, sprite), layer, rotation);
        _sprite.LayerSetOffset((uid, sprite), layer, offset);
    }
}

public sealed class BMMineWireOverlay : Overlay
{
    private readonly IEntityManager _entMan;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    private const int Segments = 12;

    private const float BendPerTile = 0.05f;
    private const float MaxBend = 0.3f;

    private const float PixelSize = 1f / 32f;

    private static readonly Color CableDark = Color.FromHex("#1b1c1f");
    private static readonly Color CableMid = Color.FromHex("#2b2d31");
    private static readonly Color CableLight = Color.FromHex("#45474b");

    public BMMineWireOverlay(IEntityManager entMan)
    {
        _entMan = entMan;
        _transform = entMan.System<SharedTransformSystem>();
        ZIndex = 5;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);

        var bounds = args.WorldAABB.Enlarged(14f);
        var query = _entMan.EntityQueryEnumerator<BMMineWireNodeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var node, out var xform))
        {
            if (node.Link is not { } link || xform.MapID != args.MapId)
                continue;

            if (!_entMan.TryGetComponent<TransformComponent>(link, out var linkXform) || linkXform.MapID != args.MapId)
                continue;

            var from = _transform.GetWorldPosition(xform) + node.WireOffset;
            var to = _transform.GetWorldPosition(linkXform) + Offset(link);

            if (!bounds.Contains(from) && !bounds.Contains(to))
                continue;

            DrawCable(handle, from, to, (uid.Id & 1) == 0 ? 1f : -1f);
        }
    }

    private Vector2 Offset(EntityUid uid)
    {
        return _entMan.TryGetComponent<BMMineWireNodeComponent>(uid, out var node) ? node.WireOffset : Vector2.Zero;
    }

    private static void DrawCable(DrawingHandleWorld handle, Vector2 from, Vector2 to, float side)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.05f)
            return;

        var normal = new Vector2(-delta.Y, delta.X) / length;
        var bend = MathF.Min(MaxBend, length * BendPerTile) * side;
        var px = PixelSize;

        var prev = from;
        for (var i = 1; i <= Segments; i++)
        {
            var t = i / (float) Segments;

            var point = Vector2.Lerp(from, to, t) + normal * (bend * MathF.Sin(t * MathF.Tau));

            handle.DrawLine(prev - new Vector2(0f, px), point - new Vector2(0f, px), CableDark);
            handle.DrawLine(prev, point, CableMid);
            handle.DrawLine(prev + new Vector2(0f, px), point + new Vector2(0f, px), CableLight);
            prev = point;
        }
    }
}

public sealed partial class BMMineWireSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private BMMineWireOverlay? _overlay;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new BMMineWireOverlay(EntityManager);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);
    }
}

public sealed class CollapseGasOverlay : Overlay
{
    private static readonly Color GasColor = Color.FromHex("#9aa07a");
    private static readonly Color CoreColor = Color.FromHex("#b7ad7c");

    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transforms;
    private readonly IGameTiming _timing;
    private readonly CollapseGasVisualSystem _visuals;
    private readonly Texture[] _puffs;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public CollapseGasOverlay(IEntityManager entities, IGameTiming timing, CollapseGasVisualSystem visuals, Texture[] puffs)
    {
        _entities = entities;
        _transforms = entities.System<SharedTransformSystem>();
        _timing = timing;
        _visuals = visuals;
        _puffs = puffs;
        ZIndex = 2;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args) => _visuals.Display.Count > 0;

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var time = (float) _timing.RealTime.TotalSeconds;
        foreach (var (uid, cells) in _visuals.Display)
        {
            if (!_entities.TryGetComponent(uid, out TransformComponent? transform) ||
                transform.MapID != args.MapId || transform.GridUid is not { } gridUid ||
                !_entities.HasComponent<MapGridComponent>(gridUid) ||
                !_entities.TryGetComponent(gridUid, out TransformComponent? gridXform))
                continue;

            var (_, _, matrix, invMatrix) = _transforms.GetWorldPositionRotationMatrixWithInv(gridXform);
            var visible = invMatrix.TransformBox(args.WorldBounds).Enlarged(2f);
            handle.SetTransform(matrix);
            foreach (var (tile, density) in cells)
            {
                if (density <= 0.01f || !visible.Contains(new Vector2(tile.X + 0.5f, tile.Y + 0.5f)))
                    continue;

                var hash = Hash(tile);
                var center = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
                var strength = MathF.Sqrt(Math.Clamp(density, 0f, 1.4f));
                var wobble = new Vector2(MathF.Sin(time * 0.55f + hash * 11f), MathF.Cos(time * 0.47f + hash * 7f)) * 0.14f;

                var size = 2.2f + 0.3f * MathF.Sin(time * 0.4f + hash * 5f);
                var spin = (hash > 0.5f ? 1f : -1f) * time * 0.12f + hash * MathF.Tau;
                var box = Box2.CenteredAround(center + wobble, new Vector2(size));
                handle.DrawTextureRect(_puffs[0], new Box2Rotated(box, new Angle(spin), center + wobble),
                    GasColor.WithAlpha(0.24f * strength));

                var inner = Box2.CenteredAround(center - wobble * 0.6f, new Vector2(size * 0.7f));
                handle.DrawTextureRect(_puffs[1], new Box2Rotated(inner, new Angle(-spin * 1.3f), center - wobble * 0.6f),
                    CoreColor.WithAlpha(0.18f * strength * strength));
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static float Hash(Vector2i tile)
    {
        var value = MathF.Sin(tile.X * 12.9898f + tile.Y * 78.233f) * 43758.547f;
        return value - MathF.Floor(value);
    }
}

public sealed partial class CollapseGasVisualSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IClyde _clyde = default!;

    private const int PuffSize = 64;
    private const float FadeSpeed = 2.5f;

    public readonly Dictionary<EntityUid, Dictionary<Vector2i, float>> Display = new();

    private readonly List<Vector2i> _removed = new();
    private readonly List<EntityUid> _gone = new();
    private readonly Dictionary<Vector2i, float> _target = new();
    private CollapseGasOverlay? _overlay;
    private OwnedTexture[] _puffs = Array.Empty<OwnedTexture>();

    public override void Initialize()
    {
        base.Initialize();
        _puffs = new[] { CreatePuff(17), CreatePuff(53) };
        _overlay = new CollapseGasOverlay(EntityManager, _timing, this, _puffs);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        if (_overlay != null)
        {
            _overlays.RemoveOverlay(_overlay);
            _overlay.Dispose();
            _overlay = null;
        }

        foreach (var puff in _puffs)
        {
            puff.Dispose();
        }

        _puffs = Array.Empty<OwnedTexture>();
        Display.Clear();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var blend = Math.Min(1f, frameTime * FadeSpeed);

        var clouds = EntityQueryEnumerator<CollapseGasComponent>();
        while (clouds.MoveNext(out var uid, out var gas))
        {
            _target.Clear();
            var count = Math.Min(gas.Tiles.Count, gas.Levels.Count);
            for (var i = 0; i < count; i++)
            {
                _target[gas.Tiles[i]] = CollapseGasMath.Decode(gas.Levels[i]);
            }

            if (!Display.TryGetValue(uid, out var cells))
                Display[uid] = cells = new Dictionary<Vector2i, float>();

            Blend(cells, _target, blend);
        }

        _gone.Clear();
        foreach (var (uid, cells) in Display)
        {
            if (Exists(uid) && HasComp<CollapseGasComponent>(uid))
                continue;

            _target.Clear();
            Blend(cells, _target, blend);
            if (cells.Count == 0)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            Display.Remove(uid);
        }
    }

    private void Blend(Dictionary<Vector2i, float> cells, Dictionary<Vector2i, float> target, float blend)
    {
        foreach (var (tile, density) in target)
        {
            var current = cells.GetValueOrDefault(tile);
            cells[tile] = current + (density - current) * blend;
        }

        _removed.Clear();
        foreach (var tile in cells.Keys)
        {
            if (!target.ContainsKey(tile))
                _removed.Add(tile);
        }

        foreach (var tile in _removed)
        {
            var faded = cells[tile] * (1f - blend);
            if (faded < 0.01f)
                cells.Remove(tile);
            else
                cells[tile] = faded;
        }
    }

    private OwnedTexture CreatePuff(int seed)
    {
        var pixels = new Rgba32[PuffSize * PuffSize];
        var half = PuffSize / 2f;
        for (var y = 0; y < PuffSize; y++)
        {
            for (var x = 0; x < PuffSize; x++)
            {
                var px = (x + 0.5f - half) / half;
                var py = (y + 0.5f - half) / half;
                var radius = MathF.Sqrt(px * px + py * py);
                var falloff = 1f - Smooth(0.15f, 1f, radius);
                var noise = Noise(px * 2.6f + seed, py * 2.6f - seed) * 0.6f + Noise(px * 5.3f - seed, py * 5.3f + seed) * 0.4f;
                var alpha = Math.Clamp(falloff * falloff * (0.55f + 0.45f * noise), 0f, 1f);
                pixels[x + y * PuffSize] = new Rgba32(255, 255, 255, (byte) (alpha * 255f));
            }
        }

        var texture = _clyde.CreateBlankTexture<Rgba32>(new Vector2i(PuffSize, PuffSize));
        texture.SetSubImage(Vector2i.Zero, new Vector2i(PuffSize, PuffSize), new ReadOnlySpan<Rgba32>(pixels));
        return texture;
    }

    private static float Noise(float x, float y)
    {
        var ix = MathF.Floor(x);
        var iy = MathF.Floor(y);
        var fx = x - ix;
        var fy = y - iy;
        var ux = fx * fx * (3f - 2f * fx);
        var uy = fy * fy * (3f - 2f * fy);
        var a = Hash(ix, iy);
        var b = Hash(ix + 1f, iy);
        var c = Hash(ix, iy + 1f);
        var d = Hash(ix + 1f, iy + 1f);
        return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
    }

    private static float Hash(float x, float y)
    {
        var value = MathF.Sin(x * 127.1f + y * 311.7f) * 43758.547f;
        return value - MathF.Floor(value);
    }

    private static float Smooth(float from, float to, float value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
