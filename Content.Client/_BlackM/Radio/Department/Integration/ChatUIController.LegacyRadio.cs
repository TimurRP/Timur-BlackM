using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    private void FocusLegacyRadioDraft()
    {
        if ((CanSendChannels & ChatSelectChannel.Radio) == 0)
            return;

        foreach (var chat in _chats)
        {
            if (!chat.Main)
                continue;

            var input = chat.ChatInput.Input;
            var draft = input.Text.TrimStart();
            if (draft.Length == 0 || (!PrefixToChannel.ContainsKey(draft[0]) && !HasLegacyRadioPrefix(draft)))
                input.SetText($"{SharedChatSystem.RadioCommonPrefix}{input.Text}", invokeEvent: true);

            chat.Focus();
            break;
        }
    }

    private bool UpdateLegacyRadioSelection(ChatBox box, ChatSelectChannel prefixChannel)
    {
        var selector = box.ChatInput.ChannelSelector;
        if (box.SelectedChannel == ChatSelectChannel.Radio)
        {
            var input = box.ChatInput.Input;
            var draft = input.Text.TrimStart();
            if (draft.Length > 0 && !PrefixToChannel.ContainsKey(draft[0]) && !HasLegacyRadioPrefix(draft))
                input.SetText($"{SharedChatSystem.RadioCommonPrefix}{input.Text}");

            var fallback = (SelectableChannels & ChatSelectChannel.Local) != 0
                ? ChatSelectChannel.Local
                : ChatSelectChannel.OOC;
            selector.Select(fallback);
            return true;
        }

        if (prefixChannel != ChatSelectChannel.Radio)
            return false;

        var text = box.ChatInput.Input.Text.TrimStart();
        if (!HasLegacyRadioPrefix(text))
            return false;

        var prefixLength = text.Length == 1 || text[0] == SharedChatSystem.RadioCommonPrefix || char.IsWhiteSpace(text[1])
            ? 1
            : 2;

        selector.UpdateChannelSelectButton(box.SelectedChannel, null);
        selector.Text = text[..prefixLength];
        return true;
    }

    private static bool HasLegacyRadioPrefix(ReadOnlySpan<char> text)
    {
        return text.Length != 0 && text[0] is
            SharedChatSystem.RadioCommonPrefix or SharedChatSystem.RadioChannelPrefix or SharedChatSystem.RadioChannelAltPrefix;
    }
}
