using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.RiftHotspot;

[RegisterComponent, Access(typeof(RiftHotspotRuleSystem))]
public sealed partial class RiftHotspotRuleComponent : Component
{
    [DataField]
    public EntProtoId Prototype = "RiftHotspotBlackM";

    [ViewVariables]
    public EntityUid? Spawned;
}
