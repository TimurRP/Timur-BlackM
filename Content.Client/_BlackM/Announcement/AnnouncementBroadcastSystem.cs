using Content.Client._BlackM.WelcomeMessage;
using Content.Client.Resources;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._BlackM.Announcement;
using Content.Shared.Chat;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Announcement;

public sealed partial class AnnouncementBroadcastSystem : EntitySystem
{
    [Dependency] private IResourceCache _res = default!;
    [Dependency] private WelcomeMessageSystem _welcome = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private const string FallbackPortrait = "/Textures/_BlackM/Interface/welcome_portrait.png";
    private const string ConsolePortrait = "/Textures/_BlackM/Interface/Announcement/announcement_console.png";
    private const int ConsolePortraitFrameCount = 7;

    private const float EntityWaitSeconds = 1.5f;
    private const float ViewportWaitSeconds = 3f;
    private const int MaxQueue = 6;

    private readonly Queue<AnnouncementBroadcastEvent> _queue = new();
    private AnnouncementBroadcastEvent? _pending;
    private float _pendingWait;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<AnnouncementBroadcastEvent>(OnMessage);
    }

    private void OnMessage(AnnouncementBroadcastEvent ev)
    {
        if (!_welcome.InGameplay)
        {
            DeliverChatFallback(ev);
            return;
        }

        while (_queue.Count >= MaxQueue)
            DeliverChatFallback(_queue.Dequeue());

        _queue.Enqueue(ev);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        UpdateAmsHud();
        if (!_welcome.InGameplay)
        {
            Reset(deliverFallback: true);
            return;
        }

        if (!_welcome.CanPresent)
            return;

        if (_pending == null)
        {
            if (!_queue.TryDequeue(out var next))
                return;

            _pending = next;
            _pendingWait = 0f;
        }

        _pendingWait += frameTime;

        var ev = _pending;
        EntityUid? speaker = null;
        if (!ev.UseConsoleIcon && ev.Speaker is { } netSpeaker)
        {
            if (TryGetEntity(netSpeaker, out var uid) && uid is { } entity && HasComp<SpriteComponent>(entity))
                speaker = entity;

            if (speaker == null && _pendingWait < EntityWaitSeconds)
                return;
        }

        Texture? portrait;
        var frameCount = 1;
        if (ev.UseConsoleIcon && _res.TryGetResource<TextureResource>(ConsolePortrait, out var consoleIcon))
        {
            portrait = consoleIcon.Texture;
            frameCount = ConsolePortraitFrameCount;
        }
        else
        {
            portrait = speaker == null
                ? WelcomeMessageSystem.CropPortrait(_res.GetTexture(FallbackPortrait), new Vector2i(4, 0), new Vector2i(24, 18))
                : null;
        }

        if (_welcome.Present(new HudMessage(ev.Sender, ev.Title, ev.Text, portrait, speaker, ev.Duration,
            ChannelColor: ev.Accent, PortraitFrameCount: frameCount), playTransitionSounds: !ev.UseConsoleIcon))
        {
            _pending = null;
        }
        else if ((ev.UseConsoleIcon || ev.FallbackWrapped != null) && _pendingWait >= ViewportWaitSeconds)
        {
            DeliverChatFallback(ev);
            _pending = null;
        }
    }

    private void DeliverChatFallback(AnnouncementBroadcastEvent ev)
    {
        if (!ev.UseConsoleIcon && ev.FallbackWrapped == null)
            return;

        var wrapped = ev.FallbackWrapped ?? Loc.GetString("chat-manager-sender-announcement-wrap-message",
            ("sender", FormattedMessage.EscapeText(ev.Sender)),
            ("message", FormattedMessage.EscapeText(ev.Text)));
        var chat = new ChatMessage(ChatChannel.Radio, ev.Text, wrapped, default, null, colorOverride: ev.Accent);
        _ui.GetUIController<ChatUIController>().ProcessChatMessage(chat, speechBubble: false);
    }

    private void Reset(bool deliverFallback = false)
    {
        ClearAmsHud();
        if (deliverFallback)
        {
            if (_pending is { } pending)
                DeliverChatFallback(pending);

            while (_queue.TryDequeue(out var queued))
                DeliverChatFallback(queued);
        }

        _pending = null;
        _pendingWait = 0f;
        _queue.Clear();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Reset();
    }
}
