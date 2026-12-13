using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.HireTerminal;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.HireTerminal.UI;

public sealed class HireTerminalWindow : FancyWindow
{
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IEntityManager _entMan = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private const int CommentLimit = 120;
    private static readonly Color Warning = Color.FromHex("#F19389");

    public event Action<string, string>? OnSubmit;
    public event Action? OnClaim;
    public event Action? OnEject;
    public event Action<int>? OnApprove;
    public event Action<int>? OnReject;

    private readonly RichTextLabel _holder = new() { HorizontalExpand = true };
    private readonly Button _ejectButton = new() { Disabled = true, VerticalAlignment = VAlignment.Center };
    private readonly TabContainer _pages = new() { TabsVisible = false, VerticalExpand = true };
    private readonly Button _applicationTab = new();
    private readonly Button _queueTab = new() { Visible = false };

    private readonly BoxContainer _positionsBox = Column(5);
    private readonly TextureRect _keyIcon = Icon(64);
    private readonly Label _positionTitle = new() { ClipText = true, StyleClasses = { StyleClass.LabelHeading } };
    private readonly RichTextLabel _department = new();
    private readonly BoxContainer _positionDetails = Column(10);
    private readonly RichTextLabel _description = new();
    private readonly Label _keyName = new() { ClipText = true, StyleClasses = { StyleClass.LabelKeyText } };
    private readonly BoxContainer _formBox = Column(8);
    private readonly RichTextLabel _modeLabel = new();
    private readonly RichTextLabel _rejectedHint = new();
    private readonly LineEdit _comment = new();
    private readonly Label _counter = new() { StyleClasses = { StyleClass.LabelSubText } };
    private readonly Button _submitButton = new() { Disabled = true, MinHeight = 36 };
    private readonly BoxContainer _statusBox = Column(6);
    private readonly Label _statusTitle = new() { ClipText = true, StyleClasses = { StyleClass.LabelKeyText } };
    private readonly RichTextLabel _statusText = new();
    private readonly Button _claimButton = new() { Visible = false, MinHeight = 36 };
    private readonly RichTextLabel _queueTitle = new();
    private readonly BoxContainer _queueList = Column(4);
    private readonly BoxContainer _logList = Column(4);

    private readonly Dictionary<string, PositionButton> _positionButtons = new();
    private List<(string Id, string Name, string Department, string Description)>? _positions;
    private List<(int Id, string ApplicantName, string CurrentJob, string PositionName, string Department, string Comment, string Time)>? _queue;
    private List<(string Time, string Name, string PositionName, string Department, string ApprovedBy)>? _log;
    private bool _isReviewer;
    private string? _selectedId;
    private string? _passportNumber;

    public HireTerminalWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("hire-terminal-title");
        MinSize = new Vector2(630, 410);
        SetSize = new Vector2(740, 510);

        var root = Column(8);
        root.Margin = new Thickness(10, 8, 10, 10);
        ContentsContainer.AddChild(root);

        _ejectButton.Text = Loc.GetString("hire-ui-eject");
        _ejectButton.OnPressed += _ => OnEject?.Invoke();
        var passport = Icon(32);
        passport.Texture = _entMan.System<SpriteSystem>().GetPrototypeIcon(_prototypes.Index<EntityPrototype>("PassportBM")).Default;
        root.AddChild(Card(new BoxContainer { SeparationOverride = 10, Children = { passport, _holder, _ejectButton } }));

        var tabs = new BoxContainer { SeparationOverride = 4 };
        var group = new ButtonGroup(isNoneSetAllowed: false);
        _applicationTab.Text = Loc.GetString("hire-ui-application-tab");
        AddTab(_applicationTab, BuildApplication());
        AddTab(_queueTab, ColumnWithList(_queueTitle, _queueList));
        AddTab(new Button { Text = Loc.GetString("hire-ui-log-title") },
            ColumnWithList(TextBlock(Loc.GetString("hire-ui-log-subtitle")), _logList));
        root.AddChild(tabs);
        root.AddChild(_pages);

