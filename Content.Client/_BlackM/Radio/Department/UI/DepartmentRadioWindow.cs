using System.Linq;
using System.Numerics;
using Content.Shared._BlackM.Radio;
using Content.Shared.Radio;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public event Action<string, string>? Transmit;
    public event Action<string>? SetCallsign;
    public event Action<bool>? SetPinned;
    internal event Action<float>? InitialStateWait;

    private const float BackgroundOpacity = 0.78f;
    private const float OverlayOpacity = 0.17f;
    private const float CallsignReplyTimeout = 5f;

    private readonly List<string> _channels = new();
    private readonly Dictionary<string, string> _channelKeys = new(StringComparer.Ordinal);
    private readonly List<DepartmentRadioLine> _visibleHistory = new();
    private RichTextLabel? _emptyHistory;
    private readonly RoundedChannelButton _channel = new() { Name = "RadioChannel", HorizontalExpand = true, Disabled = true };
    private readonly Button _pin = new() { Name = "RadioPin", Disabled = true };
    private readonly BoxContainer _history = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
    private readonly FeedScroll _feed = new() { Name = "RadioHistory", HorizontalExpand = true, VerticalExpand = true, HScrollEnabled = false };
    private readonly LineEdit _input = new() { Name = "RadioInput", HorizontalExpand = true, Editable = false };
    private readonly Button _send = new() { Name = "RadioSend", Disabled = true };

    private readonly LineEdit _aliasInput = new() { Name = "RadioAliasInput", HorizontalExpand = true, Editable = false };
    private readonly Button _aliasApply = new() { Name = "RadioAliasApply", Disabled = true };
    private readonly Button _aliasClear = new() { Name = "RadioAliasClear", Disabled = true };
    private readonly Label _aliasCurrent = new() { Name = "RadioAliasCurrent" };
    private readonly RichTextLabel _aliasStatus = new() { Name = "RadioAliasStatus", HorizontalExpand = true };
    private readonly Dictionary<Control, StyleBox> _themeSources = new();
    private readonly PanelContainer? _frame;
    private readonly PanelContainer? _header;
    private bool _hasRadioState;
    private bool _isPinned;
    private string _callsign = string.Empty;
    private string? _pendingCallsign;
    private float _callsignWait;

    public DepartmentRadioWindow()
    {
        IoCManager.InjectDependencies(this);
        _frame = Children.OfType<PanelContainer>().FirstOrDefault(panel => panel.HasStyleClass(StyleClassWindowPanel));
        _header = Contents.Parent?.Children.OfType<PanelContainer>().FirstOrDefault(panel => panel.HasStyleClass(StyleClassWindowHeader));
        MinSize = new Vector2(365, 266);
        SetSize = new Vector2(436, 370);
        ApplyRoundedButton(_send);
        ApplyRoundedButton(_aliasApply);
        ApplyRoundedButton(_aliasClear);
        ApplyRoundedButton(_pin);
        RoundCloseButton();
        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        Contents.AddChild(root);

        var heading = new BoxContainer { SeparationOverride = 8 };
        heading.AddChild(new Label { Text = Loc.GetString("blackm-dept-radio-ui-channel") });
        heading.AddChild(_channel);
        _pin.OnPressed += _ =>
        {
            if (_hasRadioState)
                SetPinned?.Invoke(!_isPinned);
        };
        RefreshPinControl();
        heading.AddChild(_pin);
        root.AddChild(heading);

        var alias = new BoxContainer { SeparationOverride = 5 };
        alias.AddChild(new Label { Text = Loc.GetString("blackm-dept-radio-ui-callsign") });
        _aliasInput.PlaceHolder = Loc.GetString("blackm-dept-radio-ui-callsign-placeholder");
        _aliasInput.ToolTip = Loc.GetString("blackm-dept-radio-ui-callsign-rules");
        _aliasInput.IsValid = value => value.Length <= DepartmentRadioComponent.MaxCallsignLength;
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
        alias.AddChild(_aliasInput);
        alias.AddChild(_aliasApply);
        alias.AddChild(_aliasClear);
        root.AddChild(alias);
        var aliasDetails = new BoxContainer { SeparationOverride = 8, MinHeight = 17 };
        _aliasCurrent.Text = Loc.GetString("blackm-dept-radio-ui-callsign-current-none");
        aliasDetails.AddChild(_aliasCurrent);
        aliasDetails.AddChild(_aliasStatus);
        root.AddChild(aliasDetails);

        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#171B20").WithAlpha(OverlayOpacity),
                ContentMarginLeftOverride = 6,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 5,
                ContentMarginBottomOverride = 5,
            },
        };
        _feed.AddChild(_history);
        panel.AddChild(_feed);
        root.AddChild(panel);

        var composer = new BoxContainer { SeparationOverride = 5 };
        _input.PlaceHolder = Loc.GetString("blackm-dept-radio-ui-input");
        _input.IsValid = value => value.Length <= DepartmentRadioComponent.MaxMessageLength;
        _send.Text = Loc.GetString("blackm-dept-radio-ui-send");
        _channel.OnItemSelected += args =>
        {
            _channel.SelectId(args.Id);
            RefreshKeyIcon();
            RefreshComposer();
        };
        _input.OnTextChanged += _ => RefreshComposer();
        _input.OnTextEntered += _ => Send();
        _send.OnPressed += _ => Send();
        composer.AddChild(_input);
        composer.AddChild(_send);
        root.AddChild(composer);
    }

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
                _channel.AddChannel(ChannelName(channel), i, KeyPrototype(channel));
            }
            if (_channels.Count == 0)
                _channel.AddItem(Loc.GetString("blackm-dept-radio-ui-no-channel"));
            _channel.Select(Math.Max(0, old == null ? 0 : _channels.IndexOf(old)));
            _channel.Disabled = _channels.Count < 2;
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
                _emptyHistory = new RichTextLabel { HorizontalExpand = true };
                _history.AddChild(_emptyHistory);
            }

            var emptyText = Loc.GetString(_channels.Count == 0 ? "blackm-dept-radio-ui-insert-key" : "blackm-dept-radio-ui-empty");
            if (_emptyHistory.Text != emptyText)
                _emptyHistory.SetMessage(emptyText, Color.LightGray);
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
            var row = new BoxContainer { SeparationOverride = 8, HorizontalExpand = true };
            row.AddChild(new HistoryPortraitSlot(line, _feed));
            var copy = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalExpand = true,
                SeparationOverride = 0,
            };
            var name = new RichTextLabel { HorizontalExpand = true };
            var color = _prototypes.TryIndex<RadioChannelPrototype>(line.Channel, out var proto) ? proto.Color : Color.LightGray;
            name.SetMessage(Loc.GetString("blackm-dept-radio-ui-sender", ("sender", line.Sender), ("channel", ChannelName(line.Channel))), color);
            copy.AddChild(name);
            var text = new RichTextLabel { HorizontalExpand = true };
            text.SetMessage(line.Text);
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
        => ReferenceEquals(a, b) ||
           (a != null && b != null && a.Sex == b.Sex && a.Skin == b.Skin && a.Eyes == b.Eyes &&
            a.Hair == b.Hair && a.HairColor == b.HairColor && a.FacialHair == b.FacialHair &&
            a.FacialHairColor == b.FacialHairColor);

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

        if (_frame != null && CloneThemeStyle(_frame, PanelContainer.StylePropertyPanel, BackgroundOpacity) is { } frame)
            _frame.PanelOverride = frame;
        if (_header != null && CloneThemeStyle(_header, PanelContainer.StylePropertyPanel, OverlayOpacity) is { } header)
            _header.PanelOverride = header;
        if (CloneThemeStyle(_input, LineEdit.StylePropertyStyleBox, OverlayOpacity) is { } input)
            _input.StyleBoxOverride = input;
        if (CloneThemeStyle(_aliasInput, LineEdit.StylePropertyStyleBox, OverlayOpacity) is { } aliasInput)
            _aliasInput.StyleBoxOverride = aliasInput;

        if (_pendingCallsign == null || (_callsignWait -= args.DeltaSeconds) > 0)
            return;

        _pendingCallsign = null;
        ShowCallsignStatus("blackm-dept-radio-ui-callsign-timeout", warning: true);
        RefreshCallsignControls();
    }

    private StyleBox? CloneThemeStyle(Control control, string property, float opacity)
    {
        if (!control.TryGetStyleProperty<StyleBox>(property, out var source) ||
            (_themeSources.TryGetValue(control, out var cached) && ReferenceEquals(source, cached)))
            return null;

        _themeSources[control] = source;
        return source switch
        {
            StyleBoxTexture patch => new StyleBoxTexture(patch) { Modulate = patch.Modulate.WithAlpha(patch.Modulate.A * opacity) },
            StyleBoxFlat fill => new StyleBoxFlat(fill)
            {
                BackgroundColor = fill.BackgroundColor.WithAlpha(fill.BackgroundColor.A * opacity),
                BorderColor = fill.BorderColor.WithAlpha(fill.BorderColor.A * opacity),
            },
            _ => null,
        };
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
        _pin.Text = Loc.GetString(_isPinned ? "blackm-dept-radio-ui-unpin" : "blackm-dept-radio-ui-pin");
        _pin.ToolTip = Loc.GetString(_isPinned ? "blackm-dept-radio-ui-pin-active-tip" : "blackm-dept-radio-ui-pin-tip");
    }

    private void RefreshComposer()
    {
        _input.Editable = SelectedChannel() != null;
        _send.Disabled = !_input.Editable || string.IsNullOrWhiteSpace(_input.Text);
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
        _input.GrabKeyboardFocus();
    }

    private static void ApplyRoundedButton(ContainerButton button)
    {
        button.ModulateSelfOverride = Color.White;
        button.StyleBoxOverride = new RoundedRadioBox(button);
        if (button is Button textButton)
            textButton.Label.FontColorOverride = Color.FromHex("#E2E8EE");
        else if (button.Children.OfType<BoxContainer>().FirstOrDefault()?.Children.OfType<Label>().FirstOrDefault() is { } label)
            label.FontColorOverride = Color.FromHex("#E2E8EE");
    }

    private void RoundCloseButton()
    {
        if (_header?.Children.OfType<BoxContainer>().FirstOrDefault() is not { } caption ||
            caption.Children.OfType<TextureButton>().FirstOrDefault(button => button.HasStyleClass(StyleClassWindowCloseButton)) is not { } close)
            return;

        var surround = new PanelContainer
        {
            MinSize = new Vector2(23, 20),
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
            PanelOverride = new RoundedRadioBox(close, compact: true),
        };

        caption.RemoveChild(close);
        surround.AddChild(close);
        caption.AddChild(surround);
    }

    private sealed class RoundedChannelButton : OptionButton
    {
        private readonly EntityPrototypeView _selectedKey = KeyIcon("RadioSelectedKeyIcon");
        private EntProtoId? _nextOptionKey;
        private EntProtoId? _currentKey;

        public RoundedChannelButton()
        {
            ApplyRoundedButton(this);
            if (OptionsScroll.Parent?.Children.OfType<PanelContainer>().FirstOrDefault() is { } backdrop)
                backdrop.PanelOverride = new RoundedRadioBox();
            if (Children.OfType<BoxContainer>().FirstOrDefault() is { } selected)
            {
                _selectedKey.Visible = false;
                selected.AddChild(_selectedKey);
                _selectedKey.SetPositionInParent(0);
            }
        }

        public void AddChannel(string name, int id, EntProtoId? key)
        {
            _nextOptionKey = key;
            try
            {
                AddItem(name, id);
            }
            finally
            {
                _nextOptionKey = null;
            }
        }

        public void SetSelectedKey(EntProtoId? key)
        {
            if (_currentKey == key)
                return;

            _currentKey = key;
            _selectedKey.SetPrototype(key);
            _selectedKey.Visible = key != null;
        }

        public override void ButtonOverride(Button button)
        {
            ApplyRoundedButton(button);
            if (_nextOptionKey is not { } key)
                return;

            var row = new BoxContainer { SeparationOverride = 4 };
            var icon = KeyIcon("RadioOptionKeyIcon");
            icon.SetPrototype(key);
            button.RemoveChild(button.Label);
            button.Label.HorizontalExpand = true;
            button.Label.Align = Label.AlignMode.Left;
            row.AddChild(icon);
            row.AddChild(button.Label);
            button.AddChild(row);
        }

        private static EntityPrototypeView KeyIcon(string name) => new()
        {
            Name = name,
            MinSize = new Vector2(20),
            MaxSize = new Vector2(20),
            Margin = new Thickness(0, 0, 4, 0),
            MouseFilter = MouseFilterMode.Ignore,
            VerticalAlignment = VAlignment.Center,
            Stretch = SpriteView.StretchMode.None,
            Scale = new Vector2(.96f),
            OverrideDirection = Direction.South,
        };
    }

    private sealed class RoundedRadioBox(BaseButton? button = null, bool compact = false) : StyleBox
    {
        private const int PointsPerCorner = 5;
        private const int PointCount = PointsPerCorner * 4;

        private static readonly Color Idle = Color.FromHex("#364957");
        private static readonly Color Hover = Color.FromHex("#4F6474");
        private static readonly Color Pressed = Color.FromHex("#223646");
        private static readonly Color Disabled = Color.FromHex("#2B353D");
        private static readonly Color Menu = Color.FromHex("#232B32");
        private static readonly Color CloseHover = Color.FromHex("#713A37");
        private static readonly Color Edge = Color.FromHex("#90A2AF");
        private static readonly Color Focus = Color.FromHex("#B2D0E6");
        private static readonly Vector2[] Directions = ArcDirections();
        private readonly Vector2[] _outer = new Vector2[PointCount];
        private readonly Vector2[] _inner = new Vector2[PointCount];
        private readonly Vector2[] _ring = new Vector2[(PointCount + 1) * 2];

        protected override float GetDefaultContentMargin(Margin margin)
            => button == null || compact ? 0 : margin is Margin.Left or Margin.Right ? 7 : 3;

        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            var radius = Math.Min((compact ? 5f : 6f) * uiScale, Math.Min(box.Width, box.Height) / 2);
            if (radius <= 0)
                return;

            var mode = button?.DrawMode ?? BaseButton.DrawModeEnum.Normal;
            var focused = button is { Disabled: false } &&
                          (button.HasKeyboardFocus() || button.UserInterfaceManager.ControlFocused == button);
            var fill = button == null ? Menu.WithAlpha(.94f) : mode switch
            {
                BaseButton.DrawModeEnum.Hover => (compact ? CloseHover : Hover).WithAlpha(.84f),
                BaseButton.DrawModeEnum.Pressed => Pressed.WithAlpha(.95f),
                BaseButton.DrawModeEnum.Disabled => Disabled.WithAlpha(.62f),
                _ => Idle.WithAlpha(compact ? .38f : .7f),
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
        private static readonly Vector2 SizeHint = new(36, 24);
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
            AddChild(new DepartmentRadioPortraitControl(line));
        }
    }

    private sealed class FeedScroll : ScrollContainer
    {
        private const float TailTolerance = 2f;
        private readonly VScrollBar _vertical;
        private bool _showLatest;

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
            var follow = _showLatest || AtTail;
            _showLatest = false;
            var size = base.ArrangeOverride(finalSize);
            if (!follow)
                return size;

            var end = End;
            if (MathF.Abs(VScroll - end) <= .01f && MathF.Abs(VScrollTarget - end) <= .01f)
                return size;

            SetScrollValue(new Vector2(0, end));
            return base.ArrangeOverride(finalSize);
        }
    }
}
