using System.Numerics;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.RiftHotspot;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftHotspotComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Radius = 3f;

    [DataField, AutoNetworkedField]
    public float VisualRadius = 1.5f;

    [DataField, AutoNetworkedField]
    public float PullRadius = 3.5f;

    [DataField, AutoNetworkedField]
    public float PullStrength = 4.5f;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#9B4DFF");

    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.8f;

    [DataField, AutoNetworkedField]
    public TimeSpan OpenDuration = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField]
    public TimeSpan CollapseDuration = TimeSpan.FromSeconds(2.5);

    [DataField, AutoNetworkedField]
    public TimeSpan OpenStart;

    [DataField, AutoNetworkedField]
    public TimeSpan? CollapseStart;

    [DataField, AutoNetworkedField]
    public bool Breached;

    [DataField, AutoNetworkedField]
    public bool Sealed;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class RiftFearComponent : Component
{
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.75f;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftCoreComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan? BreakStart;

    [DataField, AutoNetworkedField]
    public TimeSpan BreakDuration = TimeSpan.FromSeconds(12);

    [DataField, AutoNetworkedField]
    public EntityUid? Breaker;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#C58BFF");
}

[RegisterComponent, NetworkedComponent]
public sealed partial class RiftDisruptorComponent : Component
{
    [DataField]
    public float Range = 2.5f;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftJumpPadComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#FF9A3C");

    [DataField]
    public string Fixture = "rift-pad";

    [ViewVariables]
    public Vector2 Target;

    [ViewVariables]
    public EntityUid? Grid;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(2.4);

    [DataField]
    public float Height = 3.2f;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftLeapComponent : Component
{
    [DataField, AutoNetworkedField]
    public Vector2 From;

    [DataField, AutoNetworkedField]
    public Vector2 To;

    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(2.4);

    [DataField, AutoNetworkedField]
    public float Height = 3.2f;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#FF9A3C");
}

[ByRefEvent]
public readonly record struct RiftLeapLandedEvent(Vector2 Position);

[Serializable, NetSerializable]
public enum RiftFlashKind : byte
{
    Vanish,
    Burst,
    Shatter,
    Ripple,
    Mote,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftFlashComponent : Component
{
    [DataField, AutoNetworkedField]
    public RiftFlashKind Kind = RiftFlashKind.Burst;

    [DataField, AutoNetworkedField]
    public float Radius = 1f;

    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(0.8);

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#9B4DFF");

    [DataField, AutoNetworkedField]
    public TimeSpan Start;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftPortalVisualComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Radius = 0.9f;

    [DataField, AutoNetworkedField]
    public float Presence = 1f;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#35C2C6");

    [DataField, AutoNetworkedField]
    public TimeSpan OpenDuration = TimeSpan.FromSeconds(0.9);

    [DataField, AutoNetworkedField]
    public TimeSpan Start;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftAtmosphereComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color DeepColor = Color.FromHex("#3B1F6B");

    [DataField, AutoNetworkedField]
    public Color FarColor = Color.FromHex("#6A3FA8");

    [DataField, AutoNetworkedField]
    public Color NearColor = Color.FromHex("#4A7FB0");

    [DataField, AutoNetworkedField]
    public Color MistColor = Color.FromHex("#B9A2E8");

    [DataField, AutoNetworkedField]
    public float Density = 1f;

    [DataField, AutoNetworkedField]
    public float MistDensity = 0.5f;

    [DataField, AutoNetworkedField]
    public int Seed;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftDebrisComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Depth = 1f;

    [DataField, AutoNetworkedField]
    public float Drift = 0.35f;

    [DataField, AutoNetworkedField]
    public float Period = 9f;

    [DataField, AutoNetworkedField]
    public float Spin = 6f;

    [DataField, AutoNetworkedField]
    public float Phase;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RiftPocketMoodComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Calm = Color.FromHex("#56467E");

    [DataField, AutoNetworkedField]
    public Color Anger = Color.FromHex("#A3263F");

    [DataField, AutoNetworkedField]
    public Color Flash = Color.FromHex("#FF8A8A");

    [DataField, AutoNetworkedField]
    public Color Aftermath = Color.FromHex("#6B1A2C");

    [DataField, AutoNetworkedField]
    public TimeSpan? BreakStart;

    [DataField, AutoNetworkedField]
    public TimeSpan BreakDuration = TimeSpan.FromSeconds(12);

    [DataField, AutoNetworkedField]
    public TimeSpan? ShatterStart;

    [DataField, AutoNetworkedField]
    public TimeSpan ShatterDuration = TimeSpan.FromSeconds(5);
}

[RegisterComponent]
public sealed partial class RiftHotspotSpawnMarkerComponent : Component
{
    [DataField]
    public float BusyRadius = 3f;
}

[Serializable, NetSerializable]
public sealed partial class RiftCoreBreakDoAfterEvent : SimpleDoAfterEvent
{
}

public static class RiftHotspotMath
{
    public static float Presence(RiftHotspotComponent hotspot, TimeSpan now)
    {
        var open = hotspot.OpenDuration <= TimeSpan.Zero
            ? 1f
            : Math.Clamp((float) ((now - hotspot.OpenStart) / hotspot.OpenDuration), 0f, 1f);
        var value = Smooth(open);

        if (hotspot.CollapseStart is { } collapse)
        {
            var progress = hotspot.CollapseDuration <= TimeSpan.Zero
                ? 1f
                : Math.Clamp((float) ((now - collapse) / hotspot.CollapseDuration), 0f, 1f);
            var flare = progress < 0.2f ? 1f + progress * 0.75f : 1.15f * (1f - Smooth((progress - 0.2f) / 0.8f));
            value *= flare;
        }

        return value;
    }

    public static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
