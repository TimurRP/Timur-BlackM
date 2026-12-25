using System.Linq;
using Content.Shared._BlackM.Radio;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioSystem
{
    [Dependency] private SharedHandsSystem _radioHands = default!;

    private readonly HashSet<EntityUid> _radioAccessChecks = new();

    private void InitializeRadioAccess()
    {
        SubscribeLocalEvent<DepartmentRadioComponent, DepartmentRadioSetPinnedMessage>(OnSetPinned);
        SubscribeLocalEvent<DepartmentRadioComponent, BoundUIClosedEvent>(OnRadioUiClosed);
        SubscribeLocalEvent<DepartmentRadioComponent, EntGotInsertedIntoContainerMessage>(OnRadioInserted);
        SubscribeLocalEvent<DepartmentRadioComponent, EntGotRemovedFromContainerMessage>(OnRadioRemoved);
        SubscribeLocalEvent<DepartmentRadioComponent, EntParentChangedMessage>(OnRadioParentChanged);
        SubscribeLocalEvent<DepartmentRadioComponent, DroppedEvent>(OnRadioDropped);
    }

    private bool IsPinnedBy(EntityUid radio, EntityUid user)
    {
        return _devices.TryGetValue(radio, out var state) && state.PinnedOwner == user;
    }

    private bool HasRadioAccess(EntityUid radio, EntityUid user)
    {
        if (TerminatingOrDeleted(radio) || !TryComp<ActorComponent>(user, out var actor) ||
            actor.PlayerSession.AttachedEntity != user ||
            !_containers.TryGetContainingContainer(radio, out var containing) || containing.Owner != user)
            return false;

        if (_radioHands.IsHolding(user, radio))
            return true;

        return IsPinnedBy(radio, user) &&
            _inventory.TryGetSlotContainer(user, containing.ID, out var slotContainer, out var slot) &&
            ReferenceEquals(containing, slotContainer) && (slot.SlotFlags & (SlotFlags.POCKET | SlotFlags.BELT)) != 0;
    }

    private bool CanOperate(EntityUid uid, EntityUid user)
    {
        return HasRadioAccess(uid, user) && _actions.CanInteract(user, uid);
    }

    private void OnSetPinned(EntityUid uid, DepartmentRadioComponent component, DepartmentRadioSetPinnedMessage args)
    {
        var user = args.Actor;
        if (!_ui.IsUiOpen(uid, DepartmentRadioUiKey.Key, user) || !CanOperate(uid, user))
            return;

        State(uid).PinnedOwner = args.IsPinned ? user : null;
        if (!HasRadioAccess(uid, user))
        {
            _ui.CloseUi(uid, DepartmentRadioUiKey.Key, user);
            return;
        }

        UpdateViewer(uid, user);
    }

    private void OnRadioUiClosed(EntityUid uid, DepartmentRadioComponent component, BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, DepartmentRadioUiKey.Key) || !_devices.TryGetValue(uid, out var device))
            return;

        if (device.PinnedOwner == args.Actor)
            device.PinnedOwner = null;

        if (device.AudibleViewer != args.Actor)
            return;

        device.AudibleViewer = null;
        if (TryComp<ActorComponent>(args.Actor, out var actor) && actor.PlayerSession.AttachedEntity == args.Actor)
            _sfx.PlayDepartmentSound(CloseSound, actor.PlayerSession, -8f);
    }

    private void QueueRadioAccessCheck(EntityUid uid)
    {
        if (_devices.TryGetValue(uid, out var state) && (state.PinnedOwner != null || _ui.IsUiOpen(uid, DepartmentRadioUiKey.Key)))
            _radioAccessChecks.Add(uid);
    }

    private void OnRadioInserted(EntityUid uid, DepartmentRadioComponent component, EntGotInsertedIntoContainerMessage args) =>
        QueueRadioAccessCheck(uid);

    private void OnRadioRemoved(EntityUid uid, DepartmentRadioComponent component, EntGotRemovedFromContainerMessage args) =>
        QueueRadioAccessCheck(uid);

    private void OnRadioParentChanged(Entity<DepartmentRadioComponent> entity, ref EntParentChangedMessage args) =>
        QueueRadioAccessCheck(entity.Owner);

    private void OnRadioDropped(EntityUid uid, DepartmentRadioComponent component, DroppedEvent args)
    {
        if (IsPinnedBy(uid, args.User))
            State(uid).PinnedOwner = null;

        _ui.CloseUi(uid, DepartmentRadioUiKey.Key, args.User);
        QueueRadioAccessCheck(uid);
    }

    private void CheckRadioAccess()
    {
        if (_radioAccessChecks.Count == 0)
            return;

        var changes = _radioAccessChecks.ToArray();
        _radioAccessChecks.Clear();

        foreach (var uid in changes)
        {
            if (TerminatingOrDeleted(uid) || !_devices.TryGetValue(uid, out var state))
                continue;

            if (state.PinnedOwner is { } pinned && !HasRadioAccess(uid, pinned))
                state.PinnedOwner = null;

            foreach (var viewer in _ui.GetActors(uid, DepartmentRadioUiKey.Key).ToArray())
            {
                if (!HasRadioAccess(uid, viewer))
                    _ui.CloseUi(uid, DepartmentRadioUiKey.Key, viewer);
            }
        }
    }

    private void ClearRadioPins()
    {
        _radioAccessChecks.Clear();
        foreach (var (uid, state) in _devices)
        {
            state.PinnedOwner = null;
            QueueRadioAccessCheck(uid);
        }
    }
}
