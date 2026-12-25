using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._BlackM.CustomHair;
using Content.Shared._BlackM.CustomHair;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed record HairDrawingAccess(bool CanDraw, DateTime? ExpiresUtc);

public sealed partial class ServerDbManager
{
    public Task<HairDrawingAccess> GetHairDrawingAccessAsync(NetUserId owner)
        => RunDbCommand(() => _db.GetHairDrawingAccessAsync(owner));

    public Task<HairAdminAccount[]> SearchHairAdminAccountsAsync(string query, int page)
        => RunDbCommand(() => _db.SearchHairAdminAccountsAsync(query, page));

    public Task<HairAdminAccount?> GetHairAdminAccountAsync(string account)
        => RunDbCommand(() => _db.GetHairAdminAccountAsync(account));

    public Task<bool> ModerateHairAsync(NetUserId target, NetUserId? actor, string source, HairAdminOperation operation,
        string reason, DateTime? untilUtc = null, Guid? styleId = null, int expectedRevision = 0)
        => RunDbCommand(() => _db.ModerateHairAsync(target, actor, source, operation, reason, untilUtc, styleId, expectedRevision));
}

public abstract partial class ServerDbBase
{
    private sealed record HairAccountRow(Guid UserId, string? Name, bool Granted, bool Banned, DateTime? Until, string? Reason)
    {
        public HairAdminAccount ToAccount(DateTime now, HairStyleInfo[] styles)
        {
            var active = Banned && (Until == null || Until > now);
            return new HairAdminAccount(UserId, Name ?? UserId.ToString(), Granted, active,
                active && Until is {} time ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : null,
                active ? Reason ?? string.Empty : string.Empty, styles);
        }
    }

    public async Task<HairDrawingAccess> GetHairDrawingAccessAsync(NetUserId owner)
    {
        await using var lease = await GetDb();
        var row = await lease.DbContext.Preference.Where(p => p.UserId == owner.UserId)
            .Select(p => new { p.CustomHairGranted, p.CustomHairBanned, p.CustomHairBanUntilUtc }).SingleOrDefaultAsync();
        if (row == null)
            return new HairDrawingAccess(false, null);
        var active = row.CustomHairBanned && (row.CustomHairBanUntilUtc == null || row.CustomHairBanUntilUtc > DateTime.UtcNow);
        return new HairDrawingAccess(row.CustomHairGranted && !active,
            active && row.CustomHairBanUntilUtc is {} end ? DateTime.SpecifyKind(end, DateTimeKind.Utc) : null);
    }

    public async Task<HairAdminAccount[]> SearchHairAdminAccountsAsync(string query, int page)
    {
        query = query.Trim();
        if (query.Length > 64 || page is < 0 or > 100000)
            return [];

        var now = DateTime.UtcNow;
        await using var lease = await GetDb();
        var db = lease.DbContext;
        var accounts = from pref in db.Preference.AsNoTracking()
                       join player in db.Player.AsNoTracking() on pref.UserId equals player.UserId into players
                       from player in players.DefaultIfEmpty()
                       select new { Pref = pref, Name = (string?)player.LastSeenUserName };

        if (Guid.TryParse(query, out var id))
            accounts = accounts.Where(s => s.Pref.UserId == id);
        else if (query == string.Empty)
            accounts = accounts.Where(s => s.Pref.CustomHairGranted || (s.Pref.CustomHairBanned &&
                (s.Pref.CustomHairBanUntilUtc == null || s.Pref.CustomHairBanUntilUtc > now)) ||
                db.Set<CustomHairStyle>().Any(style => style.PreferenceId == s.Pref.Id));
        else if (query.Length >= 2)
        {
            var prefix = query.ToLowerInvariant();
            accounts = accounts.Where(s => s.Name != null && s.Name.ToLower().StartsWith(prefix));
        }
        else
            return [];

        var rows = await accounts.OrderBy(s => s.Name ?? string.Empty).ThenBy(s => s.Pref.UserId)
            .Skip(page * 12).Take(12)
            .Select(s => new HairAccountRow(s.Pref.UserId, s.Name, s.Pref.CustomHairGranted, s.Pref.CustomHairBanned,
                s.Pref.CustomHairBanUntilUtc, s.Pref.CustomHairBanReason)).ToArrayAsync();
        return rows.Select(s => s.ToAccount(now, [])).ToArray();
    }

