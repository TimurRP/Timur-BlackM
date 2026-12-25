using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.CustomHair;

[Serializable, NetSerializable]
public enum HairAdminAction : byte
{
    Search, Select, Preview, Grant, Revoke, Ban, Unban, Delete,
}

[Serializable, NetSerializable]
public sealed record HairAdminOwner(Guid UserId, string Name, bool Granted, bool Banned, DateTime? Expires, string Reason);

[Serializable, NetSerializable]
public sealed class HairModerationRequest : EuiMessageBase
{
    public HairAdminAction Action;
    public int Serial;
    public string Query = string.Empty;
    public int Page;
    public Guid OwnerId;
    public Guid StyleId;
    public int Revision;
    public string Reason = string.Empty;
    public int Minutes;
}

[Serializable, NetSerializable]
public sealed class HairModerationState : EuiStateBase
{
    public string Query = string.Empty;
    public int Page;
    public bool HasNext;
    public HairAdminOwner[] Owners = Array.Empty<HairAdminOwner>();
    public HairAdminOwner? Owner;
    public HairStyleInfo[] Styles = Array.Empty<HairStyleInfo>();
    public Guid? PreviewId;
    public int PreviewRevision;
    public byte[] Pixels = Array.Empty<byte>();
    public bool CanManage;
    public string Status = "hair-mod-status-ready";
    public int Serial;
}
