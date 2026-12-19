using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Cargo;

[RegisterComponent]
public sealed partial class CargoOrderBlacklistComponent : Component
{
    [DataField]
    public HashSet<ProtoId<CargoProductPrototype>> Products = [];
}
