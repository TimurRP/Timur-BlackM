using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.RiftHotspot;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftEmergingComponent : Component
{
    [DataField, AutoNetworkedField]
    public Vector2 Origin;

    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    [DataField, AutoNetworkedField]
    public TimeSpan FlightDuration = TimeSpan.FromSeconds(1.1);

    [DataField, AutoNetworkedField]
    public TimeSpan LandDuration = TimeSpan.FromSeconds(0.45);

    [DataField, AutoNetworkedField]
    public float ArcHeight = 1.4f;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#9B4DFF");
}
