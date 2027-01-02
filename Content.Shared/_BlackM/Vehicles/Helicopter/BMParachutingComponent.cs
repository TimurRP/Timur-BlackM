using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BMParachutingComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Start;

    [DataField, AutoNetworkedField]
    public float Duration = 4f;

    [DataField, AutoNetworkedField]
    public float Height = 3.5f;

    [DataField, AutoNetworkedField]
    public Vector2 Drift;

    [DataField, AutoNetworkedField]
    public float SteerSpeed = 1.6f;

    [DataField, AutoNetworkedField]
    public EntityUid? Helicopter;

    [DataField]
    public int SearchRadius = 4;

    [DataField]
    public SoundSpecifier? LandSound;

    [ViewVariables]
    public bool Landed;
}
