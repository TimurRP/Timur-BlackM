using System.Linq;
using Content.Server.Chat.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Shared._BlackM.Radio;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private RadioSfxSystem _sfx = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    private static readonly SoundSpecifier SendSound = new SoundCollectionSpecifier("BlackMDepartmentRadioSend");
    private static readonly SoundSpecifier ReceiveSound = new SoundCollectionSpecifier("BlackMDepartmentRadioReceive");
    private static readonly SoundSpecifier OpenSound = new SoundCollectionSpecifier("BlackMDepartmentRadioOpen");
    private static readonly SoundSpecifier CloseSound = new SoundCollectionSpecifier("BlackMDepartmentRadioClose");
    private static readonly SoundSpecifier ActiveNoise = new SoundCollectionSpecifier("BlackMDepartmentRadioActiveNoise");
    private static readonly SoundSpecifier IdleSound = new SoundCollectionSpecifier("BlackMDepartmentRadioIdle");
    private static readonly TimeSpan ActiveNoiseInterval = TimeSpan.FromSeconds(4.1);
    private const int HistoryCapacity = 32;

    private readonly Dictionary<EntityUid, Device> _devices = new();
    private readonly Dictionary<EntityUid, TimeSpan> _nextActiveNoise = new();
    private TimeSpan _nextSweep;
    private MsgChatMessage? _lastPacket;
    private DepartmentRadioLine? _lastLine;
    private PendingTransmission? _typed;

    private sealed class Device
    {
        public readonly List<DepartmentRadioLine> History = new(HistoryCapacity);
        public TimeSpan NextIdle;
        public TimeSpan NextSend;
        public EntityUid? PinnedOwner;
        public EntityUid? AudibleViewer;
    }

    public override void Initialize()
    {
        base.Initialize();
        InitializeRadioAccess();
        SubscribeLocalEvent<DepartmentRadioComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<DepartmentRadioComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<DepartmentRadioComponent, EncryptionChannelsChangedEvent>(OnKeysChanged);
        SubscribeLocalEvent<DepartmentRadioComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<DepartmentRadioComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<DepartmentRadioComponent, BoundUserInterfaceMessageAttempt>(OnAttempt);
        SubscribeLocalEvent<DepartmentRadioComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<DepartmentRadioComponent, DepartmentRadioRequestStateMessage>(OnRequest);
        SubscribeLocalEvent<DepartmentRadioComponent, DepartmentRadioSetCallsignMessage>(OnSetCallsign);
        SubscribeLocalEvent<DepartmentRadioComponent, DepartmentRadioSendMessage>(OnSend);
        SubscribeLocalEvent<DepartmentRadioComponent, RadioReceiveEvent>(OnReceive);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRadioRoundCleanup);
    }

    private TimeSpan NextIdle() => _timing.CurTime + TimeSpan.FromSeconds(_random.Next(55, 126));

    private Device State(EntityUid uid)
    {
        if (!_devices.TryGetValue(uid, out var state))
            _devices.Add(uid, state = new Device { NextIdle = NextIdle() });

        return state;
    }

    private void OnStartup(EntityUid uid, DepartmentRadioComponent component, ComponentStartup args)
    {
        State(uid);
        if (TryComp<EncryptionKeyHolderComponent>(uid, out var keys))
            SyncChannels(uid, keys);
    }

    private void OnShutdown(EntityUid uid, DepartmentRadioComponent component, ComponentShutdown args)
    {
        _devices.Remove(uid);
        _radioAccessChecks.Remove(uid);
    }

    private void OnKeysChanged(EntityUid uid, DepartmentRadioComponent component, EncryptionChannelsChangedEvent args)
    {
        if (!TerminatingOrDeleted(uid))
            SyncChannels(uid, args.Component);
    }

    private void SyncChannels(EntityUid uid, EncryptionKeyHolderComponent keys)
    {
        var receiver = EnsureComp<ActiveRadioComponent>(uid);
        receiver.Channels = new(keys.Channels);
        receiver.ReceiveAllChannels = false;
        State(uid).History.RemoveAll(line => !keys.Channels.Contains(line.Channel));
        UpdateViewer(uid);
    }

    private bool Toggle(EntityUid uid, EntityUid user)
    {
        if (!CanOperate(uid, user))
            return false;

        _ui.TryToggleUi(uid, DepartmentRadioUiKey.Key, user);
        return true;
    }

    private void OnActivate(EntityUid uid, DepartmentRadioComponent component, ActivateInWorldEvent args)
    {
        if (!args.Handled && Toggle(uid, args.User))
            args.Handled = true;
    }

    private void OnUse(EntityUid uid, DepartmentRadioComponent component, UseInHandEvent args)
    {
        if (!args.Handled && Toggle(uid, args.User))
            args.Handled = true;
    }

    private void OnAttempt(Entity<DepartmentRadioComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (Equals(args.UiKey, DepartmentRadioUiKey.Key) && !CanOperate(ent.Owner, args.Actor))
            args.Cancel();
    }

    private void OnOpened(EntityUid uid, DepartmentRadioComponent component, BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, DepartmentRadioUiKey.Key))
            return;

        var user = args.Actor;
        if (!_ui.IsUiOpen(uid, DepartmentRadioUiKey.Key, user) || !CanOperate(uid, user) ||
            !TryComp<ActorComponent>(user, out var actor) || actor.PlayerSession.AttachedEntity != user)
        {
            _ui.CloseUi(uid, DepartmentRadioUiKey.Key, user);
            return;
        }

        RaiseNetworkEvent(new DepartmentRadioInitialStateEvent(GetNetEntity(uid), GetNetEntity(user),
            BuildViewerState(uid, user)), actor.PlayerSession);

        var device = State(uid);
        if (device.AudibleViewer != user)
        {
            device.AudibleViewer = user;
            _sfx.PlayDepartmentSound(OpenSound, actor.PlayerSession, -8f);
        }
    }

    private void OnRequest(EntityUid uid, DepartmentRadioComponent component, DepartmentRadioRequestStateMessage args)
    {
        UpdateViewer(uid, args.Actor);
    }

    private void UpdateViewer(EntityUid uid, EntityUid? viewer = null)
    {
        if (!_ui.IsUiOpen(uid, DepartmentRadioUiKey.Key))
            return;

        var user = viewer ?? Transform(uid).ParentUid;
        if (!_ui.IsUiOpen(uid, DepartmentRadioUiKey.Key, user) || !CanOperate(uid, user) ||
            !TryComp<ActorComponent>(user, out var actor) || actor.PlayerSession.AttachedEntity != user)
            return;

        _ui.ServerSendUiMessage(uid, DepartmentRadioUiKey.Key, BuildViewerState(uid, user), user);
    }

    private DepartmentRadioState BuildViewerState(EntityUid uid, EntityUid user)
    {
        var channels = new List<string>();
        var channelKeyPrototypes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (TryComp<EncryptionKeyHolderComponent>(uid, out var keys))
        {
            channels.AddRange(keys.Channels.Select(channel => channel.Id).OrderBy(channel => channel, StringComparer.Ordinal));
            if (keys.DefaultChannel is { } preferred && channels.Remove(preferred))
                channels.Insert(0, preferred);

            foreach (var keyUid in keys.KeyContainer.ContainedEntities)
            {
                if (!TryComp<EncryptionKeyComponent>(keyUid, out var key) || MetaData(keyUid).EntityPrototype is not { } prototype)
                    continue;

                foreach (var channel in key.Channels)
                {
                    if (keys.Channels.Contains(channel))
                        channelKeyPrototypes.TryAdd(channel.Id, prototype.ID);
                }
            }
        }

        var history = State(uid).History.Where(line => channels.Contains(line.Channel)).ToList();
        return new DepartmentRadioState(channels, history, GetAssignedCallsign(user), channelKeyPrototypes,
            IsPinnedBy(uid, user));
    }

    private void OnSend(EntityUid uid, DepartmentRadioComponent component, DepartmentRadioSendMessage args)
    {
        if (!CanOperate(uid, args.Actor) || !_ui.IsUiOpen(uid, DepartmentRadioUiKey.Key, args.Actor) ||
            !TryComp<ActorComponent>(args.Actor, out var actor) || actor.PlayerSession.AttachedEntity != args.Actor ||
            args.Text is not { Length: > 0 and <= DepartmentRadioComponent.MaxMessageLength } ||
            string.IsNullOrWhiteSpace(args.Channel) || args.Channel.Length > 64 ||
            !TryComp<EncryptionKeyHolderComponent>(uid, out var keys) || !keys.Channels.Contains(args.Channel) ||
            !_proto.TryIndex<RadioChannelPrototype>(args.Channel, out var channel))
            return;

        var text = args.Text.Trim();
        if (text.Length == 0 || text.Any(char.IsControl))
            return;

        var device = State(uid);
        if (device.NextSend > _timing.CurTime || _chat.HandleRateLimit(actor.PlayerSession) != RateLimitStatus.Allowed ||
            _chat.MessageCharacterLimit(actor.PlayerSession, text))
            return;

        device.NextSend = _timing.CurTime + TimeSpan.FromMilliseconds(600);
        var previous = _typed;
        _typed = new PendingTransmission(uid, args.Actor, channel, text);
        try
        {
            _radio.SendRadioMessage(args.Actor, text, channel, uid);
        }
        finally
        {
            _typed = previous;
        }
    }

    private void OnReceive(EntityUid uid, DepartmentRadioComponent component, ref RadioReceiveEvent args)
    {
        if (!TryComp<EncryptionKeyHolderComponent>(uid, out var keys) || !keys.Channels.Contains(args.Channel.ID))
            return;

        var signed = _typed is { } tx && tx.Radio == args.RadioSource && tx.Sender == args.MessageSource && tx.Channel == args.Channel;
        if (!signed && HasComp<HeadsetComponent>(args.RadioSource) && _monitoredHeadsetPackets.Add(args.ChatMsg))
            SendRadioMonitor(args.MessageSource, args.Channel, args.Message, args.ChatMsg);
        if (!ReferenceEquals(_lastPacket, args.ChatMsg) || _lastLine == null)
        {
            _lastPacket = args.ChatMsg;
            var sender = args.MessageSource;
            var showIdentity = signed || args.VoiceOverride == null;
            var anonymous = HasComp<Content.Shared._BlackM.AnonymousIdentity.AnonymousIdentityComponent>(sender);
            var showPortrait = showIdentity && (signed || (!anonymous &&
                Identity.Name(sender, EntityManager) != Loc.GetString("generic-unknown")));
            if (showIdentity && !signed)
            {
                var voice = new TransformSpeakerNameEvent(sender, Name(sender));
                RaiseLocalEvent(sender, voice);
                if (voice.VoiceName != Name(sender))
                    showPortrait = false;
            }
            var portrait = showPortrait ? CapturePortrait(sender, !HasObscuringFacewear(sender)) : null;
            _lastLine = new DepartmentRadioLine(args.Channel.ID, GetPublicCallsign(sender),
                signed ? _typed!.Text : args.Message, null, portrait);
        }

        var line = _lastLine;
        var device = State(uid);
        if (device.History.Count >= HistoryCapacity)
            device.History.RemoveAt(0);
        device.History.Add(line);
        device.NextIdle = NextIdle();

        if (!TryFindHolder(uid, out var holder, out var actor) || actor.PlayerSession.AttachedEntity != holder)
            return;

        var session = actor.PlayerSession;
        UpdateViewer(uid, holder);
        if (!MarkHandheldDelivery(args.ChatMsg, session))
            return;

        RaiseNetworkEvent(new DepartmentRadioAlertEvent(line), session);

        var own = args.MessageSource == holder;
        if (!own || signed || !HasComp<HeadsetComponent>(args.RadioSource))
        {
            _sfx.PlayDepartmentSound(own ? SendSound : ReceiveSound, session, own ? -7f : -9f);
            var now = _timing.CurTime;
            if (!_nextActiveNoise.TryGetValue(holder, out var nextNoise) || nextNoise <= now)
            {
                _nextActiveNoise[holder] = now + ActiveNoiseInterval;
                _sfx.PlayDepartmentSound(ActiveNoise, session, -4f);
            }
        }
    }

    private bool TryFindHolder(EntityUid uid, out EntityUid holder,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ActorComponent? actor)
    {
        holder = uid;
        for (var depth = 0; depth < 12 && _containers.TryGetContainingContainer(holder, out var container); depth++)
        {
            holder = container.Owner;
            if (TryComp(holder, out actor))
                return true;
        }

        actor = null;
        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        CheckRadioAccess();
        FlushHeadsetCopies();
        _monitoredHeadsetPackets.Clear();
        ProcessCallsignRequests();
        if (_timing.CurTime < _nextSweep)
            return;
        _nextSweep = _timing.CurTime + TimeSpan.FromSeconds(1);

        foreach (var (uid, state) in _devices)
        {
            if (state.NextIdle > _timing.CurTime)
                continue;
            state.NextIdle = NextIdle();
            if (!TryComp<EncryptionKeyHolderComponent>(uid, out var keys) || keys.Channels.Count == 0 ||
                !TryFindHolder(uid, out _, out var actor))
                continue;

            _sfx.PlayDepartmentSound(IdleSound, actor.PlayerSession, -9f);
        }
    }
}

public sealed partial class RadioSfxSystem
{
    public void PlayDepartmentSound(SoundSpecifier sound, ICommonSession player, float volume)
    {
        if (_enabled)
            PlayPrivate(sound, player, AudioParams.Default.WithVolume(volume));
    }
}