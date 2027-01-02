using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server._BlackM.Belly;

public interface IBellyAccessStore
{
    Task<bool?> GetBellyGrantedAsync(NetUserId user);
    Task<bool> SetBellyGrantedAsync(NetUserId user, bool granted);
}
