using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;

namespace Content.Shared._BlackM.Zombies;

public abstract partial class XenEmergenceBlockerSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenEmergingComponent, ComponentStartup>(OnStart);
        SubscribeLocalEvent<XenEmergingComponent, ComponentShutdown>(OnStop);
        SubscribeLocalEvent<XenEmergingComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<XenEmergingComponent, AttackAttemptEvent>(OnAttack);
    }

    protected virtual void OnStart(Entity<XenEmergingComponent> ent, ref ComponentStartup args)
        => _blocker.UpdateCanMove(ent);

    protected virtual void OnStop(Entity<XenEmergingComponent> ent, ref ComponentShutdown args)
        => _blocker.UpdateCanMove(ent);

    private void OnMove(EntityUid uid, XenEmergingComponent comp, UpdateCanMoveEvent args)
    {
        if (comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(EntityUid uid, XenEmergingComponent comp, AttackAttemptEvent args)
    {
        if (comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
