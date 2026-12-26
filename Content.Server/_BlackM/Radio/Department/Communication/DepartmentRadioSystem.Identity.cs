using System.Globalization;
using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared._BlackM.Radio;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Radio;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioSystem
{
    [Dependency] private IAdminManager _radioAdmins = default!;
    [Dependency] private SharedMindSystem _radioMinds = default!;

    private readonly Dictionary<EntityUid, int> _radioNumbers = new();
    private readonly Dictionary<EntityUid, string> _radioCallsigns = new();
    private readonly Dictionary<string, EntityUid> _radioCallsignOwners = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan CallsignRequestCooldown = TimeSpan.FromMilliseconds(400);
    private readonly Dictionary<EntityUid, TimeSpan> _nextCallsignRequest = new();
    private readonly Dictionary<EntityUid, CallsignRequest> _deferredCallsignRequests = new();
    private readonly HashSet<MsgChatMessage> _monitoredHeadsetPackets = new();
    private int _nextRadioNumber;

    private readonly record struct CallsignRequest(EntityUid Radio, EntityUid User, string? Callsign);

    private sealed record PendingTransmission(EntityUid Radio, EntityUid Sender, RadioChannelPrototype Channel, string Text)
    {
        public bool Monitored;
    }

    private void OnRadioRoundCleanup(RoundRestartCleanupEvent args)
    {
        ClearRadioPins();
        _nextActiveNoise.Clear();
        _radioNumbers.Clear();
        _radioCallsigns.Clear();
        _radioCallsignOwners.Clear();
        _nextCallsignRequest.Clear();
        _deferredCallsignRequests.Clear();
        _monitoredHeadsetPackets.Clear();
        _headsetChatDispatches.Clear();
        _nextRadioNumber = 0;
        _lastPacket = null;
        _lastLine = null;
    }

    private EntityUid GetRadioCharacter(EntityUid sender) =>
        _radioMinds.TryGetMind(sender, out var mindId, out _) ? mindId : sender;

    private string GetAssignedCallsign(EntityUid sender) =>
        _radioCallsigns.GetValueOrDefault(GetRadioCharacter(sender), string.Empty);

    private int GetRadioNumber(EntityUid character)
    {
        if (!_radioNumbers.TryGetValue(character, out var number))
        {
            number = ++_nextRadioNumber;
            _radioNumbers.Add(character, number);
        }

        return number;
    }

    private string FormatRadioNumber(int number) =>
        Loc.GetString("blackm-dept-radio-operator-id", ("number", number.ToString("D3", CultureInfo.InvariantCulture)));

    private string GetPublicCallsign(EntityUid sender)
    {
        var character = GetRadioCharacter(sender);
        var number = GetRadioNumber(character);
        return _radioCallsigns.TryGetValue(character, out var callsign) ? callsign : FormatRadioNumber(number);
    }

    private static bool IsCallsignLetter(char character) =>
        character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= 'А' and <= 'Я' or >= 'а' and <= 'я' or 'Ё' or 'ё';

    private DepartmentRadioCallsignStatus SetCallsign(EntityUid character, string? callsign)
    {
        if (callsign == null || callsign.Length > DepartmentRadioComponent.MaxCallsignLength ||
            callsign.Any(letter => !IsCallsignLetter(letter)))
            return DepartmentRadioCallsignStatus.Invalid;

        if (callsign.Length == 0)
        {
            if (_radioCallsigns.Remove(character, out var old))
                _radioCallsignOwners.Remove(old);

            return DepartmentRadioCallsignStatus.Cleared;
        }

        if (_radioCallsignOwners.TryGetValue(callsign, out var owner) && owner != character)
            return DepartmentRadioCallsignStatus.InUse;

        if (_radioCallsigns.TryGetValue(character, out var previous))
            _radioCallsignOwners.Remove(previous);

        _radioCallsigns[character] = callsign;
        _radioCallsignOwners[callsign] = character;
        return DepartmentRadioCallsignStatus.Updated;
    }

    private bool CanSetRadioCallsign(EntityUid radio, EntityUid user)
    {
        return CanOperate(radio, user) && _ui.IsUiOpen(radio, DepartmentRadioUiKey.Key, user) &&
            TryComp<ActorComponent>(user, out var actor) && actor.PlayerSession.AttachedEntity == user;
    }

    private void OnSetCallsign(EntityUid uid, DepartmentRadioComponent component, DepartmentRadioSetCallsignMessage args)
    {
        var user = args.Actor;
        if (!CanSetRadioCallsign(uid, user))
            return;

        var character = GetRadioCharacter(user);
        var callsign = args.Callsign is { Length: <= DepartmentRadioComponent.MaxCallsignLength } ? args.Callsign : null;
        var request = new CallsignRequest(uid, user, callsign);
        if (_nextCallsignRequest.GetValueOrDefault(character) > _timing.CurTime)
        {
            _deferredCallsignRequests[character] = request;
            return;
        }

        _deferredCallsignRequests.Remove(character);
        ApplyCallsignRequest(character, request);
    }

    private void ProcessCallsignRequests()
    {
        foreach (var (character, request) in _deferredCallsignRequests)
        {
            if (_nextCallsignRequest.GetValueOrDefault(character) > _timing.CurTime)
                continue;

            _deferredCallsignRequests.Remove(character);
            if (CanSetRadioCallsign(request.Radio, request.User) && GetRadioCharacter(request.User) == character)
                ApplyCallsignRequest(character, request);
        }
    }

    private void ApplyCallsignRequest(EntityUid character, CallsignRequest request)
    {
        _nextCallsignRequest[character] = _timing.CurTime + CallsignRequestCooldown;
        var (uid, user, callsign) = request;
        var previous = _radioCallsigns.GetValueOrDefault(character, string.Empty);
        var unchanged = string.Equals(previous, callsign, StringComparison.Ordinal);
        var result = unchanged
            ? previous.Length == 0 ? DepartmentRadioCallsignStatus.Cleared : DepartmentRadioCallsignStatus.Updated
            : SetCallsign(character, callsign);

        if (!unchanged && result is DepartmentRadioCallsignStatus.Updated or DepartmentRadioCallsignStatus.Cleared)
        {
            UpdateViewer(uid, user);
            if (TryComp<UserInterfaceUserComponent>(user, out var viewer))
            {
                foreach (var (device, openKeys) in viewer.OpenInterfaces)
                {
                    if (device != uid && openKeys.Contains(DepartmentRadioUiKey.Key) && HasComp<DepartmentRadioComponent>(device))
                        UpdateViewer(device, user);
                }
            }
        }

        _ui.ServerSendUiMessage(uid, DepartmentRadioUiKey.Key, new DepartmentRadioCallsignFeedbackMessage(result), user);
    }

    internal string? GetPendingCallsign(EntityUid sender, RadioChannelPrototype channel)
    {
        return _typed is { } typed && typed.Sender == sender && typed.Channel == channel
            ? GetPublicCallsign(sender)
            : null;
    }

    internal void MonitorAcceptedHandheld(EntityUid radio, EntityUid sender, MsgChatMessage packet)
    {
        if (_typed is not { } typed || typed.Radio != radio || typed.Sender != sender || typed.Monitored)
            return;

        typed.Monitored = true;
        RaiseNetworkEvent(new DepartmentRadioTransmitPulseEvent(GetNetEntity(sender)),
            Filter.Pvs(sender, entityManager: EntityManager));
        SendRadioMonitor(sender, typed.Channel, typed.Text, packet);
    }

    private void SendRadioMonitor(EntityUid sender, RadioChannelPrototype channel, string text, MsgChatMessage packet)
    {
        var recipients = _radioAdmins.ActiveAdmins
            .Where(admin => _radioAdmins.HasAdminFlag(admin, AdminFlags.Adminchat))
            .ToList();
        if (recipients.Count == 0)
            return;

        var name = _radioMinds.TryGetMind(sender, out _, out var mind) && !string.IsNullOrWhiteSpace(mind.CharacterName)
            ? mind.CharacterName
            : Name(sender);
        var character = GetRadioCharacter(sender);
        var number = FormatRadioNumber(GetRadioNumber(character));
        var message = _radioCallsigns.TryGetValue(character, out var callsign)
            ? Loc.GetString("blackm-dept-radio-admin-line-callsign",
                ("channel", channel.LocalizedName), ("number", number), ("name", name), ("callsign", callsign), ("message", text))
            : Loc.GetString("blackm-dept-radio-admin-line",
                ("channel", channel.LocalizedName), ("number", number), ("name", name), ("message", text));
        var wrapped = $"[bold]{FormattedMessage.EscapeText(message)}[/bold]";
        _chat.ChatMessageToMany(ChatChannel.AdminChat, message, wrapped, EntityUid.Invalid,
            hideChat: false, recordReplay: false, recipients.Select(admin => admin.Channel),
            colorOverride: Color.FromHex("#55D6CF"));
        GetHeadsetDispatch(packet).MonitorRecipients.UnionWith(recipients);
    }
}