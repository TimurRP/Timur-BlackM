using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <inheritdoc />
    public override void DispatchGlobalAnnouncement(
        string message,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null,
        string? signature = null
        )
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = WrapAnnouncement(sender, message, signature);
        DispatchBlackMAnnouncement(Filter.Broadcast(), message, wrappedMessage, default, sender, colorOverride, signature, publicJournal: true); // BlackM
        if (playSound)
        {
            PlayBlackMAnnouncementSound(announcementSound ?? DefaultAnnouncementSound, Filter.Broadcast(), AudioParams.Default.WithVolume(-2f)); // BlackM
        }
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Global station announcement from {sender}: {message}");
    }

    /// <inheritdoc />
    public override void DispatchFilteredAnnouncement(
        Filter filter,
        string message,
        EntityUid? source = null,
        string? sender = null,
        bool playSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null,
        string? signature = null)
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = WrapAnnouncement(sender, message, signature);
        DispatchBlackMAnnouncement(filter, message, wrappedMessage, source ?? default, sender, colorOverride, signature); // BlackM
        if (playSound)
        {
            PlayBlackMAnnouncementSound(announcementSound ?? DefaultAnnouncementSound, filter, AudioParams.Default.WithVolume(-2f)); // BlackM
        }
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement from {sender}: {message}");
    }

    /// <inheritdoc />
    public override void DispatchStationAnnouncement(
        EntityUid source,
        string message,
        string? sender = null,
        bool playDefaultSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null,
        string? signature = null)
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = WrapAnnouncement(sender, message, signature);
        var station = _stationSystem.GetOwningStation(source);

        if (station == null)
        {
            // you can't make a station announcement without a station
            return;
        }

        if (!TryComp<StationDataComponent>(station, out var stationDataComp)) return;

        var filter = _stationSystem.GetInStation(stationDataComp);

        DispatchBlackMAnnouncement(filter, message, wrappedMessage, source, sender, colorOverride, signature); // BlackM

        if (playDefaultSound)
        {
            PlayBlackMAnnouncementSound(announcementSound ?? DefaultAnnouncementSound, filter, AudioParams.Default.WithVolume(-2f)); // BlackM
        }

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement on {station} from {sender}: {message}");
    }

    private string WrapAnnouncement(string sender, string message, string? signature)
    {
        var escapedMessage = FormattedMessage.EscapeText(message);
        return string.IsNullOrWhiteSpace(signature)
            ? Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", escapedMessage))
            : Loc.GetString("chat-manager-sender-announcement-wrap-message-signed", ("sender", sender), ("message", escapedMessage), ("signature", FormattedMessage.EscapeText(signature)));
    }
}
