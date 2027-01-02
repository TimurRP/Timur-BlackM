using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMHelicopterGunnerComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Helicopter;

    [DataField, AutoNetworkedField]
    public int Side = 1;

    [ViewVariables]
    public EntityUid? Seat;

    [ViewVariables]
    public TimeSpan NextShot;

    [ViewVariables]
    public int Shots;

    [ViewVariables]
    public TimeSpan NextWarning;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BMHelicopterBulletComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ArmAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndAt;
}
