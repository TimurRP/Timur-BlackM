using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Belly;

[Prototype]
public sealed partial class BellySizePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<MarkingPrototype> Marking;

    [DataField(required: true)]
    public ProtoId<DisplacementDataPrototype> Displacement;

    [DataField]
    public ProtoId<DisplacementDataPrototype>? FemaleJumpsuitDisplacement;

    [DataField]
    public int Size;
}
