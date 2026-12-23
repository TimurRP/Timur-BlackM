using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.BlackOps;

[RegisterComponent, NetworkedComponent]
public sealed partial class TacticalDashActionComponent : Component
{
    [DataField(required: true)]
    public TimeSpan Duration;

    [DataField(required: true)]
    public float SpeedMultiplier;
}

public sealed partial class TacticalDashEvent : InstantActionEvent;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class DashActiveComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndsAt;

    [DataField, AutoNetworkedField]
    public float SpeedMultiplier;
}

public sealed partial class TacticalDashSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TacticalDashActionComponent, TacticalDashEvent>(OnDash);
        SubscribeLocalEvent<DashActiveComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<DashActiveComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnDash(Entity<TacticalDashActionComponent> ent, ref TacticalDashEvent args)
    {
        var user = args.Performer;
        if (args.Handled || HasComp<DashActiveComponent>(user) || !_blocker.CanMove(user))
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        var active = EnsureComp<DashActiveComponent>(user);
        active.EndsAt = _timing.CurTime + ent.Comp.Duration;
        active.SpeedMultiplier = ent.Comp.SpeedMultiplier;
        Dirty(user, active);
        _movement.RefreshMovementSpeedModifiers(user);
    }

    private void OnRefreshSpeed(EntityUid uid, DashActiveComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (component.LifeStage < ComponentLifeStage.Stopping && component.EndsAt > _timing.CurTime)
            args.ModifySpeed(component.SpeedMultiplier);
    }

    private void OnShutdown(Entity<DashActiveComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<DashActiveComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (_timing.CurTime < active.EndsAt)
                continue;

            RemCompDeferred<DashActiveComponent>(uid);
        }
    }
}
