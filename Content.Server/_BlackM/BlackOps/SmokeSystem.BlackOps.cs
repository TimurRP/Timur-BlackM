using Content.Shared._BlackM.BlackOps;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;

namespace Content.Server.Fluids.EntitySystems;

public sealed partial class SmokeSystem
{
    [Dependency] private InventorySystem _blackOpsInventory = default!;

    private bool BlackOpsMaskFiltersSmoke(EntityUid target)
    {
        return _blackOpsInventory.TryGetSlotEntity(target, "mask", out var mask)
            && HasComp<BlackOpsGasFilterComponent>(mask)
            && TryComp<IngestionBlockerComponent>(mask, out var blocker)
            && blocker.Enabled;
    }
}
