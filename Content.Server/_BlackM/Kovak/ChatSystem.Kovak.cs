using Content.Shared.Chat;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    public void SendKovakStatus(EntityUid source, string speaker, string message, Color color)
    {
        var line = $"{speaker}: {message}";
        var wrapped = ApplyPhraseColor(FormattedMessage.EscapeText(line), color);
        SendInVoiceRange(ChatChannel.Local, message, wrapped, source, ChatTransmitRange.Normal);
    }
}
