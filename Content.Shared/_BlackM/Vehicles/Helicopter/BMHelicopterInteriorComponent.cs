using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BMHelicopterInteriorComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Helicopter;

    [DataField, AutoNetworkedField]
    public BMHelicopterState State = BMHelicopterState.Off;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan StateStart;

    [DataField, AutoNetworkedField]
    public bool JumpReady;

    [DataField, AutoNetworkedField]
    public float LoopVolume = -3f;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? LoopSound;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? WindSound;

    [ViewVariables]
    public List<EntityUid> Lights = new();

    [ViewVariables]
    public List<EntityUid> Hatches = new();

    [ViewVariables]
    public List<EntityUid> Cockpits = new();
}

[RegisterComponent, NetworkedComponent]
public sealed partial class BMHelicopterCockpitComponent : Component
{
    [ViewVariables]
    public EntityUid? Helicopter;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMHelicopterHatchComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Side = 1;

    [ViewVariables]
    public EntityUid? Helicopter;

    [ViewVariables]
    public TimeSpan CloseAt;
}
