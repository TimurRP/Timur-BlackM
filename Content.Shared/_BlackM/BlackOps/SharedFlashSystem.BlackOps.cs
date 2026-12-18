using Content.Shared._BlackM.BlackOps;
using Content.Shared.Inventory;
using Content.Shared.Overlays;

namespace Content.Shared.Flash;

public abstract partial class SharedFlashSystem
{
    [Dependency] private InventorySystem _blackOpsInventory = default!;

    private void ApplyBlackOpsGogglesPenalty(EntityUid target, ref TimeSpan flashDuration, ref TimeSpan? stunDuration)
    {
        if (!_blackOpsInventory.TryGetSlotEntity(target, "head", out var helmet)
            || !TryComp<BlackOpsGogglesComponent>(helmet, out var goggles)
            || !TryComp<NightVisionComponent>(helmet, out var vision)
            || !vision.Enabled)
            return;

        flashDuration *= goggles.FlashMultiplier;
        stunDuration *= goggles.FlashMultiplier;
    }
}
