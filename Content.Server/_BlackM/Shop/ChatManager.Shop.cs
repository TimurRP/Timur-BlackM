using Content.Server._BlackM.Shop;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Managers;

internal sealed partial class ChatManager
{
    [Dependency] private ShopEntitlementsManager _shopEntitlements = default!;

    private string ApplyShopOocColor(ICommonSession player, string message, string wrappedMessage)
    {
        if (!_shopEntitlements.TryGetOocColor(player.UserId, out var color))
            return wrappedMessage;

        return Loc.GetString("chat-manager-send-ooc-patron-wrap-message",
            ("patronColor", color), ("playerName", player.Name), ("message", FormattedMessage.EscapeText(message)));
    }
}
