using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.CustomHair;

[Serializable, NetSerializable]
public sealed record HairStyleInfo(Guid Id, string Name, string BaseMarking, string AssetHash, int Revision);
