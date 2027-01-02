using Content.Shared._BlackM.Belly;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Belly;

[RegisterComponent]
public sealed partial class BellyVisualsComponent : Component
{
    [ViewVariables]
    public ProtoId<BellySizePrototype>? Size;

    [ViewVariables]
    public EntityUid? Organ;

    [ViewVariables]
    public readonly HashSet<object> BodyKeys = new();
}
