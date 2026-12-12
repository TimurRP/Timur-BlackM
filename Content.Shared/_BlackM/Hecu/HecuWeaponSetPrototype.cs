using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Hecu;

[Prototype]
public sealed partial class HecuWeaponSetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Label;

    [DataField(required: true)]
    public EntProtoId Icon;

    [DataField(required: true)]
    public List<EntProtoId> Contents = new();
}
