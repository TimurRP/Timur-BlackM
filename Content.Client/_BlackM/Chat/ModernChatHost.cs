using System;
using Content.Client.UserInterface.RichText;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Chat;

internal sealed class ModernChatHost : Control, IEntityLinkClickHandler
{
    private const int FeedHistory = 24;
    private const float FadeSeconds = 0.40f;
    private static readonly Color HistoryTextTint = Color.FromHex("#D2D2D2");
    private readonly ChatBox _chat;
    private readonly IConfigurationManager _config;
    private readonly PanelContainer _editor;
    private readonly OutputPanel _output;
    private readonly ModernChatFeed _feed;
    private readonly ChatGlowLayer _historyGlow;
    private readonly ChatTypography _type;
    private readonly Stylesheet? _channelSheet;
    private readonly Stylesheet? _filterSheet;
    private Stylesheet? _baseSheet;
    private readonly ModernChatPlacement _placement;
    private readonly StyleBoxFlat _backdrop = new();
    private readonly StyleBox? _oldOutputStyle;
    private readonly Color _oldOutputModulate;
    private readonly MouseFilterMode _oldMouse;
    private readonly bool _oldVisibility;
    private StyleBox? _oldPanel;
    private float _elapsed = float.PositiveInfinity;
    private bool _rebuilding;

    public ModernChatHost(InGameScreen screen, ChatBox chat, IConfigurationManager config)
    {
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        _chat = chat;
        _config = config;
        _editor = chat.ChatWindowPanel;
        _output = chat.FindControl<OutputPanel>("Contents");
        _oldVisibility = _editor.Visible;
        _oldMouse = _editor.MouseFilter;
        _oldPanel = _editor.PanelOverride;
        _oldOutputStyle = _output.StyleBoxOverride;
        _oldOutputModulate = _output.Modulate;
        var hadFocus = chat.ChatInput.Input.HasKeyboardFocus();
        _type = new ChatTypography(IoCManager.Resolve<IResourceCache>(), UserInterfaceManager.ThemeDefaults.DefaultFont);
        _channelSheet = chat.ChatInput.ChannelSelector.Popup.Stylesheet;
        _filterSheet = chat.ChatInput.FilterButton.Popup.Stylesheet;
        chat.ChatInput.ChannelSelector.Label.StyleClasses.Add("ChatChannelCaption");
        _output.OnChildAdded += _type.ApplyLink;
        ApplyStyles();
        _feed = new ModernChatFeed(_type);
        AddChild(_feed);
        ChatGlowLayer.Wrap(_feed);
        _editor.Orphan();
        AddChild(_editor);
        _editor.MouseFilter = MouseFilterMode.Stop;
        _editor.PanelOverride = _backdrop;
        _output.StyleBoxOverride = new StyleBoxEmpty();
        _historyGlow = ChatGlowLayer.Wrap(_output);
        _output.Modulate = _oldOutputModulate * HistoryTextTint;
        _editor.Visible = false;
        _chat.ModernPresentation = this;
        _chat.ChatInput.Input.OnTextEntered += OnSubmit;
        _chat.ChatInput.Input.OnKeyBindDown += OnKeyDown;
        _placement = new ModernChatPlacement(screen, chat, this);
        _chat.Repopulate();
        _feed.Visible = false;
        if (hadFocus)
        {
            Open();
            chat.ChatInput.Input.GrabKeyboardFocus();
        }
    }

    private void ApplyStyles()
    {
        _baseSheet = UserInterfaceManager.Stylesheet;
        Stylesheet = _type.Extend(_baseSheet);
        _chat.ChatInput.ChannelSelector.Popup.Stylesheet = _channelSheet == null ? Stylesheet : _type.Extend(_channelSheet);
        _chat.ChatInput.FilterButton.Popup.Stylesheet = _filterSheet == null ? Stylesheet : _type.Extend(_filterSheet);
    }

    internal Control? VisibleChatContent => _editor.VisibleInTree
        ? _editor
        : _feed.VisibleInTree && _feed.ChildCount > 0 && _feed.Modulate.A > 0f ? _feed : null;

    public FormattedMessage ProjectTypography(FormattedMessage message) => ChatTypography.Project(message);

