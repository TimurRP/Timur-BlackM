using System.Threading.Tasks;
using Content.Shared._BlackM.CustomHair;
using Robust.Shared.Network;

namespace Content.Server._BlackM.CustomHair;

public enum HairAdminOperation { Grant, Revoke, Ban, Unban, Delete }

public sealed record HairAdminAccount(Guid UserId, string Name, bool Granted, bool Banned, DateTime? BanUntilUtc,
    string BanReason, HairStyleInfo[] Styles);

public interface ICustomHairStore
{
    Task<HairStyleInfo[]> ListHairStylesAsync(NetUserId owner);
    Task<HairStyleInfo?> GetHairStyleAsync(NetUserId owner, Guid styleId);
    Task<HairStyleInfo?> SaveHairStyleAsync(NetUserId owner, Guid? id, int expectedRevision, string name, string baseMarking, string hash, byte[] bytes);
    Task<bool> DeleteHairStyleAsync(NetUserId owner, Guid id, int expectedRevision);
    Task<byte[]?> GetHairAssetAsync(string hash);
    Task<bool> IsCustomHairBannedAsync(NetUserId owner);
    Task<bool> IsCustomHairGrantedAsync(NetUserId owner);
    Task<Content.Server.Database.HairDrawingAccess> GetHairDrawingAccessAsync(NetUserId owner);
    Task<HairAdminAccount[]> SearchHairAdminAccountsAsync(string query, int page);
    Task<HairAdminAccount?> GetHairAdminAccountAsync(string account);
    Task<bool> ModerateHairAsync(NetUserId target, NetUserId? actor, string source, HairAdminOperation operation,
        string reason, DateTime? untilUtc = null, Guid? styleId = null, int expectedRevision = 0);
}
