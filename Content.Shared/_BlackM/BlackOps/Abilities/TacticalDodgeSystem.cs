using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.Damage.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Projectiles;
using Content.Shared.Random.Helpers;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.BlackOps;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TacticalDodgeActionComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public TimeSpan Duration;

    [DataField(required: true), AutoNetworkedField]
    public float AvoidChance;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class TacticalDodgeActiveComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan StartTime;

    [DataField, AutoNetworkedField]
    public float AvoidChance;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    public readonly HashSet<EntityUid> PossibleShots = new();
    public readonly HashSet<EntityUid> ReportedShots = new();
}

public sealed partial class TacticalDodgeEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed class TacticalDodgeAvoidedEvent(NetEntity performer, Vector2 direction, bool projectile) : EntityEventArgs
{
    public readonly NetEntity Performer = performer;
    public readonly Vector2 Direction = direction;
    public readonly bool Projectile = projectile;
}

public sealed partial class TacticalDodgeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TacticalMotionFeedbackSystem _feedback = default!;

    private readonly Queue<(EntityUid Victim, Vector2 Direction, bool Projectile)> _feedbackQueue = new();

    public override void Initialize()
    {
        base.Initialize();
        if (_net.IsServer)
            SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(CheckIncomingShots);
        SubscribeLocalEvent<TacticalDodgeEvent>(OnDodge);
        SubscribeLocalEvent<TacticalDodgeActiveComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<TacticalDodgeActiveComponent, GettingAttackedAttemptEvent>(OnDisarmAttempt);
    }

    private void OnDodge(TacticalDodgeEvent args)
    {
        if (args.Handled || !TryComp<TacticalDodgeActionComponent>(args.Action.Owner, out var action) ||
            action.Duration <= TimeSpan.Zero)
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        var active = EnsureComp<TacticalDodgeActiveComponent>(args.Performer);
        active.PossibleShots.Clear();
        active.ReportedShots.Clear();
        active.AvoidChance = action.AvoidChance;
        active.StartTime = _timing.CurTime;
        active.EndTime = active.StartTime + action.Duration;
        Dirty(args.Performer, active);
    }

    public bool Avoids(EntityUid target, EntityUid source, bool projectile = false)
    {
        if (!TryComp<TacticalDodgeActiveComponent>(target, out var active) ||
            _timing.CurTime >= active.EndTime || active.AvoidChance <= 0f)
            return false;

        if (active.AvoidChance >= 1f)
            return true;

        var targetId = GetNetEntity(target);
        var sourceId = GetNetEntity(source);
        if (!projectile)
            return SharedRandomExtensions.PredictedProb(_timing, active.AvoidChance, targetId, sourceId);

        var seed = SharedRandomExtensions.HashCodeCombine(targetId.Id, sourceId.Id);
        return new System.Random(seed).NextSingle() < active.AvoidChance;
    }

    private void OnPreventCollide(Entity<TacticalDodgeActiveComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && HasComp<ProjectileComponent>(args.OtherEntity) && Avoids(ent.Owner, args.OtherEntity, true))
        {
            args.Cancelled = true;
            TrackEvadedProjectile(ent, ref args);
        }
    }

    private void OnDisarmAttempt(Entity<TacticalDodgeActiveComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (args.Disarm && Avoids(ent.Owner, args.Attacker))
            args.Cancelled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient)
            return;

        FlushFeedback();
        var query = EntityQueryEnumerator<TacticalDodgeActiveComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime >= comp.EndTime)
                RemCompDeferred<TacticalDodgeActiveComponent>(uid);
        }
    }

    private void TrackEvadedProjectile(Entity<TacticalDodgeActiveComponent> ent, ref PreventCollideEvent args)
    {
        var shot = args.OtherEntity;
        if (_net.IsClient || !args.OurFixture.Hard ||
            !ReferenceEquals(args.OtherFixture, _fixtures.GetFixtureOrNull(shot, SharedProjectileSystem.ProjectileFixture)) ||
            ent.Comp.ReportedShots.Contains(shot) || !IsIncomingShot(ent.Owner, shot))
            return;

        ent.Comp.PossibleShots.Add(shot);
        CheckShot(ent.Owner, ent.Comp, shot, args.OtherFixture);
    }

    private bool IsIncomingShot(EntityUid target, EntityUid shot)
    {
        if (!TryComp<ProjectileComponent>(shot, out var proj) || proj.ProjectileSpent ||
            (proj.OnlyCollideWhenShot && proj.Weapon == null) ||
            (_timing.CurTime < proj.WhenToStopIgnoringShooter && (proj.Shooter == target || proj.Weapon == target)))
            return false;

        return CompOrNull<RequireProjectileTargetComponent>(target)?.Active != true ||
               CompOrNull<TargetedProjectileComponent>(shot)?.Target == target ||
               proj.Shooter is not { } shooter || TerminatingOrDeleted(shooter) ||
               _containers.IsEntityOrParentInContainer(shooter);
    }

    private void CheckIncomingShots(ref PhysicsUpdateBeforeSolveEvent ev)
    {
        var query = EntityQueryEnumerator<TacticalDodgeActiveComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (_timing.CurTime >= active.EndTime)
                continue;

            foreach (var shot in active.PossibleShots)
            {
                if (active.ReportedShots.Contains(shot) || !IsIncomingShot(uid, shot) ||
                    _fixtures.GetFixtureOrNull(shot, SharedProjectileSystem.ProjectileFixture) is not { } fixture)
                    continue;

                CheckShot(uid, active, shot, fixture);
            }
        }
    }

    private void CheckShot(EntityUid uid, TacticalDodgeActiveComponent active, EntityUid shot, Fixture fixture)
    {
        var xform = Transform(shot);
        var pose = _physics.GetPhysicsTransform(shot, xform);
        var filter = new FixtureQueryArgs(new QueryFilter { MaskBits = fixture.CollisionMask, LayerBits = fixture.CollisionLayer });
        var finished = _lookup.ForEachFixtureIntersecting(xform.MapID, fixture.Shape, pose,
            ref uid, new HitTarget(), filter);
        if (finished)
            return;

        var direction = _physics.GetMapLinearVelocity(shot) - _physics.GetMapLinearVelocity(uid);
        if (direction == Vector2.Zero || !active.ReportedShots.Add(shot))
            return;

        _feedbackQueue.Enqueue((uid, Vector2.Normalize(direction), true));
    }

    private readonly struct HitTarget : IFixtureQueryCallback<EntityUid>
    {
        public bool Invoke(ref EntityUid target, in FixtureProxy fixture) => fixture.Entity != target;
    }

    public void ReportMeleeAvoided(EntityUid target, EntityUid attacker)
    {
        if (_net.IsClient)
            return;

        var direction = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(attacker);
        var normal = direction == Vector2.Zero ? _transform.GetWorldRotation(attacker).ToWorldVec() : Vector2.Normalize(direction);

        _feedbackQueue.Enqueue((target, normal, false));
    }

    private void FlushFeedback()
    {
        while (_feedbackQueue.TryDequeue(out var item))
        {
            if (TerminatingOrDeleted(item.Victim))
                continue;
            RaiseNetworkEvent(new TacticalDodgeAvoidedEvent(GetNetEntity(item.Victim), item.Direction, item.Projectile),
                Filter.Pvs(item.Victim, entityManager: EntityManager));
            _feedback.PlayDodgeAvoided(item.Victim);
        }
    }
}
