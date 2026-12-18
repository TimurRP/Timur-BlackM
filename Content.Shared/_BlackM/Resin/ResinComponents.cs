using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Resin;

[Serializable, NetSerializable]
public sealed partial class BlackMResinHarvestDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum BlackMResinVisuals : byte
{
    Full
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BlackMResinDissolvingComponent : Component
{
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(1.25);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan EndTime;

    [DataField]
    public EntityUid? Collector;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BlackMResinEmergingComponent : Component
{
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(0.65);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan EndTime;
}
