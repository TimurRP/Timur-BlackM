using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Movement;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class PacedSprintComponent : Component
{
    [DataField]
    public float RampSeconds = 0.35f;

    [DataField]
    public SoundSpecifier? StartSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/sprint_start.ogg");

    [DataField]
    public float TopSpeedFactor = 0.96f;

    [DataField]
    public float StaminaPerSecond = 12f;

    [AutoNetworkedField]
    public bool? SprintActive;

    [AutoNetworkedField]
    public bool Winded;

    [AutoNetworkedField]
    public bool SprintReleaseRequired;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ExhaustionStandUntil;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Started;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextCost;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextStartSound;
}
