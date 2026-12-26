using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Shove;

[Serializable, NetSerializable]
public enum ShoveStyle : byte
{
    Random,
    Boop,
    Yeet,
    Pancake,
    Spin,
    Jelly,
}

public sealed partial class ShoveActionEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed class ShoveAnimationEvent(
    NetEntity target,
    Vector2 direction,
    ShoveStyle style,
    float length,
    float intensity,
    float squash,
    float hopHeight,
    int spins) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly Vector2 Direction = direction;
    public readonly ShoveStyle Style = style;
    public readonly float Length = length;
    public readonly float Intensity = intensity;
    public readonly float Squash = squash;
    public readonly float HopHeight = hopHeight;
    public readonly int Spins = spins;
}

[Serializable, NetSerializable]
public sealed class ShoveLungeEvent(NetEntity performer, Vector2 direction, float intensity) : EntityEventArgs
{
    public readonly NetEntity Performer = performer;
    public readonly Vector2 Direction = direction;
    public readonly float Intensity = intensity;
}
