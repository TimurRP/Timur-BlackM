using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Friction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.RiftHotspot;

public sealed partial class RiftFxSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftFlashComponent, MapInitEvent>(OnFlashInit);
        SubscribeLocalEvent<RiftPortalVisualComponent, MapInitEvent>(OnPortalInit);
    }

    private void OnFlashInit(Entity<RiftFlashComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || ent.Comp.Start != TimeSpan.Zero)
            return;

        ent.Comp.Start = _timing.CurTime;
        Dirty(ent);
    }

    private void OnPortalInit(Entity<RiftPortalVisualComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || ent.Comp.Start != TimeSpan.Zero)
            return;

        ent.Comp.Start = _timing.CurTime;
        Dirty(ent);
    }

    public float Progress(RiftFlashComponent flash, TimeSpan now)
    {
        if (flash.Duration <= TimeSpan.Zero)
            return 1f;

        return Math.Clamp((float) ((now - flash.Start) / flash.Duration), 0f, 1f);
    }

    public float Opening(RiftPortalVisualComponent portal, TimeSpan now)
    {
        if (portal.OpenDuration <= TimeSpan.Zero)
            return 1f;

        return RiftHotspotMath.Smooth((float) ((now - portal.Start) / portal.OpenDuration));
    }
}

public sealed partial class RiftFearSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftFearComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RiftFearComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RiftFearComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<RiftFearComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnStartup(Entity<RiftFearComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnShutdown(Entity<RiftFearComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnState(Entity<RiftFearComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnRefreshSpeed(EntityUid uid, RiftFearComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (component.LifeStage < ComponentLifeStage.Stopping)
            args.ModifySpeed(component.SpeedModifier);
    }
}

public sealed partial class RiftLeapSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private const float LandSnapDistance = 0.4f;

    private readonly List<EntityUid> _landed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftLeapComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RiftLeapComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RiftLeapComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<RiftLeapComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<RiftLeapComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnStartup(Entity<RiftLeapComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);

        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
    }

    private void OnShutdown(Entity<RiftLeapComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _blocker.UpdateCanMove(ent);

        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
    }

    private void OnPreventCollide(Entity<RiftLeapComponent> ent, ref PreventCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnMove(EntityUid uid, RiftLeapComponent component, UpdateCanMoveEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(EntityUid uid, RiftLeapComponent component, AttackAttemptEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    public float Progress(RiftLeapComponent leap, TimeSpan now)
    {
        if (leap.Duration <= TimeSpan.Zero)
            return 1f;

        return Math.Clamp((float) ((now - leap.Start) / leap.Duration), 0f, 1f);
    }

    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 0.5f - 0.5f * MathF.Cos(t * MathF.PI);
    }

    public Vector2 Ground(RiftLeapComponent leap, TimeSpan now)
    {
        return Vector2.Lerp(leap.From, leap.To, Ease(Progress(leap, now)));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        _landed.Clear();

        var query = EntityQueryEnumerator<RiftLeapComponent>();
        while (query.MoveNext(out var uid, out var leap))
        {
            if (Progress(leap, now) >= 1f)
                _landed.Add(uid);
        }

        foreach (var uid in _landed)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<RiftLeapComponent>(uid, out var leap))
                continue;

            var xform = Transform(uid);
            if ((_transform.GetWorldPosition(xform) - leap.To).LengthSquared() > LandSnapDistance * LandSnapDistance)
                _transform.SetWorldPosition((uid, xform), leap.To);

            var ev = new RiftLeapLandedEvent(leap.To);
            RaiseLocalEvent(uid, ref ev);
            RemComp<RiftLeapComponent>(uid);
        }

        _landed.Clear();
    }
}

public sealed partial class RiftLeapController : VirtualController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private RiftLeapSystem _leap = default!;

    private const float MaxSpeed = 40f;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedMoverController));
        UpdatesAfter.Add(typeof(TileFrictionController));
        base.Initialize();
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);

        if (frameTime <= 0f)
            return;

        var next = _timing.CurTime + TimeSpan.FromSeconds(frameTime);
        var query = EntityQueryEnumerator<RiftLeapComponent, TransformComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var leap, out var xform, out var body))
        {
            if (prediction && !body.Predict)
                continue;

            var delta = _leap.Ground(leap, next) - _transform.GetWorldPosition(xform);
            var velocity = delta / frameTime;
            var speed = velocity.Length();
            if (speed > MaxSpeed)
                velocity *= MaxSpeed / speed;

            if (xform.ParentUid.IsValid())
                velocity = (-_transform.GetWorldRotation(xform.ParentUid)).RotateVec(velocity);

            PhysicsSystem.SetLinearVelocity(uid, velocity, body: body);
            PhysicsSystem.SetAngularVelocity(uid, 0f, body: body);
        }
    }
}

public sealed partial class RiftPullController : VirtualController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedMoverController));
        base.Initialize();
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RiftHotspotComponent, TransformComponent>();
        while (query.MoveNext(out _, out var hotspot, out var xform))
        {
            if (hotspot.Sealed || hotspot.CollapseStart != null || hotspot.PullRadius <= 0f)
                continue;

            var presence = RiftHotspotMath.Presence(hotspot, now);
            if (presence <= 0.05f)
                continue;

            var center = _transform.GetWorldPosition(xform);
            _mobs.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, hotspot.PullRadius, _mobs, LookupFlags.Dynamic);

            foreach (var mob in _mobs)
            {
                if (!TryComp<PhysicsComponent>(mob, out var body) ||
                    body.BodyType == BodyType.Static ||
                    prediction && !body.Predict)
                    continue;

                var delta = center - _transform.GetWorldPosition(mob);
                var distance = delta.Length();
                if (distance < 0.25f || distance > hotspot.PullRadius)
                    continue;

                var falloff = 1f - distance / hotspot.PullRadius;
                var force = hotspot.PullStrength * presence * (0.35f + 0.65f * falloff);
                var impulse = delta / distance * force * body.Mass * frameTime;
                PhysicsSystem.ApplyLinearImpulse(mob, impulse, body: body);
            }
        }
    }
}
