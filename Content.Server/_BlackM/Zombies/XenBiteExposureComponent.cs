using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._BlackM.Zombies;

[RegisterComponent]
public sealed partial class XenBiteExposureComponent : Component
{
    [DataField]
    public int Bites;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan ResetAt;

    [DataField]
    public bool Pending;
}
