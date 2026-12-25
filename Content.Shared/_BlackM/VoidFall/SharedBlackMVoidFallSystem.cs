using Content.Shared.ActionBlocker;
using Content.Shared.DragDrop;
using Content.Shared.Examine;
using Content.Shared.Fluids.EntitySystems;
using Content.Shared.Foldable;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Strip;
using Robust.Shared.Containers;

namespace Content.Shared._BlackM.VoidFall;

public abstract partial class SharedBlackMVoidFallSystem : EntitySystem
{
    [Dependency] protected ActionBlockerSystem Blocker = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BlackMVoidFallingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BlackMVoidFallingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BlackMVoidFallingComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<BlackMVoidFallingComponent, GettingInteractedWithAttemptEvent>(OnInteract);
        SubscribeLocalEvent<BlackMVoidFallingComponent, GettingPickedUpAttemptEvent>(OnPickup);
        SubscribeLocalEvent<BlackMVoidFallingComponent, BeingPulledAttemptEvent>(OnPull);
        SubscribeLocalEvent<BlackMVoidFallingComponent, ContainerGettingInsertedAttemptEvent>(OnInsert);
        SubscribeLocalEvent<BlackMVoidFallingComponent, ContainerIsInsertingAttemptEvent>(OnStore);
        SubscribeLocalEvent<BlackMVoidFallingComponent, ContainerIsRemovingAttemptEvent>(OnRemoveFromStorage);
        SubscribeLocalEvent<BlackMVoidFallingComponent, ExamineAttemptEvent>(OnExamine);
        SubscribeLocalEvent<BlackMVoidFallingComponent, GettingAttackedAttemptEvent>(OnAttack);
        SubscribeLocalEvent<BlackMVoidFallingComponent, CanDropDraggedEvent>(OnCanDropDragged,
            after: new[] { typeof(SharedStrippableSystem), typeof(DeployFoldableSystem), typeof(SolutionDumpingSystem) });
        SubscribeLocalEvent<BlackMVoidFallingComponent, DragDropDraggedEvent>(OnDropDragged,
            before: new[] { typeof(SharedStrippableSystem), typeof(DeployFoldableSystem), typeof(SolutionDumpingSystem) });
    }

    private void OnStartup(Entity<BlackMVoidFallingComponent> ent, ref ComponentStartup args)
    {
        Blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<BlackMVoidFallingComponent> ent, ref ComponentShutdown args)
    {
        Blocker.UpdateCanMove(ent);
    }

    private void OnUpdateCanMove(EntityUid uid, BlackMVoidFallingComponent component, UpdateCanMoveEvent args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private static void OnInteract(Entity<BlackMVoidFallingComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (ent.Comp.Resting)
            args.Cancelled = true;
    }

    private static void OnPickup(EntityUid uid, BlackMVoidFallingComponent comp, GettingPickedUpAttemptEvent args)
    {
        if (comp.Resting)
            args.Cancel();
    }

    private static void OnPull(EntityUid uid, BlackMVoidFallingComponent comp, BeingPulledAttemptEvent args)
    {
        if (comp.Resting)
            args.Cancel();
    }

    private static void OnInsert(Entity<BlackMVoidFallingComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (ent.Comp.Resting)
            args.Cancel();
    }

    private static void OnStore(Entity<BlackMVoidFallingComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (ent.Comp.Resting)
            args.Cancel();
    }

    private static void OnRemoveFromStorage(Entity<BlackMVoidFallingComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (ent.Comp.Resting)
            args.Cancel();
    }

    private static void OnExamine(EntityUid uid, BlackMVoidFallingComponent comp, ExamineAttemptEvent args)
    {
        if (comp.Resting)
            args.Cancel();
    }

    private static void OnAttack(Entity<BlackMVoidFallingComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (ent.Comp.Resting)
            args.Cancelled = true;
    }

    private static void OnCanDropDragged(Entity<BlackMVoidFallingComponent> ent, ref CanDropDraggedEvent args)
    {
        if (!ent.Comp.Resting)
            return;

        args.Handled = true;
        args.CanDrop = false;
    }

    private static void OnDropDragged(Entity<BlackMVoidFallingComponent> ent, ref DragDropDraggedEvent args)
    {
        if (ent.Comp.Resting)
            args.Handled = true;
    }
}
