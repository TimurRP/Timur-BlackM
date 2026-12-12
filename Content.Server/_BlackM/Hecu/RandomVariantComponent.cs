using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Hecu;

[RegisterComponent]
public sealed partial class RandomVariantComponent : Component
{
    [DataField(required: true)]
    public List<EntProtoId> Variants = new();
}