    public async Task<HairAdminAccount?> GetHairAdminAccountAsync(string account)
    {
        account = account.Trim();
        if (account.Length is 0 or > 64)
            return null;

        await using var lease = await GetDb();
        var db = lease.DbContext;
        if (!Guid.TryParse(account, out var id))
        {
            var needle = account.ToLowerInvariant();
            var ids = await db.Player.Where(p => p.LastSeenUserName.ToLower() == needle)
                .Select(p => p.UserId).Take(2).ToArrayAsync();
            if (ids.Length != 1)
                return null;
            id = ids[0];
        }

        var row = await db.Preference.Where(p => p.UserId == id)
            .Select(p => new HairAccountRow(p.UserId,
                db.Player.Where(r => r.UserId == p.UserId).Select(r => r.LastSeenUserName).FirstOrDefault(),
                p.CustomHairGranted, p.CustomHairBanned, p.CustomHairBanUntilUtc, p.CustomHairBanReason))
            .SingleOrDefaultAsync();
        if (row == null)
            return null;
        var styles = await HairLibrary(db, new NetUserId(id)).OrderBy(s => s.LibrarySlot).Select(HairMetadata).ToArrayAsync();
        return row.ToAccount(DateTime.UtcNow, styles);
    }

    public async Task<bool> ModerateHairAsync(NetUserId target, NetUserId? actor, string source, HairAdminOperation operation,
        string reason, DateTime? untilUtc = null, Guid? styleId = null, int expectedRevision = 0)
    {
        reason = reason.Trim();
        source = source.Trim();
        if (!Enum.IsDefined(operation) || source.Length is 0 or > 32 || source.Any(char.IsControl) ||
            reason.Length > 256 || reason.Any(char.IsControl) ||
            (operation is HairAdminOperation.Ban or HairAdminOperation.Delete && reason.Length == 0) ||
            (untilUtc is {} end && (end.Kind != DateTimeKind.Utc || operation != HairAdminOperation.Ban)) ||
            (operation == HairAdminOperation.Delete ? styleId == null || styleId == Guid.Empty || expectedRevision <= 0
                : styleId != null || expectedRevision != 0))
            return false;

        await _hairWriter.WaitAsync();
        try
        {
            var now = DateTime.UtcNow;
            if (untilUtc <= now)
                return false;
            await using var lease = await GetDb();
            var db = lease.DbContext;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var owner = await db.Preference.SingleOrDefaultAsync(p => p.UserId == target.UserId);
            if (owner == null)
                return false;
            string? orphan = null;
            switch (operation)
            {
                case HairAdminOperation.Grant:
                case HairAdminOperation.Revoke:
                    owner.CustomHairGranted = operation == HairAdminOperation.Grant;
                    break;
                case HairAdminOperation.Ban:
                    owner.CustomHairBanned = true;
                    owner.CustomHairBanReason = reason;
                    owner.CustomHairBanUntilUtc = untilUtc;
                    break;
                case HairAdminOperation.Unban:
                    owner.CustomHairBanned = false;
                    owner.CustomHairBanReason = null;
                    owner.CustomHairBanUntilUtc = null;
                    break;
                case HairAdminOperation.Delete:
                    var style = await db.Set<CustomHairStyle>().SingleOrDefaultAsync(s => s.PreferenceId == owner.Id && s.Id == styleId);
                    if (style == null || style.Revision != expectedRevision)
                        return false;
                    orphan = style.AssetHash;
                    db.Remove(style);
                    break;
            }
            db.Add(new CustomHairAudit
            {
                Id = Guid.NewGuid(), Actor = actor?.UserId, Source = source, Target = owner.UserId,
                TimeUtc = now, Operation = operation.ToString(), Reason = reason, UntilUtc = untilUtc,
                StyleId = styleId, Revision = styleId == null ? null : expectedRevision,
            });
            await db.SaveChangesAsync();
            if (orphan != null)
                await RemoveUnreferencedHairAsset(db, orphan);
            await tx.CommitAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
        finally
        {
            _hairWriter.Release();
        }
    }
}
