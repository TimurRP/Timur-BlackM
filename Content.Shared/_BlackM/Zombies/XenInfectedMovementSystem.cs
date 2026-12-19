using Content.Shared.Movement.Systems;

namespace Content.Shared._BlackM.Zombies;

public sealed partial class XenInfectedMovementSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenInfectedMovementComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<XenInfectedMovementComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<XenInfectedMovementComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnStartup(Entity<XenInfectedMovementComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnShutdown(Entity<XenInfectedMovementComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnRefreshSpeed(EntityUid uid, XenInfectedMovementComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (component.LifeStage < ComponentLifeStage.Stopping)
            args.ModifySpeed(0.5f);
    }
}
