// SPDX-FileCopyrightText: 2026 BlackM Project
// SPDX-License-Identifier: CC-BY-SA-3.0

using Content.Shared.Flash;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Shared._BlackM.Kovak;

public sealed partial class KovakVisorFlashSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.SubscribeWithRelay<KovakHelmetComponent, FlashAttemptEvent>(OnFlashAttempt,
            baseEvent: false, held: false);
    }

    private void OnFlashAttempt(Entity<KovakHelmetComponent> ent, ref FlashAttemptEvent args)
    {
        if (!ent.Comp.IsOpen &&
            _inventory.TryGetSlotEntity(args.Target, "head", out var helmet) && helmet == ent.Owner)
            args.Cancelled = true;
    }
}
