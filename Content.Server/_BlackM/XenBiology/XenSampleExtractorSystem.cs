using Content.Shared._BlackM.XenBiology;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.XenBiology;

public sealed partial class XenSampleExtractorSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenSampleExtractorComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<XenSampleExtractorComponent, XenSampleExtractDoAfterEvent>(OnExtractDoAfter);
    }

    private void OnAfterInteract(Entity<XenSampleExtractorComponent> extractor, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            CheckExtraction(extractor, args.User, target) is not { } extraction)
            return;

        var doAfter = new DoAfterArgs(EntityManager,
            args.User,
            extraction.Source.SampleDelay,
            new XenSampleExtractDoAfterEvent(GetNetEntity(extraction.Vial)),
            extractor,
            target: target,
            used: extractor)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
            CancelDuplicate = false,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(Loc.GetString("xen-sample-extractor-start"), target, args.User);
        args.Handled = true;
    }

    private void OnExtractDoAfter(Entity<XenSampleExtractorComponent> extractor, ref XenSampleExtractDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target ||
            CheckExtraction(extractor, args.User, target) is not { } extraction ||
            GetNetEntity(extraction.Vial) != args.Vial)
            return;

        var (source, vial, container) = extraction;
        var filledCapsule = Spawn(source.FilledCapsulePrototype, Transform(extractor).Coordinates);
        if (!_container.Remove(vial, container))
        {
            Del(filledCapsule);
            return;
        }

        if (!_container.Insert(filledCapsule, container))
        {
            Del(filledCapsule);
            _container.Insert(vial, container);
            return;
        }

        if (source.SingleUse)
            source.SampleTaken = true;
        else
            source.NextSampleTime = _timing.CurTime + source.SampleCooldown;

        Del(vial);
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("xen-sample-extractor-success"), target, args.User);
    }

    private (XenSampleSourceComponent Source, EntityUid Vial, ContainerSlot Container)? CheckExtraction(
        Entity<XenSampleExtractorComponent> extractor, EntityUid user, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
            _hands.GetActiveItem(user) != extractor.Owner ||
            !_interaction.CanAccess(user, target) ||
            !_interaction.InRangeUnobstructed(user, target))
            return null;

        if (!TryComp<XenSampleSourceComponent>(target, out var source))
        {
            _popup.PopupEntity(Loc.GetString("xen-sample-extractor-invalid-target"), target, user);
            return null;
        }

        if (source.RequireDead && !_mobs.IsDead(target))
        {
            _popup.PopupEntity(Loc.GetString("xen-sample-extractor-target-alive"), target, user);
            return null;
        }

        if (source.SingleUse && source.SampleTaken)
        {
            _popup.PopupEntity(Loc.GetString("xen-sample-extractor-source-spent"), target, user);
            return null;
        }

        if (source.NextSampleTime > _timing.CurTime)
        {
            _popup.PopupEntity(Loc.GetString("xen-sample-extractor-source-cooldown"), target, user);
            return null;
        }

        if (!_itemSlots.TryGetSlot(extractor.Owner, extractor.Comp.CapsuleSlotId, out var slot) ||
            slot.Locked || slot.ContainerSlot is not { } container ||
            slot.Item is not { } vial || EntityManager.IsQueuedForDeletion(vial))
        {
            _popup.PopupEntity(Loc.GetString("xen-sample-extractor-no-capsule"), extractor, user);
            return null;
        }

        var hasDrink = _solutionContainer.TryGetSolution(vial, "drink", out _, out var drink);
        var hasBeaker = _solutionContainer.TryGetSolution(vial, "beaker", out _, out var beaker);
        if ((!hasDrink && !hasBeaker) || (hasDrink && drink!.Volume > 0) || (hasBeaker && beaker!.Volume > 0))
        {
            _popup.PopupEntity(Loc.GetString("xen-sample-extractor-capsule-filled"), extractor, user);
            return null;
        }

        return (source, vial, container);
    }
}
