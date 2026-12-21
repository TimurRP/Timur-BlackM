using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Guidebook;

[Prototype]
public sealed partial class FieldManualTopicPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public string Category { get; private set; } = default!;
    [DataField] public int Order { get; private set; }
    [DataField(required: true)] public string Title { get; private set; } = default!;
    [DataField(required: true)] public string Summary { get; private set; } = default!;
    [DataField(required: true)] public List<string> Steps { get; private set; } = new();
    [DataField] public string? Tip { get; private set; }
    [DataField] public List<EntProtoId> Icons { get; private set; } = new();
}
