using System.Data;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._BlackM.CustomHair;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed partial class ServerDbManager
{
    public Task<HairStyleInfo[]> ListHairStylesAsync(NetUserId owner)
        => RunDbCommand(() => _db.ListHairStylesAsync(owner));

    public Task<HairStyleInfo?> GetHairStyleAsync(NetUserId owner, Guid styleId)
        => RunDbCommand(() => _db.GetHairStyleAsync(owner, styleId));

    public Task<HairStyleInfo?> SaveHairStyleAsync(NetUserId owner, Guid? id, int expectedRevision, string name, string baseMarking, string hash, byte[] bytes)
        => RunDbCommand(() => _db.SaveHairStyleAsync(owner, id, expectedRevision, name, baseMarking, hash, bytes));

    public Task<bool> DeleteHairStyleAsync(NetUserId owner, Guid id, int expectedRevision)
        => RunDbCommand(() => _db.DeleteHairStyleAsync(owner, id, expectedRevision));

    public Task<byte[]?> GetHairAssetAsync(string hash)
        => RunDbCommand(() => _db.GetHairAssetAsync(hash));

    public Task<bool> IsCustomHairBannedAsync(NetUserId owner)
        => RunDbCommand(() => _db.IsCustomHairBannedAsync(owner));

    public Task<bool> IsCustomHairGrantedAsync(NetUserId owner)
        => RunDbCommand(() => _db.IsCustomHairGrantedAsync(owner));

}

public abstract partial class ServerDbBase
{
    private readonly SemaphoreSlim _hairWriter = new(1, 1);

    private static readonly Expression<Func<CustomHairStyle, HairStyleInfo>> HairMetadata =
        s => new HairStyleInfo(s.Id, s.Name, s.BaseMarking, s.AssetHash, s.Revision);

    private static IQueryable<CustomHairStyle> HairLibrary(ServerDbContext db, NetUserId user)
        => db.Set<CustomHairStyle>().Where(s => s.Preference.UserId == user.UserId);

    public async Task<HairStyleInfo[]> ListHairStylesAsync(NetUserId owner)
    {
        await using var lease = await GetDb();
        return await HairLibrary(lease.DbContext, owner).OrderBy(s => s.LibrarySlot).Select(HairMetadata).ToArrayAsync();
    }

    public async Task<HairStyleInfo?> GetHairStyleAsync(NetUserId owner, Guid styleId)
    {
        await using var lease = await GetDb();
        return await HairLibrary(lease.DbContext, owner).Where(s => s.Id == styleId).Select(HairMetadata).SingleOrDefaultAsync();
    }

    public async Task<byte[]?> GetHairAssetAsync(string hash)
    {
        await using var lease = await GetDb();
        return await lease.DbContext.Set<CustomHairAsset>().Where(a => a.Hash == hash).Select(a => a.Payload).SingleOrDefaultAsync();
    }

    public async Task<bool> IsCustomHairBannedAsync(NetUserId owner)
    {
        await using var lease = await GetDb();
        var now = DateTime.UtcNow;
        return await lease.DbContext.Preference.AnyAsync(p => p.UserId == owner.UserId && p.CustomHairBanned &&
            (p.CustomHairBanUntilUtc == null || p.CustomHairBanUntilUtc > now));
    }

    public async Task<bool> IsCustomHairGrantedAsync(NetUserId owner)
    {
        await using var lease = await GetDb();
        var now = DateTime.UtcNow;
        return await lease.DbContext.Preference.AnyAsync(p => p.UserId == owner.UserId && p.CustomHairGranted &&
            (!p.CustomHairBanned || p.CustomHairBanUntilUtc <= now));
    }

    public async Task<HairStyleInfo?> SaveHairStyleAsync(NetUserId owner, Guid? id, int expectedRevision,
        string name, string baseMarking, string hash, byte[] bytes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 32 || baseMarking.Length > 128 ||
            bytes.Length is < HairPixelCodec.MinLength or > HairPixelCodec.MaxLength || Convert.ToHexStringLower(SHA256.HashData(bytes)) != hash)
            return null;

        await _hairWriter.WaitAsync();
        try
        {
            await using var lease = await GetDb();
            var db = lease.DbContext;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var now = DateTime.UtcNow;
            var pref = await db.Preference.Where(p => p.UserId == owner.UserId && p.CustomHairGranted &&
                    (!p.CustomHairBanned || p.CustomHairBanUntilUtc <= now))
                .Select(p => (int?)p.Id).SingleOrDefaultAsync();
            if (pref == null)
                return null;

            var library = db.Set<CustomHairStyle>().Where(s => s.PreferenceId == pref.Value);
            string? oldHash = null;
            CustomHairStyle style;
            if (id is { } editing)
            {
                var existing = await library.SingleOrDefaultAsync(s => s.Id == editing);
                if (existing == null || existing.Revision != expectedRevision || existing.Revision == int.MaxValue)
                    return null;

                style = existing;
                oldHash = style.AssetHash;
            }
            else
            {
                if (expectedRevision != 0)
                    return null;
                var occupied = await library.Select(s => s.LibrarySlot).ToListAsync();
                var slot = Enumerable.Range(0, 8).FirstOrDefault(i => !occupied.Contains(i), -1);
                if (slot < 0)
                    return null;
                style = new CustomHairStyle { Id = Guid.NewGuid(), LibrarySlot = slot, PreferenceId = pref.Value };
                db.Add(style);
            }

            if (!await db.Set<CustomHairAsset>().AnyAsync(a => a.Hash == hash))
                db.Add(new CustomHairAsset { Hash = hash, Payload = bytes });

            style.Name = name;
            style.BaseMarking = baseMarking;
            style.AssetHash = hash;
            style.Revision++;
            await db.SaveChangesAsync();
            if (oldHash != null && oldHash != hash)
                await RemoveUnreferencedHairAsset(db, oldHash);
            await tx.CommitAsync();
            return new HairStyleInfo(style.Id, style.Name, style.BaseMarking, style.AssetHash, style.Revision);
        }
        catch (DbUpdateException)
        {
            return null;
        }
        finally
        {
            _hairWriter.Release();
        }
    }

    public async Task<bool> DeleteHairStyleAsync(NetUserId owner, Guid id, int expectedRevision)
    {
        await _hairWriter.WaitAsync();
        try
        {
            await using var lease = await GetDb();
            var db = lease.DbContext;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var style = await db.Set<CustomHairStyle>().SingleOrDefaultAsync(s => s.Id == id && s.Preference.UserId == owner.UserId);
            if (style == null || style.Revision != expectedRevision)
                return false;
            db.Remove(style);
            await db.SaveChangesAsync();
            await RemoveUnreferencedHairAsset(db, style.AssetHash);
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

    private static Task<int> RemoveUnreferencedHairAsset(ServerDbContext db, string hash)
        => db.Set<CustomHairAsset>().Where(a => a.Hash == hash && !db.Set<CustomHairStyle>().Any(s => s.AssetHash == a.Hash)).ExecuteDeleteAsync();
}
