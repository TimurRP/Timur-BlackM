using System.Linq;
using System.Numerics;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Shared._BlackM.Radio;
using Content.Shared.Radio;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioWindow : BaseWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;

    public event Action<string, string>? Transmit;
    public event Action<string>? SetCallsign;
    public event Action<bool>? SetPinned;
    internal event Action<float>? InitialStateWait;

    private const float CallsignReplyTimeout = 5f;
    private const string ScreenFace = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";
    private const string FrontPath = "/Textures/_BlackM/Interface/DepartmentRadio/radio_front.png";
    private static readonly Vector2 ArtSize = new(480, 960);
    private static readonly UIBox2 LcdHole = new(72, 417, 444, 753);
    private static readonly UIBox2 LcdContents = new(80, 425, 436, 745);
    private static readonly UIBox2 PinBounds = new(120, 780, 180, 810);
    private static readonly UIBox2 SettingsBounds = new(210, 780, 270, 810);
    private static readonly UIBox2 CloseBounds = new(300, 780, 360, 810);
    private static readonly UIBox2 TransmitBounds = new(120, 840, 390, 900);
    private static readonly Color LcdBackground = Color.FromHex("#101C15");
    private static readonly Color LcdInk = Color.FromHex("#E0ECD9");
    private static readonly Color LcdMuted = Color.FromHex("#A3B8AA");

    private readonly List<string> _channels = new();
    private readonly Dictionary<string, string> _channelKeys = new(StringComparer.Ordinal);
    private readonly List<DepartmentRadioLine> _visibleHistory = new();
    private RichTextLabel? _emptyHistory;
    private readonly ChannelSelector _channel = new() { Name = "RadioChannel", HorizontalExpand = true, Disabled = true };
    private readonly Button _pin = new() { Name = "RadioPin", Disabled = true, Text = "P" };
    private readonly Button _settingsButton = new() { Name = "RadioSettings", Text = "…" };
    private readonly Button _close = new() { Name = "RadioClose", Text = "×" };
    private readonly Button _hardwareSend = new() { Name = "RadioHardwareSend", Disabled = true };
    private readonly BoxContainer _lcd = new() { Name = "RadioLcd", Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, RectClipContent = true };
    private readonly BoxContainer _composer = new() { SeparationOverride = 4 };
    private readonly BoxContainer _settings = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 5 };
    private readonly ScrollContainer _channelMenu = new() { Name = "RadioChannelMenu", HScrollEnabled = false };
    private readonly BoxContainer _history = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly FeedScroll _feed = new() { Name = "RadioHistory", HorizontalExpand = true, VerticalExpand = true, HScrollEnabled = false };
    private readonly LineEdit _input = new() { Name = "RadioInput", HorizontalExpand = true, Editable = false };
    private readonly Button _send = new() { Name = "RadioSend", Disabled = true };

    private readonly LineEdit _aliasInput = new() { Name = "RadioAliasInput", HorizontalExpand = true, Editable = false };
    private readonly Button _aliasApply = new() { Name = "RadioAliasApply", Disabled = true };
    private readonly Button _aliasClear = new() { Name = "RadioAliasClear", Disabled = true };
    private readonly Label _aliasCurrent = new() { Name = "RadioAliasCurrent" };
    private readonly RichTextLabel _aliasStatus = new() { Name = "RadioAliasStatus", HorizontalExpand = true };
    private readonly Texture _front;
    private readonly Font _lcdFont;
    private readonly Stylesheet _richStyle;
    private Vector2 _measuredViewport;
    private RadioPage _page;

    public string? Title
    {
        get => _lcd.ToolTip;
        set => _lcd.ToolTip = value;
    }

    private enum RadioPage : byte
    {
        Chat,
        Channels,
        Settings
    }
    private bool _hasRadioState;
    private bool _isPinned;
    private string _callsign = string.Empty;
    private string? _pendingCallsign;
    private float _callsignWait;

    public DepartmentRadioWindow()
    {
        IoCManager.InjectDependencies(this);
        _front = _resources.GetResource<TextureResource>(FrontPath).Texture;
        _lcdFont = _resources.GetFont(ScreenFace, 11);
        _richStyle = new Stylesheet([Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, _lcdFont)]);
        MouseFilter = MouseFilterMode.Stop;
        Resizable = false;

        AddChild(_lcd);
        AddChild(_pin);
        AddChild(_settingsButton);
        AddChild(_close);
        AddChild(_hardwareSend);

        PrepareHardware(_pin);
        PrepareHardware(_settingsButton);
        PrepareHardware(_close);
        PrepareHardware(_hardwareSend);
        _pin.OnPressed += _ =>
        {
            if (_hasRadioState)
                SetPinned?.Invoke(!_isPinned);
        };
        _settingsButton.ToolTip = Loc.GetString("blackm-dept-radio-ui-settings");
        _settingsButton.OnPressed += _ => ShowPage(_page == RadioPage.Settings ? RadioPage.Chat : RadioPage.Settings);
        _close.ToolTip = Loc.GetString("blackm-dept-radio-ui-close");
        _close.OnPressed += _ => Close();
        _hardwareSend.ToolTip = Loc.GetString("blackm-dept-radio-ui-send");
        _hardwareSend.OnPressed += _ => Send();
        RefreshPinControl();

        _channel.Label.FontOverride = _lcdFont;
        _channel.Label.ClipText = true;
        _channel.Text = Loc.GetString("blackm-dept-radio-ui-no-channel");
        _channel.OnPressed += _ => ShowPage(_page == RadioPage.Channels ? RadioPage.Chat : RadioPage.Channels);
        _channel.ItemSelected += id =>
        {
            _channel.Select(id);
            RefreshKeyIcon();
            RefreshComposer();
            ShowPage(RadioPage.Chat);
        };
        _channelMenu.AddChild(_channel.Options);
        _lcd.AddChild(_channel);

        ConfigureComposer();
        ConfigureSettings();

        var body = new Control { VerticalExpand = true, RectClipContent = true };
        _feed.AddChild(_history);
        body.AddChild(_feed);
        body.AddChild(_channelMenu);
        body.AddChild(_settings);
        _lcd.AddChild(body);
        _lcd.AddChild(_composer);
        ShowPage(RadioPage.Chat);
    }

    private void ConfigureComposer()
    {
        StyleInput(_input);
        _input.PlaceHolder = Loc.GetString("blackm-dept-radio-ui-input");
        _input.IsValid = value => value.Length <= DepartmentRadioComponent.MaxMessageLength;
        ApplyRoundedButton(_send);
        _send.Label.FontOverride = _lcdFont;
        _send.Text = "›";
        _send.ToolTip = Loc.GetString("blackm-dept-radio-ui-send");
        _send.MinWidth = 23;
        _input.OnTextChanged += _ => RefreshComposer();
        _input.OnTextEntered += _ => Send();
        _send.OnPressed += _ => Send();
        _composer.AddChild(_input);
        _composer.AddChild(_send);
    }

    private void ConfigureSettings()
    {
        StyleInput(_aliasInput);
        _aliasInput.PlaceHolder = Loc.GetString("blackm-dept-radio-ui-callsign-placeholder");
        _aliasInput.ToolTip = Loc.GetString("blackm-dept-radio-ui-callsign-rules");
        _aliasInput.IsValid = value => value.Length <= DepartmentRadioComponent.MaxCallsignLength;

        ApplyRoundedButton(_aliasApply);
        ApplyRoundedButton(_aliasClear);
        _aliasApply.Label.FontOverride = _lcdFont;
        _aliasClear.Label.FontOverride = _lcdFont;
        _aliasApply.Text = Loc.GetString("blackm-dept-radio-ui-callsign-apply");
        _aliasClear.Text = Loc.GetString("blackm-dept-radio-ui-callsign-clear");
        _aliasInput.OnTextChanged += _ =>
        {
            if (_pendingCallsign == null)
                ShowCallsignStatus(null);
            RefreshCallsignControls();
        };
        _aliasInput.OnTextEntered += _ => ApplyCallsign(_aliasInput.Text);
        _aliasApply.OnPressed += _ => ApplyCallsign(_aliasInput.Text);
        _aliasClear.OnPressed += _ =>
        {
            _aliasInput.Text = string.Empty;
            ShowCallsignStatus(null);
            ApplyCallsign(string.Empty);
            RefreshCallsignControls();
        };

        var field = new BoxContainer { SeparationOverride = 4 };
        field.AddChild(_aliasInput);
        _settings.AddChild(new Label
        {
            Text = Loc.GetString("blackm-dept-radio-ui-callsign"),
            FontOverride = _lcdFont,
            FontColorOverride = LcdInk,
        });
        _settings.AddChild(field);

        var actions = new BoxContainer { SeparationOverride = 4 };
        actions.AddChild(_aliasApply);
        actions.AddChild(_aliasClear);
        _settings.AddChild(actions);

        _aliasCurrent.FontOverride = _lcdFont;
        _aliasCurrent.FontColorOverride = LcdMuted;
        _aliasCurrent.Text = Loc.GetString("blackm-dept-radio-ui-callsign-current-none");
        _aliasStatus.Stylesheet = _richStyle;
        _settings.AddChild(_aliasCurrent);
        _settings.AddChild(_aliasStatus);
    }

    private void StyleInput(LineEdit edit)
    {
        edit.MinHeight = 22;
        edit.Stylesheet = new Stylesheet([Robust.Client.UserInterface.StylesheetHelpers.Element<LineEdit>()
            .Prop(Label.StylePropertyFont, _lcdFont)
            .Prop(Label.StylePropertyFontColor, LcdInk)]);
        edit.StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#253B2D"),
            BorderColor = Color.FromHex("#4D6956"),
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 5,
            ContentMarginRightOverride = 5,
        };
    }

    private void ShowPage(RadioPage page)
    {
        _page = page;
        _feed.Visible = page == RadioPage.Chat;
        _composer.Visible = page == RadioPage.Chat;
        _channelMenu.Visible = page == RadioPage.Channels;
        _settings.Visible = page == RadioPage.Settings;
        _settingsButton.Pressed = page == RadioPage.Settings;
    }

    private static UIBox2 ArtRect(UIBox2 rect, Vector2 view)
    {
        var scale = view / ArtSize;
        return new UIBox2(rect.Left * scale.X, rect.Top * scale.Y, rect.Right * scale.X, rect.Bottom * scale.Y);
    }

    private Vector2 CurrentViewport()
    {
        var size = (Parent ?? UserInterfaceManager.WindowRoot).Size;
        return size.X > 0 && size.Y > 0 ? size : new Vector2(1280, 720);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _measuredViewport = CurrentViewport();
        var viewport = Vector2.Min(_measuredViewport, availableSize);
        var room = Vector2.Max(new Vector2(1), viewport - new Vector2(20));
        var scale = MathF.Min(.625f, MathF.Min(room.X / ArtSize.X, room.Y / ArtSize.Y));
        var size = ArtSize * scale;
        _lcd.Measure(ArtRect(LcdContents, size).Size);
        _pin.Measure(ArtRect(PinBounds, size).Size);
        _settingsButton.Measure(ArtRect(SettingsBounds, size).Size);
        _close.Measure(ArtRect(CloseBounds, size).Size);
        _hardwareSend.Measure(ArtRect(TransmitBounds, size).Size);
        return size;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _lcd.Arrange(ArtRect(LcdContents, finalSize));
        _pin.Arrange(ArtRect(PinBounds, finalSize));
        _settingsButton.Arrange(ArtRect(SettingsBounds, finalSize));
        _close.Arrange(ArtRect(CloseBounds, finalSize));
        _hardwareSend.Arrange(ArtRect(TransmitBounds, finalSize));
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawTextureRect(_front, PixelSizeBox);
        handle.DrawRect(ArtRect(LcdHole, PixelSize), LcdBackground);
    }

    protected override bool HasPoint(Vector2 point)
    {
        if (!base.HasPoint(point) || Width <= 0 || Height <= 0)
            return false;

        var art = point / Size * ArtSize;
        if (art.Y >= 630)
            return art.X >= 30 && art.X < 450;
        if (art.Y >= 420)
            return true;
        if (art.Y >= 330)
            return art.X >= 30 && art.X < 450;
        if (art.Y >= 270)
            return art.X >= 60 && art.X < 450;
        return (art.X >= 90 && art.X < 150) ||
               (art.Y >= 180 && art.X >= 210 && art.X < 300) ||
               (art.Y >= 150 && art.X >= 330 && art.X < 450) ||
               (art.Y >= 210 && art.X >= 60 && art.X < 150);
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
        => relativeMousePos.Y < ArtRect(LcdHole, Size).Top && HasPoint(relativeMousePos) ? DragMode.Move : DragMode.None;

    public void UpdateRadio(DepartmentRadioState state)
    {
        var previousCallsign = _callsign;
        _callsign = state.Callsign;
        if (!_hasRadioState || (_pendingCallsign == null && _aliasInput.Text == previousCallsign))
            _aliasInput.Text = _callsign;
        _hasRadioState = true;
        _isPinned = state.IsPinned;
        RefreshPinControl();
        _aliasCurrent.Text = _callsign.Length == 0
            ? Loc.GetString("blackm-dept-radio-ui-callsign-current-none")
            : Loc.GetString("blackm-dept-radio-ui-callsign-current", ("callsign", _callsign));
        RefreshCallsignControls();

        if (!_channels.SequenceEqual(state.Channels) || _channel.ItemCount == 0 ||
            _channelKeys.Count != state.ChannelKeyPrototypes.Count ||
            state.ChannelKeyPrototypes.Any(pair => !_channelKeys.TryGetValue(pair.Key, out var previous) || previous != pair.Value))
        {
            var old = SelectedChannel();
            _channels.Clear();
            _channels.AddRange(state.Channels);
            _channelKeys.Clear();
            foreach (var (channel, prototype) in state.ChannelKeyPrototypes)
                _channelKeys[channel] = prototype;

            _channel.Clear();
            for (var i = 0; i < _channels.Count; i++)
            {
                var channel = _channels[i];
                _channel.AddChannel(ChannelName(channel), i, KeyPrototype(channel), _lcdFont);
            }
            if (_channels.Count == 0)
                _channel.AddChannel(Loc.GetString("blackm-dept-radio-ui-no-channel"), 0, null, _lcdFont);
            _channel.Select(Math.Max(0, old == null ? 0 : _channels.IndexOf(old)));
            _channel.Disabled = _channels.Count < 2;
            if (_channel.Disabled && _page == RadioPage.Channels)
                ShowPage(RadioPage.Chat);
            RefreshKeyIcon();
        }

        UpdateHistory(state.History);
        RefreshComposer();
    }

    private void UpdateHistory(List<DepartmentRadioLine> lines)
    {
        if (lines.Count == 0)
        {
            if (_visibleHistory.Count > 0)
            {
                for (var i = _history.ChildCount - 1; i >= 0; i--)
                    _history.GetChild(i).Dispose();
                _visibleHistory.Clear();
            }

            if (_emptyHistory == null)
            {
                _emptyHistory = new RichTextLabel { HorizontalExpand = true, Stylesheet = _richStyle };
                _history.AddChild(_emptyHistory);
            }

            var emptyText = Loc.GetString(_channels.Count == 0 ? "blackm-dept-radio-ui-insert-key" : "blackm-dept-radio-ui-empty");
            if (_emptyHistory.Text != emptyText)
                _emptyHistory.SetMessage(emptyText, LcdMuted);
            return;
        }

        if (_emptyHistory != null)
        {
            _emptyHistory.Dispose();
            _emptyHistory = null;
        }

        if (_visibleHistory.Count == 0)
            _feed.ShowLatest();

        var keep = Math.Min(_visibleHistory.Count, lines.Count);
        while (keep > 0 && !SameTrailingRows(lines, keep))
            keep--;

        var removed = _visibleHistory.Count - keep;
        if (keep == 0 && removed != 0)
            _feed.ShowLatest();
        else if (removed > 0)
            _feed.ShiftPastRemoved(_history.GetChild(removed).Position.Y - _history.GetChild(0).Position.Y);

        for (var i = 0; i < removed; i++)
            _history.GetChild(0).Dispose();
        if (removed > 0)
            _visibleHistory.RemoveRange(0, removed);

        for (var i = keep; i < lines.Count; i++)
        {
            var line = lines[i];
            var row = new BoxContainer { SeparationOverride = 5, HorizontalExpand = true };
            row.AddChild(new HistoryPortraitSlot(line, _feed));
            var copy = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalExpand = true,
                SeparationOverride = 0,
            };
            var name = new RichTextLabel { HorizontalExpand = true, Stylesheet = _richStyle };
            var color = _prototypes.TryIndex<RadioChannelPrototype>(line.Channel, out var proto) ? Color.InterpolateBetween(proto.Color, LcdInk, .55f) : LcdMuted;
            name.SetMessage(Loc.GetString("blackm-dept-radio-ui-sender", ("sender", line.Sender), ("channel", ChannelName(line.Channel))), color);
            copy.AddChild(name);
            var text = new RichTextLabel { HorizontalExpand = true, Stylesheet = _richStyle };
            text.SetMessage(line.Text, LcdInk);
            copy.AddChild(text);
            row.AddChild(copy);
            _history.AddChild(row);
            _visibleHistory.Add(line);
        }
    }

    private bool SameTrailingRows(List<DepartmentRadioLine> lines, int count)
    {
        var start = _visibleHistory.Count - count;
        for (var i = 0; i < count; i++)
        {
            var old = _visibleHistory[start + i];
            var next = lines[i];
            if (old.Channel != next.Channel || old.Sender != next.Sender || old.Text != next.Text ||
                old.Source != next.Source || !SamePortrait(old.Portrait, next.Portrait))
                return false;
        }

        return true;
    }

    private static bool SamePortrait(DepartmentRadioPortrait? a, DepartmentRadioPortrait? b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a == null || b == null || a.Species != b.Species || a.ShowFace != b.ShowFace ||
            a.Equipment.Count != b.Equipment.Count || !a.Body.SequenceEqual(b.Body))
            return false;

        for (var index = 0; index < a.Equipment.Count; index++)
        {
            var left = a.Equipment[index];
            var right = b.Equipment[index];
            if (left.Order != right.Order || left.Slot != right.Slot || left.Prototype != right.Prototype ||
                left.Rsi != right.Rsi || left.Offset != right.Offset || left.Toggled != right.Toggled ||
                left.ToggleColor != right.ToggleColor || !left.Layers.SequenceEqual(right.Layers))
                return false;
        }

        return true;
    }

    public void UpdateCallsignStatus(DepartmentRadioCallsignStatus status)
    {
        if ((status is DepartmentRadioCallsignStatus.Updated or DepartmentRadioCallsignStatus.Cleared) &&
            _pendingCallsign != null && _aliasInput.Text == _pendingCallsign)
            _aliasInput.Text = _callsign;

        _pendingCallsign = null;
        var key = status switch
        {
            DepartmentRadioCallsignStatus.Updated => "blackm-dept-radio-ui-callsign-updated",
            DepartmentRadioCallsignStatus.Cleared => "blackm-dept-radio-ui-callsign-cleared",
            DepartmentRadioCallsignStatus.InUse => "blackm-dept-radio-ui-callsign-taken",
            _ => "blackm-dept-radio-ui-callsign-rules",
        };
        ShowCallsignStatus(key, status is DepartmentRadioCallsignStatus.Invalid or DepartmentRadioCallsignStatus.InUse);
        RefreshCallsignControls();
    }

    private void ShowCallsignStatus(string? key, bool warning = false)
    {
        if (key == null)
            _aliasStatus.Clear();
        else
            _aliasStatus.SetMessage(Loc.GetString(key), Color.FromHex(warning ? "#FFB2A4" : "#CCD5DF"));
    }

    private void RefreshCallsignControls()
    {
        _aliasInput.Editable = _hasRadioState;
        _aliasApply.Disabled = !_hasRadioState || _pendingCallsign != null || _aliasInput.Text == _callsign;
        _aliasClear.Disabled = !_hasRadioState || _pendingCallsign != null || (_callsign.Length == 0 && _aliasInput.Text.Length == 0);
    }

    private void ApplyCallsign(string callsign)
    {
        if (!_hasRadioState || _pendingCallsign != null || callsign == _callsign)
            return;

        if (callsign.Length > DepartmentRadioComponent.MaxCallsignLength ||
            callsign.Any(ch => ch is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= 'А' and <= 'Я' or >= 'а' and <= 'я' or 'Ё' or 'ё')))
        {
            ShowCallsignStatus("blackm-dept-radio-ui-callsign-rules", warning: true);
            return;
        }

        _pendingCallsign = callsign;
        _callsignWait = CallsignReplyTimeout;
        ShowCallsignStatus("blackm-dept-radio-ui-callsign-waiting");
        RefreshCallsignControls();
        SetCallsign?.Invoke(callsign);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        InitialStateWait?.Invoke(args.DeltaSeconds);

        if (Parent is { } parent)
        {
            var viewport = CurrentViewport();
            if (viewport != _measuredViewport)
                InvalidateMeasure();

            var position = Vector2.Clamp(Position, Vector2.Zero, Vector2.Max(Vector2.Zero, parent.Size - Size));
            if (position != Position)
                LayoutContainer.SetPosition(this, position);
        }

        if (_pendingCallsign == null || (_callsignWait -= args.DeltaSeconds) > 0)
            return;

        _pendingCallsign = null;
        ShowCallsignStatus("blackm-dept-radio-ui-callsign-timeout", warning: true);
        RefreshCallsignControls();
    }

    private string? SelectedChannel()
        => _channel.SelectedId >= 0 && _channel.SelectedId < _channels.Count ? _channels[_channel.SelectedId] : null;

    private string ChannelName(string id)
        => _prototypes.TryIndex<RadioChannelPrototype>(id, out var proto) ? proto.LocalizedName : id;

    private EntProtoId? KeyPrototype(string channel)
        => _channelKeys.TryGetValue(channel, out var id) && _prototypes.HasIndex<EntityPrototype>(id)
            ? new EntProtoId(id)
            : (EntProtoId?) null;

    private void RefreshKeyIcon()
        => _channel.SetSelectedKey(SelectedChannel() is { } channel ? KeyPrototype(channel) : null);

    private void RefreshPinControl()
    {
        _pin.Disabled = !_hasRadioState;
        _pin.Pressed = _isPinned;
        _pin.Label.FontColorOverride = _isPinned ? Color.FromHex("#254C20") : Color.FromHex("#1E2628");
        _pin.ToolTip = Loc.GetString(_isPinned ? "blackm-dept-radio-ui-pin-active-tip" : "blackm-dept-radio-ui-pin-tip");
    }

    private void RefreshComposer()
    {
        _input.Editable = SelectedChannel() != null;
        _send.Disabled = !_input.Editable || string.IsNullOrWhiteSpace(_input.Text);
        _hardwareSend.Disabled = _send.Disabled;
    }

    private void Send()
    {
        var channel = SelectedChannel();
        var text = _input.Text.Trim();
        if (channel == null || text.Length == 0 || text.Length > DepartmentRadioComponent.MaxMessageLength)
            return;
        _feed.ShowLatest();
        Transmit?.Invoke(channel, text);
        _input.Text = string.Empty;
        RefreshComposer();
        if (_page != RadioPage.Chat)
            ShowPage(RadioPage.Chat);
        _input.GrabKeyboardFocus();
    }

    private static void ApplyRoundedButton(Button button)
    {
        button.ModulateSelfOverride = Color.White;
        button.StyleBoxOverride = new RoundedRadioBox(button);
        button.Label.FontColorOverride = LcdInk;
    }

    private void PrepareHardware(Button button)
    {
        button.ModulateSelfOverride = Color.White;
        button.StyleBoxOverride = new HardwareHighlight(button);
        button.Label.FontOverride = _lcdFont;
        button.Label.FontColorOverride = Color.FromHex("#1E2628");
        button.Label.VerticalAlignment = VAlignment.Center;
    }

    private sealed class HardwareHighlight(BaseButton button) : StyleBox
    {
        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            var tint = button.DrawMode switch
            {
                BaseButton.DrawModeEnum.Pressed => Color.FromHex("#92C97099"),
                BaseButton.DrawModeEnum.Hover => Color.FromHex("#DCE8D64D"),
                _ => Color.Transparent,
            };
            if (tint.A > 0)
                handle.DrawRect(box, tint);
        }
    }

    private sealed class ChannelSelector : Button
    {
        private readonly EntityPrototypeView _selectedKey = KeyIcon("RadioSelectedKeyIcon");
        private readonly Label _arrow = new() { Text = "▾", VerticalAlignment = VAlignment.Center, FontColorOverride = LcdMuted };
        private readonly List<string> _labels = new();
        private EntProtoId? _currentKey;

        public readonly BoxContainer Options = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3 };
        public int SelectedId { get; private set; }
        public int ItemCount => _labels.Count;
        public event Action<int>? ItemSelected;

        public ChannelSelector()
        {
            ApplyRoundedButton(this);
            _selectedKey.Visible = false;
            Label.HorizontalExpand = true;
            Label.Align = Label.AlignMode.Left;
            RemoveChild(Label);
            var line = new BoxContainer { SeparationOverride = 4, MouseFilter = MouseFilterMode.Ignore };
            line.AddChild(_selectedKey);
            line.AddChild(Label);
            line.AddChild(_arrow);
            AddChild(line);
        }

        public void Clear()
        {
            _labels.Clear();
            Options.RemoveAllChildren();
            SelectedId = 0;
        }

        public void AddChannel(string name, int id, EntProtoId? key, Font font)
        {
            _labels.Add(name);
            var button = new Button { Name = "RadioChannelOption", Text = name };
            ApplyRoundedButton(button);
            button.Label.FontOverride = font;
            button.Label.Align = Label.AlignMode.Left;
            if (key is { } prototype)
            {
                var icon = KeyIcon("RadioOptionKeyIcon");
                icon.SetPrototype(prototype);
                var row = new BoxContainer { SeparationOverride = 4, MouseFilter = MouseFilterMode.Ignore };
                button.RemoveChild(button.Label);
                button.Label.HorizontalExpand = true;
                row.AddChild(icon);
                row.AddChild(button.Label);
                button.AddChild(row);
            }
            button.OnPressed += _ => ItemSelected?.Invoke(id);
            Options.AddChild(button);
        }

        public void Select(int id)
        {
            SelectedId = id;
            Text = _labels[id];
            _arrow.Visible = _labels.Count > 1;
        }

        public void SetSelectedKey(EntProtoId? key)
        {
            if (_currentKey == key)
                return;

            _currentKey = key;
            _selectedKey.SetPrototype(key);
            _selectedKey.Visible = key != null;
        }

        private static EntityPrototypeView KeyIcon(string name) => new()
        {
            Name = name,
            MinSize = new Vector2(17),
            MaxSize = new Vector2(17),
            MouseFilter = MouseFilterMode.Ignore,
            VerticalAlignment = VAlignment.Center,
            Stretch = SpriteView.StretchMode.None,
            Scale = new Vector2(.8f),
            OverrideDirection = Direction.South,
        };
    }

    private sealed class RoundedRadioBox(BaseButton button) : StyleBox
    {
        private const int PointsPerCorner = 5;
        private const int PointCount = PointsPerCorner * 4;

        private static readonly Color Idle = Color.FromHex("#263D2F");
        private static readonly Color Hover = Color.FromHex("#496251");
        private static readonly Color Pressed = Color.FromHex("#354D39");
        private static readonly Color Disabled = Color.FromHex("#203026");


        private static readonly Color Edge = Color.FromHex("#91AB93");
        private static readonly Color Focus = Color.FromHex("#B7D9AE");
        private static readonly Vector2[] Directions = ArcDirections();
        private readonly Vector2[] _outer = new Vector2[PointCount];
        private readonly Vector2[] _inner = new Vector2[PointCount];
        private readonly Vector2[] _ring = new Vector2[(PointCount + 1) * 2];

        protected override float GetDefaultContentMargin(Margin margin)
            => margin is Margin.Left or Margin.Right ? 5 : 2;

        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            var radius = Math.Min(4f * uiScale, Math.Min(box.Width, box.Height) / 2);
            if (radius <= 0)
                return;

            var mode = button.DrawMode;
            var focused = !button.Disabled && (button.HasKeyboardFocus() || button.UserInterfaceManager.ControlFocused == button);
            var fill = mode switch
            {
                BaseButton.DrawModeEnum.Hover => Hover.WithAlpha(.93f),
                BaseButton.DrawModeEnum.Pressed => Pressed.WithAlpha(.95f),
                BaseButton.DrawModeEnum.Disabled => Disabled.WithAlpha(.62f),
                _ => Idle.WithAlpha(.9f),
            };
            var stroke = focused ? Focus : Edge.WithAlpha(mode switch
            {
                BaseButton.DrawModeEnum.Hover => .75f,
                BaseButton.DrawModeEnum.Disabled => .28f,
                _ => .44f,
            });
            var thickness = Math.Min(radius * .5f, Math.Max(1f, uiScale * (focused ? 1.4f : 1f)));
            var inset = new UIBox2(box.Left + thickness, box.Top + thickness, box.Right - thickness, box.Bottom - thickness);

            Outline(_outer, box, radius);
            Outline(_inner, inset, radius - thickness);
            for (var i = 0; i <= PointCount; i++)
            {
                _ring[i * 2] = _outer[i % PointCount];
                _ring[i * 2 + 1] = _inner[i % PointCount];
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _ring, stroke);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _inner, fill);
        }

        private static Vector2[] ArcDirections()
        {
            var directions = new Vector2[PointCount];
            for (var corner = 0; corner < 4; corner++)
            for (var i = 0; i < PointsPerCorner; i++)
            {
                var angle = (corner - 1 + i / (float) (PointsPerCorner - 1)) * MathF.PI / 2;
                var (sin, cos) = MathF.SinCos(angle);
                directions[corner * PointsPerCorner + i] = new Vector2(cos, sin);
            }

            return directions;
        }

        private static void Outline(Vector2[] vertices, UIBox2 box, float radius)
        {
            for (var corner = 0; corner < 4; corner++)
            {
                var center = corner switch
                {
                    0 => new Vector2(box.Right - radius, box.Top + radius),
                    1 => new Vector2(box.Right - radius, box.Bottom - radius),
                    2 => new Vector2(box.Left + radius, box.Bottom - radius),
                    _ => new Vector2(box.Left + radius, box.Top + radius),
                };

                var offset = corner * PointsPerCorner;
                for (var i = offset; i < offset + PointsPerCorner; i++)
                    vertices[i] = center + Directions[i] * radius;
            }
        }
    }

    private sealed class HistoryPortraitSlot : Control
    {
        private static readonly Vector2 SizeHint = new(30, 20);
        private readonly Control _viewport;
        private DepartmentRadioLine? _line;

        public HistoryPortraitSlot(DepartmentRadioLine line, Control viewport)
        {
            _line = line;
            _viewport = viewport;
            Name = "RadioPortraitSlot";
            MinSize = SizeHint;
            MaxSize = SizeHint;
            VerticalAlignment = VAlignment.Top;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);
            if (_line is not { } line || !IsArrangeValid || !_viewport.IsArrangeValid ||
                PixelHeight <= 0 || _viewport.PixelHeight <= 0)
                return;

            var top = GlobalPixelPosition.Y;
            var viewportTop = _viewport.GlobalPixelPosition.Y;
            var margin = PixelHeight;
            if (top + PixelHeight <= viewportTop - margin ||
                top >= viewportTop + _viewport.PixelHeight + margin)
                return;

            _line = null;
            var portrait = new DepartmentRadioPortraitControl(line)
            {
                SetSize = SizeHint,
                MinSize = SizeHint,
                MaxSize = SizeHint,
            };
            AddChild(portrait);
        }
    }

    private sealed class FeedScroll : ScrollContainer
    {
        private const float TailTolerance = 2f;
        private readonly VScrollBar _vertical;
        private bool _showLatest;
        private float? _lastFollowedOffset;

        public FeedScroll()
        {
            _vertical = Children.OfType<VScrollBar>().First();
        }

        private float End => _vertical.Visible ? MathF.Max(0, _vertical.MaxValue - _vertical.Page) : 0;
        private bool AtTail => !_vertical.Visible || End - VScrollTarget <= TailTolerance;

        public void ShowLatest()
        {
            _showLatest = true;
            InvalidateArrange();
        }

        public void ShiftPastRemoved(float removedHeight)
        {
            if (removedHeight <= 0f || AtTail || _showLatest)
                return;

            var target = MathF.Max(0, VScrollTarget - removedHeight);
            SetScrollValue(new Vector2(0, MathF.Max(0, VScroll - removedHeight)));
            VScrollTarget = target;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var follow = _showLatest || AtTail ||
                         _lastFollowedOffset is { } followed && MathF.Abs(VScrollTarget - followed) <= TailTolerance;
            _showLatest = false;
            var size = base.ArrangeOverride(finalSize);
            if (!follow)
            {
                _lastFollowedOffset = null;
                return size;
            }

            for (var pass = 0; pass < 3; pass++)
            {
                var end = End;
                if (MathF.Abs(VScroll - end) <= .01f && MathF.Abs(VScrollTarget - end) <= .01f)
                    break;

                SetScrollValue(new Vector2(0, end));
                size = base.ArrangeOverride(finalSize);
            }

            _lastFollowedOffset = VScrollTarget;
            return size;
        }
    }
}
