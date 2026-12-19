using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Hunger;

public sealed partial class SharedBlackMHungerSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BlackMHungerComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<BlackMHungerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BlackMHungerComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    public void SetDarkness(Entity<BlackMHungerComponent> entity, byte level)
    {
        if (entity.Comp.DarknessLevel == level)
            return;

        entity.Comp.DarknessLevel = level;
        Dirty(entity);
        _movement.RefreshMovementSpeedModifiers(entity.Owner);
    }

    private void OnState(Entity<BlackMHungerComponent> entity, ref AfterAutoHandleStateEvent args)
    {
        _movement.RefreshMovementSpeedModifiers(entity.Owner);
    }

    private void OnShutdown(Entity<BlackMHungerComponent> entity, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(entity.Owner))
            _movement.RefreshMovementSpeedModifiers(entity.Owner);
    }

    private static void OnRefreshSpeed(Entity<BlackMHungerComponent> entity, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (entity.Comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        var modifier = entity.Comp.DarknessLevel switch
        {
            1 => 0.95f,
            2 => 0.91f,
            3 => 0.88f,
            _ => 1f,
        };

        args.ModifySpeed(modifier);
    }
}
