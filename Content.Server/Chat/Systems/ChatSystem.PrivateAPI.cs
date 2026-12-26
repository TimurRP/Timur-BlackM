using System.Linq;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Radio;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    private void SendEntitySpeak(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        string? nameOverride,
        bool hideLog = false,
        bool ignoreActionBlocker = false,
        Robust.Shared.Maths.Color? phraseColor = null // BlackM
        )
    {
        if (!_actionBlocker.CanSpeak(source) && !ignoreActionBlocker)
            return;

        var message = TransformSpeech(source, originalMessage);

        if (message.Length == 0)
            return;

        var speech = GetSpeechVerb(source, message);

        // get the entity's apparent name (if no override provided).
        string name;
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            // Check for a speech verb override
            if (nameEv.SpeechVerb != null && ProtoMan.Resolve(nameEv.SpeechVerb, out var proto))
                speech = proto;
        }

        // BlackM
        var verb = Loc.GetString(_random.Pick(speech.SpeechVerbStrings));
        var text = ApplyPhraseColor(FormattedMessage.EscapeText(message), phraseColor);
        string Wrap(string speaker)
        {
            var label = ChatNameLinks
                ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(speaker)}\" entity=\"{GetNetEntity(source)}\" entitynamecolor=\"true\"]"
                : FormattedMessage.EscapeText(speaker);
            return Loc.GetString(speech.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message",
                ("entityName", label), ("verb", verb), ("fontType", speech.FontId), ("fontSize", speech.FontSize),
                ("message", text));
        }

        var observerMessage = AnonymousSpeakerName(source, name, nameOverride) is {} realName ? Wrap(realName) : null;
        SendInVoiceRange(ChatChannel.Local, message, Wrap(name), source, range, observerMessage: observerMessage);

        var ev = new EntitySpokeEvent(source, message, null, null);
        RaiseLocalEvent(source, ev, true);

        // To avoid logging any messages sent by entities that are not players, like vendors, cloning, etc.
        // Also doesn't log if hideLog is true.
        if (!HasComp<ActorComponent>(source) || hideLog)
            return;

        if (originalMessage == message)
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {source} as {name}: {originalMessage}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {source}: {originalMessage}.");
        }
        else
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {source} as {name}, original: {originalMessage}, transformed: {message}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {source}, original: {originalMessage}, transformed: {message}.");
        }
    }

    private void SendEntityWhisper(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        RadioChannelPrototype? channel,
        string? nameOverride,
        bool hideLog = false,
        bool ignoreActionBlocker = false,
        Robust.Shared.Maths.Color? phraseColor = null // BlackM
        )
    {
        if (!_actionBlocker.CanSpeak(source) && !ignoreActionBlocker)
            return;

        var message = TransformSpeech(source, FormattedMessage.RemoveMarkupOrThrow(originalMessage));
        if (message.Length == 0)
            return;

        var obfuscatedMessage = ObfuscateMessageReadability(message, 0.2f);

        // get the entity's name by visual identity (if no override provided).
        string nameIdentity = FormattedMessage.EscapeText(nameOverride ?? Identity.Name(source, EntityManager));
        // get the entity's name by voice (if no override provided).
        string name;
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
        }
        var observerName = AnonymousSpeakerName(source, name, nameOverride); // BlackM
        name = FormattedMessage.EscapeText(name);

        var wrappedMessage = Loc.GetString("chat-manager-entity-whisper-wrap-message",
            ("entityName", name), ("message", ApplyPhraseColor(FormattedMessage.EscapeText(message), phraseColor))); // BlackM

        // BlackM
        var observerMessage = observerName == null ? null : Loc.GetString("chat-manager-entity-whisper-wrap-message",
            ("entityName", FormattedMessage.EscapeText(observerName)),
            ("message", ApplyPhraseColor(FormattedMessage.EscapeText(message), phraseColor)));

        var wrappedobfuscatedMessage = Loc.GetString("chat-manager-entity-whisper-wrap-message",
            ("entityName", nameIdentity), ("message", ApplyPhraseColor(FormattedMessage.EscapeText(obfuscatedMessage), phraseColor))); // BlackM

        var wrappedUnknownMessage = Loc.GetString("chat-manager-entity-whisper-unknown-wrap-message",
            ("message", ApplyPhraseColor(FormattedMessage.EscapeText(obfuscatedMessage), phraseColor))); // BlackM


        foreach (var (session, data) in GetRecipients(source, WhisperMuffledRange))
        {
            EntityUid listener;

            if (session.AttachedEntity is not { Valid: true } playerEntity)
                continue;
            listener = session.AttachedEntity.Value;

            if (MessageRangeCheck(session, data, range) != MessageRangeCheckResult.Full)
                continue; // Won't get logged to chat, and ghosts are too far away to see the pop-up, so we just won't send it to them.

            if (data.Range <= WhisperClearRange || data.Observer)
                _chatManager.ChatMessageToOne(ChatChannel.Whisper, message, RecipientMessage(listener, wrappedMessage, observerMessage), source, false, session.Channel); // BlackM
            //If listener is too far, they only hear fragments of the message
            else if (_examineSystem.InRangeUnOccluded(source, listener, WhisperMuffledRange))
                _chatManager.ChatMessageToOne(ChatChannel.Whisper, obfuscatedMessage, wrappedobfuscatedMessage, source, false, session.Channel);
            //If listener is too far and has no line of sight, they can't identify the whisperer's identity
            else
                _chatManager.ChatMessageToOne(ChatChannel.Whisper, obfuscatedMessage, wrappedUnknownMessage, source, false, session.Channel);
        }

        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Whisper, message, wrappedMessage, GetNetEntity(source), null, MessageRangeHideChatForReplay(range)));

        var ev = new EntitySpokeEvent(source, message, channel, obfuscatedMessage);
        RaiseLocalEvent(source, ev, true);
        if (!hideLog)
            if (originalMessage == message)
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {source} as {name}: {originalMessage}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {source}: {originalMessage}.");
            }
            else
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {source} as {name}, original: {originalMessage}, transformed: {message}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {source}, original: {originalMessage}, transformed: {message}.");
            }
    }

    protected override void SendEntityEmote(
        EntityUid source,
        string action,
        ChatTransmitRange range,
        string? nameOverride,
        bool hideLog = false,
        bool checkEmote = true,
        bool ignoreActionBlocker = false,
        NetUserId? author = null
        ) => SendEntityEmoteWithColor(source, action, range, nameOverride, hideLog, checkEmote, ignoreActionBlocker, author, null); // BlackM

    // BlackM
    private static string ApplyPhraseColor(string sanitizedText, Robust.Shared.Maths.Color? color) =>
        color is { } c ? $"[color={c.ToHex()}]{sanitizedText}[/color]" : sanitizedText;

    // BlackM
    private void SendEntityEmoteWithColor(EntityUid source, string action, ChatTransmitRange range, string? nameOverride,
        bool hideLog, bool checkEmote, bool ignoreActionBlocker, NetUserId? author, Robust.Shared.Maths.Color? phraseColor)
    {
        if (!_actionBlocker.CanEmote(source) && !ignoreActionBlocker)
            return;

        // get the entity's apparent name (if no override provided).
        var ent = Identity.Entity(source, EntityManager);
        var publicName = nameOverride ?? Identity.Name(source, EntityManager); // BlackM
        string name = FormattedMessage.EscapeText(publicName);
        var text = ApplyPhraseColor(FormattedMessage.RemoveMarkupOrThrow(action), phraseColor);
        string Wrap(string escapedName, EntityUid speaker) => Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", escapedName), ("entity", speaker), ("message", text));

        if (checkEmote &&
            !TryEmoteChatInput(source, action))
            return;

        // BlackM
        var observerMessage = AnonymousSpeakerName(source, publicName, nameOverride) is {} realName
            ? Wrap(FormattedMessage.EscapeText(realName), source)
            : null;
        SendInVoiceRange(ChatChannel.Emotes, action, Wrap(name, ent), source, range, author, observerMessage);
        if (!hideLog)
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {source} as {name}: {action}");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {source}: {action}");
    }

    // ReSharper disable once InconsistentNaming
    private void SendLOOC(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        if (_adminManager.IsAdmin(player))
        {
            if (!_adminLoocEnabled) return;
        }
        else if (!_loocEnabled) return;

        // If crit player LOOC is disabled, don't send the message at all.
        if (!_critLoocEnabled && _mobStateSystem.IsCritical(source))
            return;

        // BlackM
        var text = FormattedMessage.EscapeText(message);
        string Wrap(string speaker)
        {
            var label = ChatNameLinks
                ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(speaker)}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.LOOC.TextColor().ToHex()}\"]"
                : FormattedMessage.EscapeText(speaker);
            return Loc.GetString("chat-manager-entity-looc-wrap-message", ("entityName", label), ("message", text));
        }

        var publicName = Identity.Name(source, EntityManager);
        var observerMessage = AnonymousSpeakerName(source, publicName, null) is {} realName ? Wrap(realName) : null;
        SendInVoiceRange(ChatChannel.LOOC, message, Wrap(publicName), source,
            hideChat ? ChatTransmitRange.HideChat : ChatTransmitRange.Normal, player.UserId, observerMessage);
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"LOOC from {source}: {message}");
    }

    private void SendDeadChat(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        if (!_adminManager.IsAdmin(player) && !_deadChatEnabled)
            return;

        var clients = GetDeadChatClients();
        string wrappedMessage;
        if (_adminManager.IsAdmin(player))
        {
            var userName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(player.Channel.UserName)}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.Dead.TextColor().ToHex()}\"]" : FormattedMessage.EscapeText(player.Channel.UserName);
            wrappedMessage = Loc.GetString("chat-manager-send-admin-dead-chat-wrap-message",
                ("adminChannelName", Loc.GetString("chat-manager-admin-channel-name")),
                ("userName", (userName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Admin dead chat from {source}: {message}");
        }
        else
        {
            var playerName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(Name(source))}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.Dead.TextColor().ToHex()}\"]" : FormattedMessage.EscapeText(Name(source));
            wrappedMessage = Loc.GetString("chat-manager-send-dead-chat-wrap-message",
                ("deadChannelName", Loc.GetString("chat-manager-dead-channel-name")),
                ("playerName", (playerName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Dead chat from {source}: {message}");
        }

        _chatManager.ChatMessageToMany(ChatChannel.Dead, message, wrappedMessage, source, hideChat, true, clients.ToList(), author: player.UserId);
    }
}
