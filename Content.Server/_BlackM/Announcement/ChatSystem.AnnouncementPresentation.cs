using Content.Server._BlackM.Announcement;
using Content.Shared._BlackM.Announcement;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    private static readonly Color BlackMAnnouncementAccent = Color.FromHex("#9fb4cc");

    [Dependency] private AnnouncementSpeakerSystem _announcementSpeaker = default!;

    public void PlayBlackMAnnouncementSound(SoundSpecifier? sound, Filter filter, AudioParams? audioParams = null)
    {
        _announcementSpeaker.PlayAnnouncement(sound, filter, audioParams);
    }

    public void PlayBlackMAnnouncementSound(ResolvedSoundSpecifier sound, Filter filter, AudioParams? audioParams = null)
    {
        _announcementSpeaker.PlayAnnouncement(sound, filter, audioParams);
    }

    private void DispatchBlackMAnnouncement(
        Filter audience,
        string message,
        string wrappedMessage,
        EntityUid source,
        string sender,
        Color? color,
        string? signature,
        bool publicJournal = false,
        EntityUid? eventRule = null,
        bool eventCompleted = false)
    {
        var hasPopup = !string.IsNullOrWhiteSpace(message);
        var popupRecipients = Filter.Empty();
        var chatRecipients = Filter.Empty();
        foreach (var session in audience.Recipients)
        {
            if (hasPopup && session.Status == SessionStatus.InGame && session.AttachedEntity != null)
                popupRecipients.AddPlayer(session);
            else
                chatRecipients.AddPlayer(session);
        }

        _chatManager.ChatMessageToManyFiltered(chatRecipients, ChatChannel.Radio, message, wrappedMessage, source,
            hideChat: false, recordReplay: true, colorOverride: color);
        if (!hasPopup)
            return;

        var text = string.IsNullOrWhiteSpace(signature) ? message : $"{message}\n{signature}";
        var displaySender = FormattedMessage.RemoveMarkupPermissive(sender);
        var title = Loc.GetString("blackm-announce-system-title");
        var accent = color ?? BlackMAnnouncementAccent;
        EntityManager.System<AnnouncementJournalSystem>().Record(displaySender, title, text, accent,
            audience.Recipients, publicJournal, eventRule, eventCompleted);
        if (popupRecipients.Count == 0)
            return;

        var duration = Math.Clamp(4f + text.Length / 20f, 5f, 15f);
        var announcement = new AnnouncementBroadcastEvent(null, displaySender, title,
            text, accent, duration, useConsoleIcon: true, fallbackWrapped: wrappedMessage);
        RaiseNetworkEvent(announcement, popupRecipients, recordReplay: false);
    }

    internal void DispatchBlackMFormattedAnnouncement(
        Filter filter,
        string message,
        string sender,
        Color color,
        EntityUid? eventRule = null,
        bool eventCompleted = false)
    {
        var wrapped = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", message));
        DispatchBlackMAnnouncement(filter, FormattedMessage.RemoveMarkupPermissive(message), wrapped, default,
            sender, color, null, eventRule: eventRule, eventCompleted: eventCompleted);
    }

    internal void DispatchBlackMStationRuleAnnouncement(
        Filter filter,
        EntityUid rule,
        string message,
        Color? color,
        bool completed)
    {
        var sender = Loc.GetString("chat-manager-sender-announcement");
        var wrapped = WrapAnnouncement(sender, message, null);
        DispatchBlackMAnnouncement(filter, message, wrapped, default, sender, color, null,
            publicJournal: true, eventRule: rule, eventCompleted: completed);
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement from {sender}: {message}");
    }
}
