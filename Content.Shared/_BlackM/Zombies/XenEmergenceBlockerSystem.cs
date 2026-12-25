using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;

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
        SubscribeLocalEvent<XenEmergingComponent, ConsciousAttemptEvent>(OnConscious);
        SubscribeLocalEvent<XenEmergingComponent, UseAttemptEvent>(OnUse);
        SubscribeLocalEvent<XenEmergingComponent, GettingInteractedWithAttemptEvent>(OnInteracted);
        SubscribeLocalEvent<XenEmergingComponent, GettingAttackedAttemptEvent>(OnAttacked);
        SubscribeLocalEvent<XenEmergingComponent, BeingPulledAttemptEvent>(OnPulled);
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

    private static bool IsFlying(XenEmergingComponent comp)
        => comp.FlightOrigin != null && comp.LifeStage <= ComponentLifeStage.Running;

    private void OnConscious(Entity<XenEmergingComponent> ent, ref ConsciousAttemptEvent args)
    {
        if (IsFlying(ent.Comp))
            args.Cancelled = true;
    }

    private void OnUse(EntityUid uid, XenEmergingComponent comp, UseAttemptEvent args)
    {
        if (IsFlying(comp))
            args.Cancel();
    }

    private void OnInteracted(Entity<XenEmergingComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (IsFlying(ent.Comp))
            args.Cancelled = true;
    }

    private void OnAttacked(Entity<XenEmergingComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (IsFlying(ent.Comp))
            args.Cancelled = true;
    }

    private void OnPulled(EntityUid uid, XenEmergingComponent comp, BeingPulledAttemptEvent args)
    {
        if (IsFlying(comp))
            args.Cancel();
    }
}