    public void Open()
    {
        if (!_editor.Visible)
            _output.ScrollToBottom();
        _feed.Visible = false;
        _editor.Visible = true;
        _elapsed = 0;
    }

    private void Close()
    {
        _chat.ChatInput.ChannelSelector.Popup.Close();
        _chat.ChatInput.FilterButton.Popup.Close();
        _editor.Visible = false;
        _elapsed = 0;
    }

    private void OnSubmit(LineEdit.LineEditEventArgs args) => Close();

    private void OnKeyDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.TextReleaseFocus)
            Close();
    }

    public void OnLine(FormattedMessage message)
    {
        if (_rebuilding)
            return;
        _feed.Append(message);
        _elapsed = 0;
    }

    public IDisposable RebuildHistory()
    {
        _rebuilding = true;
        return new RebuildScope(this);
    }

    private sealed class RebuildScope(ModernChatHost host) : IDisposable
    {
        public void Dispose()
        {
            host._rebuilding = false;
            host.SyncHistory();
        }
    }

    private void SyncHistory()
    {
        _feed.ClearFeed();
        for (var i = Math.Max(0, _output.EntryCount - FeedHistory); i < _output.EntryCount; i++)
            _feed.Append(_output.GetMessage(i));
    }

    public void Update(float dt)
    {
        if (!ReferenceEquals(_baseSheet, UserInterfaceManager.Stylesheet))
            ApplyStyles();
        _placement.Update();
        if (!ReferenceEquals(_editor.PanelOverride, _backdrop))
        {
            _oldPanel = _editor.PanelOverride;
            _editor.PanelOverride = _backdrop;
        }
        var opacity = Math.Clamp(_config.GetCVar(ChatCVars.Opacity), 0f, 1f);
        _backdrop.BackgroundColor = Color.FromHex("#15191F").WithAlpha(opacity);

        if (_editor.Visible)
        {
            if (_chat.ChatInput.Input.HasKeyboardFocus() || _chat.ChatInput.FilterButton.Popup.Visible ||
                _chat.ChatInput.ChannelSelector.Popup.Visible || IsInside(UserInterfaceManager.CurrentlyHovered))
            {
                _elapsed = 0;
                return;
            }
            Close();
        }

        _elapsed += dt;
        var delay = Math.Clamp(_config.GetCVar(ChatCVars.Delay), 3, 30);
        var alpha = Math.Clamp(1f - (_elapsed - delay) / FadeSeconds, 0f, 1f);
        _feed.Visible = alpha > 0f;
        _feed.SetOpacity(alpha);
    }

    private bool IsInside(Control? control)
    {
        for (; control != null; control = control.Parent)
        {
            if (control == _editor || control == this)
                return true;
        }
        return false;
    }

    public void HandleClick(NetEntity netEntity) => _chat.HandleClick(netEntity);

    protected override void Dispose(bool disposing)
    {
        if (disposing && _chat.ModernPresentation == this)
        {
            var hadFocus = _chat.ChatInput.Input.HasKeyboardFocus();
            _chat.ModernPresentation = null;
            _output.OnChildAdded -= _type.ApplyLink;
            _chat.ChatInput.ChannelSelector.Label.StyleClasses.Remove("ChatChannelCaption");
            _chat.ChatInput.ChannelSelector.Popup.Stylesheet = _channelSheet;
            _chat.ChatInput.FilterButton.Popup.Stylesheet = _filterSheet;
            _chat.ChatInput.Input.OnTextEntered -= OnSubmit;
            _chat.ChatInput.Input.OnKeyBindDown -= OnKeyDown;
            _chat.ChatInput.ChannelSelector.Popup.Close();
            _chat.ChatInput.FilterButton.Popup.Close();
            _editor.Orphan();
            _placement.Dispose();
            _editor.PanelOverride = _oldPanel;
            _editor.MouseFilter = _oldMouse;
            _editor.Visible = _oldVisibility;
            _historyGlow.Unwrap();
            _output.StyleBoxOverride = _oldOutputStyle;
            _output.Modulate = _oldOutputModulate;
            _chat.AddChild(_editor);
            _chat.Repopulate();
            if (hadFocus && _chat.Main)
                _chat.ChatInput.Input.GrabKeyboardFocus();
        }
        base.Dispose(disposing);
    }
}
