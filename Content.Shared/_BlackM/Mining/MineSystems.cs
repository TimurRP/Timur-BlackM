using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Storage;
using Content.Shared._BlackM.Vehicles.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.Mining;

public sealed partial class BMMineRiderSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMMineRiderComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BMMineRiderComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BMMineRiderComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<BMMineRiderComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnStartup(EntityUid uid, BMMineRiderComponent comp, ComponentStartup args)
    {
        _blocker.UpdateCanMove(uid);
        var ev = new BMMineRiderStartedEvent(uid);
        RaiseLocalEvent(ref ev);
    }

    private void OnShutdown(EntityUid uid, BMMineRiderComponent comp, ComponentShutdown args)
    {
        _blocker.UpdateCanMove(uid);
        var ev = new BMMineRiderStoppedEvent(uid);
        RaiseLocalEvent(ref ev);
    }

    private void OnCanMove(EntityUid uid, BMMineRiderComponent comp, UpdateCanMoveEvent args)
    {
        if (comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.Cancel();
    }

    private void OnPreventCollide(EntityUid uid, BMMineRiderComponent comp, ref PreventCollideEvent args)
    {
        args.Cancelled = true;
    }
}

public sealed partial class BMMineDrillInteractionSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMMineDrillComponent, ActivateInWorldEvent>(OnActivate, before: new[] { typeof(BMCarSystem) });
    }

    private void OnActivate(Entity<BMMineDrillComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        if (_container.IsEntityInContainer(args.User))
            return;

        if (!TryComp<StorageComponent>(ent, out var storage))
            return;

        args.Handled = true;

        if (_ui.IsUiOpen(ent.Owner, StorageComponent.StorageUiKey.Key, args.User))
            _ui.CloseUi(ent.Owner, StorageComponent.StorageUiKey.Key, args.User);
        else
            _storage.OpenStorageUI(ent.Owner, args.User, storage, false);
    }
}

public sealed partial class BMAntlionDraggedSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMAntlionDraggedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BMAntlionDraggedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BMAntlionDraggedComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<BMAntlionDraggedComponent, AttemptStopPullingEvent>(OnStopAttempt);
    }

    private void OnStartup(EntityUid uid, BMAntlionDraggedComponent comp, ComponentStartup args)
    {
        _blocker.UpdateCanMove(uid);
    }

    private void OnShutdown(EntityUid uid, BMAntlionDraggedComponent comp, ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(uid))
            _blocker.UpdateCanMove(uid);
    }

    private void OnCanMove(EntityUid uid, BMAntlionDraggedComponent comp, UpdateCanMoveEvent args)
    {
        if (comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnStopAttempt(EntityUid uid, BMAntlionDraggedComponent comp, ref AttemptStopPullingEvent args)
    {
        if (args.User == uid)
            args.Cancelled = true;
    }
}
