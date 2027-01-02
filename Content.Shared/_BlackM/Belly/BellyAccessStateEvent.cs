using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Belly;

[Serializable, NetSerializable]
public sealed class BellyAccessStateEvent(bool granted) : EntityEventArgs
{
    public readonly bool Granted = granted;
}
