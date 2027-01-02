using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public sealed partial class ServerDbManager
{
    public Task<bool?> GetBellyGrantedAsync(NetUserId user)
        => RunDbCommand(() => _db.GetBellyGrantedAsync(user));

    public Task<bool> SetBellyGrantedAsync(NetUserId user, bool granted)
        => RunDbCommand(() => _db.SetBellyGrantedAsync(user, granted));
}

public abstract partial class ServerDbBase
{
    public async Task<bool?> GetBellyGrantedAsync(NetUserId user)
    {
        await using var lease = await GetDb();
        return await lease.DbContext.Preference
            .Where(p => p.UserId == user.UserId)
            .Select(p => (bool?) p.BellyGranted)
            .SingleOrDefaultAsync();
    }

    public async Task<bool> SetBellyGrantedAsync(NetUserId user, bool granted)
    {
        await using var lease = await GetDb();
        var pref = await lease.DbContext.Preference.SingleOrDefaultAsync(p => p.UserId == user.UserId);
        if (pref == null)
            return false;

        pref.BellyGranted = granted;
        await lease.DbContext.SaveChangesAsync();
        return true;
    }
}
