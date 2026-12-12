using Content.Shared.DeviceConfigurator.Components;
﻿using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Interaction;
using Content.Shared.DragDrop;

namespace Content.Shared._BlackM.CrystalResearch;

public sealed partial class ZenCrystalChamberInteractionSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _slots = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ZenCrystalChamberComponent, CanDropTargetEvent>(OnCanDrop);
        SubscribeLocalEvent<ZenCrystalChamberComponent, DragDropTargetEvent>(OnDrop);
        SubscribeLocalEvent<ZenCrystalChamberComponent, InteractHandEvent>(OnHand,
            after: new[] { typeof(ItemSlotsSystem) });
        SubscribeLocalEvent<ZenCrystalChamberComponent, InteractUsingEvent>(OnUsing,
            after: new[] { typeof(ItemSlotsSystem) });
    }

    // BlackM: replace the old Goob drag target with this chamber's normal slot rules.
    private void OnCanDrop(Entity<ZenCrystalChamberComponent> ent, ref CanDropTargetEvent args)
    {
        if (GetDragSlot(ent, args.Dragged) is { } slot)
            args.CanDrop |= _slots.CanInsert(ent.Owner, slot, args.Dragged, args.User);
    }

    private void OnDrop(Entity<ZenCrystalChamberComponent> ent, ref DragDropTargetEvent args)
    {
        if (!args.Handled && GetDragSlot(ent, args.Dragged) is { } slot)
            args.Handled = _slots.TryInsert(ent.Owner, slot, args.Dragged, args.User);
    }

    private ItemSlot? GetDragSlot(Entity<ZenCrystalChamberComponent> ent, EntityUid item)
    {
        if (!ent.Comp.Resonator && !ent.Comp.LidOpen)
            return null;

        if (HasComp<ZenCrystalResearchComponent>(item))
            return _slots.TryGetSlot(ent.Owner, "zen_crystal_sample", out var sample) ? sample : null;

        return HasComp<ZenGrowthMediumComponent>(item) &&
            _slots.TryGetSlot(ent.Owner, "zen_growth_medium", out var medium) ? medium : null;
    }

    private void OnHand(Entity<ZenCrystalChamberComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Resonator || !ent.Comp.LidOpen)
            return;

        args.Handled = true;
        var close = new ZenCrystalCloseLidEvent(args.User);
        RaiseLocalEvent(ent, ref close);
    }

    private void OnUsing(Entity<ZenCrystalChamberComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Resonator || !ent.Comp.LidOpen ||
            HasComp<ZenCrystalResearchComponent>(args.Used) || HasComp<ZenGrowthMediumComponent>(args.Used) ||
            HasComp<ZenCrystalLabToolComponent>(args.Used) || HasComp<NetworkConfiguratorComponent>(args.Used))
            return;

        args.Handled = true;
        var close = new ZenCrystalCloseLidEvent(args.User);
        RaiseLocalEvent(ent, ref close);
    }
}

[ByRefEvent]
public readonly record struct ZenCrystalCloseLidEvent(EntityUid User);
