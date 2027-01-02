using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public static class BMHelicopterVisibility
{
    public const int Layer = 1 << 5;
}

[Serializable, NetSerializable]
public enum BMHelicopterVisualLayers : byte
{
    Body,
    RotorBlur,
    Rotor,
    TailRotor,
    NavLeft,
    NavRight,
    Beacon,
    Strobe,
}

[Serializable, NetSerializable]
public enum BMHelicopterShadowLayers : byte
{
    Hull,
    HullSoft,
    Rotor,
    RotorBlur,
    Dust,
}

[Serializable, NetSerializable]
public enum BMHelicopterHatchVisuals : byte
{
    Open,
}