        void AddTab(Button button, Control page)
        {
            var index = _pages.ChildCount;
            button.Group = group;
            button.HorizontalExpand = true;
            button.MinHeight = 32;
            button.TextAlign = Label.AlignMode.Center;
            button.OnPressed += _ => _pages.CurrentTab = index;
            tabs.AddChild(button);
            _pages.AddChild(page);
        }

        OnOpen += () =>
        {
            var available = UserInterfaceManager.WindowRoot.Size - new Vector2(24);
            if (available.X <= 0 || available.Y <= 0)
                return;
            MinSize = Vector2.Min(MinSize, available);
            SetSize = Vector2.Min(SetSize, available);
        };
    }

    private Control BuildApplication()
    {
        var selector = Scroll(_positionsBox);
        selector.MinWidth = 236;
        var header = Column(3);
        header.AddChild(_positionTitle);
        header.AddChild(_department);

        var details = Column(10);
        details.Margin = new Thickness(12, 10);
        _keyIcon.Name = "HireKeyPreview";
        details.AddChild(WithIcon(_keyIcon, header));
        details.AddChild(new Separator { StyleClasses = { StyleClass.LowDivider } });
        _positionDetails.AddChild(_description);
        _positionDetails.AddChild(_keyName);
        _positionDetails.AddChild(new Separator { StyleClasses = { StyleClass.LowDivider } });
        details.AddChild(_positionDetails);

        _formBox.Visible = false;
        _formBox.AddChild(_rejectedHint);
        _formBox.AddChild(_modeLabel);
        var commentLabel = new Label
        {
            Text = Loc.GetString("hire-ui-step-comment"),
            StyleClasses = { StyleClass.LabelWeak },
            HorizontalExpand = true,
            ClipText = true,
        };
        _formBox.AddChild(new BoxContainer { SeparationOverride = 6, Children = { commentLabel, _counter } });
        _comment.PlaceHolder = Loc.GetString("hire-ui-comment-placeholder");
        _comment.IsValid = text => text.Length <= CommentLimit;
        _comment.OnTextChanged += _ => UpdateCounter();
        UpdateCounter();
        _formBox.AddChild(_comment);
        details.AddChild(_formBox);

        _statusBox.AddChild(_statusTitle);
        _statusBox.AddChild(_statusText);
        details.AddChild(_statusBox);

        _submitButton.TextAlign = Label.AlignMode.Center;
        _submitButton.OnPressed += _ =>
        {
            if (_selectedId != null && !_submitButton.Disabled)
                OnSubmit?.Invoke(_selectedId, _comment.Text);
        };
        _claimButton.TextAlign = Label.AlignMode.Center;
        _claimButton.Text = Loc.GetString("hire-ui-claim");
        _claimButton.OnPressed += _ => OnClaim?.Invoke();

        var side = Column(8);
        side.HorizontalExpand = true;
        side.AddChild(Scroll(details));
        side.AddChild(_submitButton);
        side.AddChild(_claimButton);
        return new BoxContainer { SeparationOverride = 10, Children = { selector, side } };
    }

    private void UpdateCounter() => _counter.Text = $"{_comment.Text.Length}/{CommentLimit}";

    public void UpdateState(HireTerminalBoundUserInterfaceState state)
    {
        var hasPassport = state.Status != HirePassportStatus.NoPassport;
        var canApply = state.Status is HirePassportStatus.CanApply or HirePassportStatus.Rejected;
        var self = state.Mode == HireTerminalMode.SelfService;

        if (_passportNumber != state.PassportNumber || _formBox.Visible != canApply)
        {
            _passportNumber = state.PassportNumber;
            _selectedId = null;
            _comment.SetText(string.Empty, invokeEvent: true);
        }

        _ejectButton.Disabled = !hasPassport;
        if (hasPassport)
        {
            var passport = Loc.GetString("hire-ui-holder-number", ("number", state.PassportNumber));
            var job = Loc.GetString("hire-ui-holder-job", ("job", state.HolderJob));
            if (!string.IsNullOrWhiteSpace(state.AdditionalJob))
                job += " · " + Loc.GetString("hire-ui-holder-extra", ("job", state.AdditionalJob));
            _holder.SetMessage($"{state.HolderName} · {passport}\n{job}");
        }
        else
            _holder.SetMessage(Loc.GetString("hire-ui-no-passport-hint"));

        _modeLabel.SetMessage(Loc.GetString(self ? "hire-ui-mode-self" : "hire-ui-mode-review"));
        _formBox.Visible = canApply;
        _statusBox.Visible = !canApply;
        _submitButton.Visible = canApply;
        _submitButton.Text = Loc.GetString(self ? "hire-ui-submit-self" : "hire-ui-submit-review");
        _claimButton.Visible = state.Status == HirePassportStatus.ReadyToClaim;
        _rejectedHint.Visible = state.Status == HirePassportStatus.Rejected;
        if (_rejectedHint.Visible)
            _rejectedHint.SetMessage(Loc.GetString("hire-ui-rejected-hint",
                ("position", state.ApplicationPosition), ("note", state.StatusNote)), Warning);

        switch (state.Status)
        {
            case HirePassportStatus.NoPassport:
                SetStatus("hire-ui-status-none-title", Loc.GetString("hire-ui-status-none-text"));
                break;
            case HirePassportStatus.Invalid:
                SetStatus("hire-ui-status-invalid-title", state.StatusNote, Warning);
                break;
            case HirePassportStatus.Pending:
                SetStatus("hire-ui-status-pending-title", Loc.GetString("hire-ui-status-pending-text",
                    ("position", state.ApplicationPosition)));
                break;
            case HirePassportStatus.ReadyToClaim:
                SetStatus("hire-ui-status-approved-title", Loc.GetString("hire-ui-status-approved-text",
                    ("position", state.ApplicationPosition), ("note", state.StatusNote)));
                break;
            case HirePassportStatus.AlreadyHas:
                SetStatus("hire-ui-status-has-title", Loc.GetString("hire-ui-status-has-text",
                    ("job", state.AdditionalJob)));
                break;
        }

        UpdatePositions(state, canApply);
        UpdateQueue(state);
        UpdateLog(state);
    }

    private void SetStatus(string titleKey, string text, Color? color = null)
    {
        _statusTitle.Text = _statusTitle.ToolTip = Loc.GetString(titleKey);
        _statusTitle.FontColorOverride = color;
        _statusText.SetMessage(text);
    }

    private void UpdatePositions(HireTerminalBoundUserInterfaceState state, bool canApply)
    {
        var positions = state.Positions.Select(p => (p.Id, p.Name, p.Department, p.Description)).ToList();
        if (_positions == null || !_positions.SequenceEqual(positions))
        {
            _positions = positions;
            _positionsBox.RemoveAllChildren();
            _positionButtons.Clear();
            if (positions.Count == 0)
                _positionsBox.AddChild(TextBlock(Loc.GetString("hire-ui-positions-empty")));

            var group = new ButtonGroup(isNoneSetAllowed: true);
            foreach (var pos in positions)
            {
                var button = new PositionButton
                {
                    Group = group,
                    MinHeight = 56,
                    ToolTip = $"{pos.Name}\n{pos.Department}\n{pos.Description}",
                };
                if (_prototypes.TryIndex<AdditionalPositionPrototype>(pos.Id, out var job) &&
                    _prototypes.TryIndex(job.Badge, out var key))
                {
                    button.KeyTexture = _entMan.System<SpriteSystem>().GetPrototypeIcon(key).Default;
                    button.KeyName = key.Name;
                }

                var icon = Icon(32);
                icon.Name = $"HireKey_{pos.Id}";
                icon.Texture = button.KeyTexture;
                icon.Modulate = KeyTint(pos.Id);
                var labels = Column(2);
                labels.AddChild(new Label { Text = pos.Name, ClipText = true, StyleClasses = { StyleClass.LabelKeyText } });
                labels.AddChild(new Label { Text = pos.Department, ClipText = true, StyleClasses = { StyleClass.LabelSubText } });
                var row = WithIcon(icon, labels);
                row.Margin = new Thickness(9, 4);
                button.AddChild(row);
                button.OnPressed += _ => SelectPosition(pos.Id);
                _positionButtons[pos.Id] = button;
                _positionsBox.AddChild(button);
            }
        }

        var locked = state.Status is HirePassportStatus.Pending or HirePassportStatus.ReadyToClaim or HirePassportStatus.AlreadyHas;
        foreach (var button in _positionButtons.Values)
            button.Disabled = locked;

        var selection = _selectedId;
        if (locked)
        {
            var name = state.Status == HirePassportStatus.AlreadyHas ? state.AdditionalJob : state.ApplicationPosition;
            selection = positions.FirstOrDefault(p => p.Name == name).Id;
        }
        else if (!canApply && selection == null && positions.Count > 0)
            selection = positions[0].Id;

        SelectPosition(selection);
    }

    private static Color KeyTint(string positionId) => positionId switch
    {
        "ExtraStationengineer" => Color.FromHex("#FFD994"),
        "ExtraRoboticist" => Color.FromHex("#FF9DB9"),
        "ExtraResearchassistant" => Color.FromHex("#ACFFC9"),
        "ExtraSurgeon" => Color.FromHex("#D9ABFF"),
        _ => Color.White,
    };

    private void SelectPosition(string? id)
    {
        _selectedId = id != null && _positionButtons.ContainsKey(id) ? id : null;
        foreach (var (key, button) in _positionButtons)
            button.Pressed = key == _selectedId;

        _submitButton.Disabled = !_formBox.Visible || _selectedId == null;
        if (_selectedId == null)
        {
            _positionTitle.Text = _positionTitle.ToolTip = Loc.GetString("hire-ui-step-position");
            _department.SetMessage(Loc.GetString(_positionButtons.Count == 0 ? "hire-ui-positions-empty" : "hire-ui-selected-none"));
            _keyIcon.Visible = _positionDetails.Visible = false;
            return;
        }

        var position = _positions!.First(p => p.Id == _selectedId);
        var selected = _positionButtons[_selectedId];
        _positionTitle.Text = _positionTitle.ToolTip = position.Name;
        _department.SetMessage(position.Department);
        _positionDetails.Visible = true;
        _keyIcon.Texture = selected.KeyTexture;
        _keyIcon.Modulate = KeyTint(position.Id);
        _keyIcon.Visible = selected.KeyTexture != null;
        _description.Visible = !string.IsNullOrWhiteSpace(position.Description);
        _description.SetMessage(position.Description);
        _keyName.Visible = selected.KeyName != null;
        _keyName.Text = _keyName.ToolTip = Loc.GetString("hire-ui-issued-key", ("key", selected.KeyName ?? string.Empty));
    }

    private void UpdateQueue(HireTerminalBoundUserInterfaceState state)
    {
        _queueTab.Visible = state.Mode == HireTerminalMode.NeedsReview;
        if (!_queueTab.Visible)
        {
            if (_queueTab.Pressed)
            {
                _applicationTab.Pressed = true;
                _pages.CurrentTab = 0;
            }
            return;
        }

        var reviewer = _player.LocalEntity is { } local && state.Reviewers.Contains(_entMan.GetNetEntity(local));
        _queueTab.Text = Loc.GetString("hire-ui-queue-tab", ("count", state.Pending.Count));
        _queueTitle.SetMessage(Loc.GetString(reviewer ? "hire-ui-queue-title-reviewer" : "hire-ui-queue-title",
            ("count", state.Pending.Count)));

        var queue = state.Pending.Select(p =>
            (p.Id, p.ApplicantName, p.CurrentJob, p.PositionName, p.Department, p.Comment, p.Time)).ToList();
        if (_isReviewer == reviewer && _queue != null && _queue.SequenceEqual(queue))
            return;

        _queue = queue;
        _isReviewer = reviewer;
        _queueList.RemoveAllChildren();
        if (queue.Count == 0)
            _queueList.AddChild(TextBlock(Loc.GetString("hire-ui-queue-empty")));

        foreach (var app in queue)
        {
            var body = Column(4);
            var name = TextBlock(Loc.GetString("hire-ui-queue-applicant",
                ("name", app.ApplicantName), ("time", app.Time)));
            name.StyleClasses.Add(StyleClass.LabelKeyText);
            body.AddChild(name);
            body.AddChild(TextBlock(Loc.GetString("hire-ui-queue-line", ("job", app.CurrentJob),
                ("position", app.PositionName), ("department", app.Department))));
            if (!string.IsNullOrWhiteSpace(app.Comment))
                body.AddChild(TextBlock(app.Comment));

            if (reviewer)
            {
                var approve = ReviewButton("hire-ui-approve");
                approve.OnPressed += _ => OnApprove?.Invoke(app.Id);
                var reject = ReviewButton("hire-ui-reject");
                reject.Label.FontColorOverride = Warning;
                reject.OnPressed += _ => OnReject?.Invoke(app.Id);
                body.AddChild(new BoxContainer { SeparationOverride = 8, Children = { approve, reject } });
            }
            else
                body.AddChild(TextBlock(Loc.GetString("hire-ui-queue-waiting")));

            _queueList.AddChild(Card(body));
        }
    }

    private static Button ReviewButton(string key) => new()
    {
        Text = Loc.GetString(key),
        MinWidth = 110,
        TextAlign = Label.AlignMode.Center,
    };

    private void UpdateLog(HireTerminalBoundUserInterfaceState state)
    {
        var log = state.Log.Select(e => (e.Time, e.Name, e.PositionName, e.Department, e.ApprovedBy)).ToList();
        if (_log != null && _log.SequenceEqual(log))
            return;

        _log = log;
        _logList.RemoveAllChildren();
        if (log.Count == 0)
            _logList.AddChild(TextBlock(Loc.GetString("hire-ui-log-empty")));

        foreach (var entry in log)
        {
            var body = Column(3);
            var name = TextBlock(entry.Name);
            name.StyleClasses.Add(StyleClass.LabelKeyText);
            body.AddChild(name);
            body.AddChild(TextBlock(Loc.GetString("hire-ui-log-position", ("position", entry.PositionName),
                ("department", entry.Department))));
            body.AddChild(TextBlock(Loc.GetString("hire-ui-log-meta", ("time", entry.Time), ("by", entry.ApprovedBy))));
            _logList.AddChild(Card(body));
        }
    }

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
    };

    private static BoxContainer ColumnWithList(Control heading, Control list)
    {
        var column = Column(6);
        column.AddChild(heading);
        column.AddChild(Scroll(list));
        return column;
    }

    private static ScrollContainer Scroll(Control child) => new()
    {
        VerticalExpand = true,
        HScrollEnabled = false,
        Children = { child },
    };

    private static PanelContainer Card(Control child)
    {
        child.Margin = new Thickness(8, 3);
        return new PanelContainer { StyleClasses = { StyleClass.PanelDark }, Children = { child } };
    }

    private static RichTextLabel TextBlock(string text)
    {
        var label = new RichTextLabel { VerticalAlignment = VAlignment.Center };
        label.SetMessage(text);
        return label;
    }

    private static TextureRect Icon(int size) => new()
    {
        SetSize = new Vector2(size),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Center,
    };

    private static BoxContainer WithIcon(TextureRect icon, Control text)
    {
        text.VerticalAlignment = VAlignment.Center;
        text.HorizontalExpand = true;
        return new BoxContainer { SeparationOverride = 10, Children = { icon, text } };
    }

    private sealed class PositionButton : ContainerButton
    {
        public Texture? KeyTexture;
        public string? KeyName;

        private static readonly StyleBoxFlat Normal = new(Color.FromHex("#232328"));
        private static readonly StyleBoxFlat Hover = new(Color.FromHex("#303036"));
        private static readonly StyleBoxFlat Selected = new(Color.FromHex("#3A3A42"))
        {
            BorderColor = Color.FromHex("#CACAD0"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 0,
        };

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            StyleBoxOverride = DrawMode switch
            {
                DrawModeEnum.Pressed => Selected,
                DrawModeEnum.Disabled when Pressed => Selected,
                DrawModeEnum.Hover => Hover,
                _ => Normal,
            };
        }
    }
}
