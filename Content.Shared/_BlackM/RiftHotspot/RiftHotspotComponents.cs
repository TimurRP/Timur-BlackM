using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.RiftHotspot;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftHotspotComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Radius = 4.5f;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#9B4DFF");

    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.75f;

    [DataField, AutoNetworkedField]
    public TimeSpan OpenDuration = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField]
    public TimeSpan CollapseDuration = TimeSpan.FromSeconds(2.5);

    [DataField, AutoNetworkedField]
    public TimeSpan OpenStart;

    [DataField, AutoNetworkedField]
    public TimeSpan? CollapseStart;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class RiftFearComponent : Component
{
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.75f;
}
