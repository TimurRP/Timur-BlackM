using Content.Shared.Movement.Systems;

namespace Content.Shared._BlackM.RiftHotspot;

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
