using Content.Server._BlackM.Cargo;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    private bool IsCargoOrderBlacklisted(EntityUid console, ProtoId<CargoProductPrototype> product)
    {
        return TryComp<CargoOrderBlacklistComponent>(console, out var blacklist) && blacklist.Products.Contains(product);
    }
}
