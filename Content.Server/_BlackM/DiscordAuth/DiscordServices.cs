using Content.Server._BlackM.Shop;
using Robust.Shared.IoC;

namespace Content.Server._BlackM.DiscordAuth;

internal static class DiscordServices
{
    public static void Register(IDependencyCollection dependencies)
    {
        dependencies.Register<DiscordAuthManager>();
        dependencies.Register<ShopEntitlementsManager>();
    }

    public static void Initialize(IDependencyCollection dependencies)
    {
        dependencies.Resolve<DiscordAuthManager>().Initialize();
        dependencies.Resolve<ShopEntitlementsManager>().Initialize();
    }
}
