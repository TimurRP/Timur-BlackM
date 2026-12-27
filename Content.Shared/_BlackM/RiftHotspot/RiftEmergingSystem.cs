using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;

namespace Content.Shared._BlackM.RiftHotspot;

public sealed partial class RiftEmergingSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftEmergingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RiftEmergingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RiftEmergingComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<RiftEmergingComponent, AttackAttemptEvent>(OnAttack);
    }

    private void OnStartup(Entity<RiftEmergingComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<RiftEmergingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnMove(EntityUid uid, RiftEmergingComponent component, UpdateCanMoveEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(EntityUid uid, RiftEmergingComponent component, AttackAttemptEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
