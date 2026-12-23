using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Medical;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Medical;

public sealed class SurgeryWindow : FancyWindow
{
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly RichTextLabel _patient = new() { HorizontalExpand = true };
    private readonly Label _pulse = new() { StyleClasses = { StyleClass.LabelKeyText } };
    private readonly Label _summary = new() { StyleClasses = { StyleClass.LabelKeyText } };
    private readonly RichTextLabel _current = new() { HorizontalExpand = true };
    private readonly RichTextLabel _tool = new() { HorizontalExpand = true };
    private readonly Label _progressLabel = new() { StyleClasses = { StyleClass.LabelSubText } };
    private readonly RichTextLabel _deadHint = new() { HorizontalExpand = true, Visible = false };
    private readonly RichTextLabel _status = new() { HorizontalExpand = true };
    private readonly ProgressBar _progress = new()
    {
        MinValue = 0f,
        MaxValue = 1f,
        SetHeight = 10f,
        HorizontalExpand = true,
        BackgroundStyleBoxOverride = new StyleBoxFlat(Color.FromHex("#3E3E44")),
        ForegroundStyleBoxOverride = new StyleBoxFlat(Color.FromHex("#CACAD0")),
    };
    private readonly BoxContainer _progressRow = Column(4);
    private readonly PanelContainer[] _stepPanels = new PanelContainer[6];
    private readonly Label[] _marks = new Label[6];
    private readonly TextureRect[] _rowIcons = new TextureRect[6];
    private readonly TextureRect _activeIcon;
    private readonly Texture? _scalpelIcon;
    private readonly Texture? _hemostatIcon;
    private readonly Texture? _retractorIcon;
    private readonly Texture? _drillIcon;
    private readonly Texture? _sawIcon;
    private readonly Texture? _cauteryIcon;
    private readonly Texture? _remainsIcon;
    private readonly Texture? _headcrabIcon;
    private readonly ScrollContainer _stepsScroll;
    private readonly Button _primary = new() { HorizontalExpand = true, MinHeight = 34, Disabled = true };
    private Vector2 _fittedViewport;
    private bool _compact;
    private SurgeryUiState? _state;
    private string? _statusText;
    private string? _patientText;
    private string? _currentText;
    private string? _toolText;

    public event Action<SurgeryActionMessage>? ActionRequested;

    public SurgeryWindow()
    {
        Title = Loc.GetString("surgery-ui-title");
        MinSize = new Vector2(440, 485);
        SetSize = new Vector2(540, 620);

        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var sprites = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();
        Texture? Icon(string id) => prototypes.TryIndex<EntityPrototype>(id, out var prototype)
            ? sprites.GetPrototypeIcon(prototype).Default
            : null;

        _scalpelIcon = Icon("Scalpel");
        _hemostatIcon = Icon("Hemostat");
        _retractorIcon = Icon("Retractor");
        _drillIcon = Icon("Drill");
        _sawIcon = Icon("Saw");
        _cauteryIcon = Icon("Cautery");
        _remainsIcon = Icon("SpentHeadcrab");
        _headcrabIcon = Icon("ClothingHeadHeadcrab");
        _activeIcon = Image(_scalpelIcon, 44);

        var root = Column(8);
        root.Margin = new Thickness(10);

        var overview = Column(4);
        var patientRow = new BoxContainer { SeparationOverride = 5 };
        patientRow.AddChild(Image(_headcrabIcon, 34));
        var patientInfo = Column(2);
        patientInfo.AddChild(_patient);
        var vitals = new BoxContainer { SeparationOverride = 5 };
        vitals.AddChild(Image(Icon("OrganHumanHeart"), 22));
        vitals.AddChild(_pulse);
        patientInfo.AddChild(vitals);
        patientRow.AddChild(patientInfo);
        overview.AddChild(patientRow);
        SetText(_deadHint, Loc.GetString("surgery-ui-dead-hint"));
        overview.AddChild(_deadHint);
        root.AddChild(Card(overview));

        var listHeader = new BoxContainer { SeparationOverride = 8 };
        listHeader.AddChild(new Label
        {
            Text = Loc.GetString("surgery-ui-sequence"),
            HorizontalExpand = true,
            StyleClasses = { StyleClass.LabelHeading },
        });
        listHeader.AddChild(_summary);
        root.AddChild(listHeader);

        var list = Column(3);
        list.AddChild(StepRow(0, _scalpelIcon, Loc.GetString("surgery-ui-stage-preparation"), Loc.GetString("surgery-ui-tool-name-scalpel")));
        list.AddChild(StepRow(1, _retractorIcon, Loc.GetString("surgery-ui-stage-exposure"), Loc.GetString("surgery-ui-tool-name-retractor")));
        list.AddChild(StepRow(2, _drillIcon, Loc.GetString("surgery-ui-stage-unfasten"), Loc.GetString("surgery-ui-tool-name-drill")));
        list.AddChild(StepRow(3, _sawIcon, Loc.GetString("surgery-ui-stage-separate"), Loc.GetString("surgery-ui-tool-name-saw")));
        list.AddChild(StepRow(4, _cauteryIcon, Loc.GetString("surgery-ui-stage-neutralize"), Loc.GetString("surgery-ui-tool-name-cautery")));
        list.AddChild(StepRow(5, _hemostatIcon, Loc.GetString("surgery-ui-stage-extraction"), Loc.GetString("surgery-ui-tool-name-hemostat")));
        _stepsScroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            MinHeight = 85,
            Children = { list },
        };
        root.AddChild(_stepsScroll);

        var task = Column(6);
        var taskHeader = new BoxContainer { SeparationOverride = 8 };
        taskHeader.AddChild(_activeIcon);
        var taskLabels = Column(3);
        taskLabels.VerticalAlignment = VAlignment.Center;
        taskLabels.AddChild(_current);
        taskLabels.AddChild(_tool);
        taskHeader.AddChild(taskLabels);
        task.AddChild(taskHeader);
        _progressRow.AddChild(_progressLabel);
        _progressRow.AddChild(_progress);
        _progressRow.Visible = false;
        task.AddChild(_progressRow);
        task.AddChild(new Separator { StyleClasses = { StyleClass.LowDivider } });
        task.AddChild(_status);
        root.AddChild(Card(task));

        _primary.Text = Loc.GetString("surgery-ui-continue");
        _primary.OnPressed += _ =>
        {
            if (_state is { Busy: false, CanExecute: true } operation &&
                operation.Stage is not (SurgeryStage.Completed or SurgeryStage.Failed))
                ActionRequested?.Invoke(new SurgeryActionMessage(operation.Revision, SurgeryAction.Continue));
        };
        root.AddChild(_primary);
        ContentsContainer.AddChild(root);
        OnOpen += FitViewport;

        SetTextIfChanged(_patient, Loc.GetString("surgery-ui-waiting"), ref _patientText, bold: true);
        SetTextIfChanged(_current, Loc.GetString("surgery-ui-stage-preparation"), ref _currentText, bold: true);
        SetTextIfChanged(_tool, Loc.GetString("surgery-ui-tool-scalpel"), ref _toolText);
        _summary.Text = Loc.GetString("surgery-ui-completed-count", ("done", 0), ("total", _stepPanels.Length));
        SetText(_status, Loc.GetString("surgery-ui-waiting"));
        UpdateSteps(0, false);
    }

    public void UpdateState(SurgeryUiState state)
    {
        _state = state;
        var total = Math.Max(1, state.TotalSteps);
        var completed = Math.Clamp(state.Step, 0, total);
        var terminal = state.Stage is SurgeryStage.Completed or SurgeryStage.Failed;

        SetTextIfChanged(_patient, state.PatientName, ref _patientText, bold: true);
        _patient.ToolTip = state.PatientName;
        var dead = state.Pulse <= 0f;
        _pulse.Text = dead
            ? Loc.GetString("surgery-ui-pulse-none")
            : Loc.GetString("surgery-ui-pulse", ("bpm", (int) Math.Clamp(state.Pulse, 0f, 200f)));
        _pulse.SetOnlyStyleClass(dead ? StyleClass.StatusBad : StyleClass.LabelKeyText);
        _deadHint.Visible = dead && !_compact;

        _summary.Text = Loc.GetString("surgery-ui-completed-count", ("done", completed), ("total", total));
        UpdateSteps(completed, terminal);

        var stage = Loc.GetString(state.Stage switch
        {
            SurgeryStage.Exposure => "surgery-ui-stage-exposure",
            SurgeryStage.Unfasten => "surgery-ui-stage-unfasten",
            SurgeryStage.Separate => "surgery-ui-stage-separate",
            SurgeryStage.Neutralize => "surgery-ui-stage-neutralize",
            SurgeryStage.Extraction => "surgery-ui-stage-extraction",
            SurgeryStage.Completed => "surgery-ui-stage-completed",
            SurgeryStage.Failed => "surgery-ui-stage-failed",
            _ => "surgery-ui-stage-preparation",
        });
        var current = terminal
            ? stage
            : Loc.GetString("surgery-ui-current-step", ("number", Math.Min(completed + 1, total)), ("stage", stage));
        SetTextIfChanged(_current, current, ref _currentText, bold: true);
        _current.ToolTip = current;
        var tool = Loc.GetString(state.Stage switch
        {
            SurgeryStage.Completed => "surgery-ui-tool-removed",
            SurgeryStage.Failed => "surgery-ui-tool-suspended",
            _ => state.Tool switch
            {
                SurgeryTool.Hemostat => "surgery-ui-tool-hemostat",
                SurgeryTool.Retractor => "surgery-ui-tool-retractor",
                SurgeryTool.Drill => "surgery-ui-tool-drill",
                SurgeryTool.Saw => "surgery-ui-tool-saw",
                SurgeryTool.Cautery => "surgery-ui-tool-cautery",
                _ => "surgery-ui-tool-scalpel",
            },
        });
        SetTextIfChanged(_tool, tool, ref _toolText);
        _tool.ToolTip = tool;
        _activeIcon.Texture = state.Stage switch
        {
            SurgeryStage.Completed => _remainsIcon,
            SurgeryStage.Failed => _headcrabIcon,
            _ => state.Tool switch
            {
                SurgeryTool.Hemostat => _hemostatIcon,
                SurgeryTool.Retractor => _retractorIcon,
                SurgeryTool.Drill => _drillIcon,
                SurgeryTool.Saw => _sawIcon,
                SurgeryTool.Cautery => _cauteryIcon,
                _ => _scalpelIcon,
            },
        };

        var status = string.IsNullOrEmpty(state.Status) ? Loc.GetString("surgery-ui-waiting") : state.Status;
        if (_statusText != status)
        {
            _statusText = status;
            SetText(_status, status);
        }

        _progressRow.Visible = state.Busy && !terminal;
        _primary.Disabled = state.Busy || !state.CanExecute || terminal;
        _primary.Visible = !terminal;
        _primary.Text = Loc.GetString(state.Busy
            ? "surgery-ui-working"
            : completed == 0 ? "surgery-ui-start" : "surgery-ui-continue");
        RefreshProgress();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        FitViewport();
        RefreshProgress();
    }

    private void FitViewport()
    {
        var available = UserInterfaceManager.WindowRoot.Size - new Vector2(20f);
        if (available.X <= 0f || available.Y <= 0f || available == _fittedViewport)
            return;

        _fittedViewport = available;
        _compact = available.Y < 490f;
        _stepsScroll.MinHeight = _compact ? 0f : 85f;
        _activeIcon.SetSize = new Vector2(_compact ? 32f : 44f);
        foreach (var icon in _rowIcons)
            icon.SetSize = new Vector2(_compact ? 24f : 28f);
        _deadHint.Visible = !_compact && _state is { Pulse: <= 0f };
        MinSize = Vector2.Min(new Vector2(440f, 485f), available);
        SetSize = Vector2.Min(Vector2.Max(SetSize, MinSize), available);
    }

    private void RefreshProgress()
    {
        if (_state is not { Busy: true } state || !_progressRow.Visible)
            return;

        var duration = (state.PhaseEnd - state.PhaseStart).TotalSeconds;
        var now = _timing.CurTime;
        var remaining = Math.Max(0d, (state.PhaseEnd - now).TotalSeconds);
        _progress.Value = duration > 0d
            ? Math.Clamp((float) ((now - state.PhaseStart).TotalSeconds / duration), 0f, 1f)
            : 0f;
        _progressLabel.Text = Loc.GetString("surgery-ui-progress-remaining", ("seconds", Math.Round(remaining, 1)));
    }

    private PanelContainer StepRow(int index, Texture? icon, string text, string tool)
    {
        var row = new BoxContainer
        {
            SeparationOverride = 5,
            Margin = new Thickness(5, 2),
            VerticalAlignment = VAlignment.Center,
        };
        row.AddChild(new Label
        {
            Text = Loc.GetString("surgery-ui-step-number", ("number", index + 1)),
            MinWidth = 20,
            StyleClasses = { StyleClass.LabelSubText },
            VerticalAlignment = VAlignment.Center,
        });
        var itemIcon = Image(icon, 28);
        _rowIcons[index] = itemIcon;
        row.AddChild(itemIcon);
        var mark = new Label { MinWidth = 16, Align = Label.AlignMode.Center, VerticalAlignment = VAlignment.Center };
        row.AddChild(mark);
        var actionLabel = new RichTextLabel
        {
            HorizontalExpand = true,
            ToolTip = text + "\n" + tool,
        };
        var description = new FormattedMessage();
        description.AddText(text);
        description.PushColor(Color.FromHex("#A8A8B0"));
        description.AddText("  ·  " + tool);
        description.Pop();
        actionLabel.SetMessage(description);
        row.AddChild(actionLabel);
        _marks[index] = mark;
        var panel = new PanelContainer
        {
            StyleClasses = { StyleClass.PanelDark },
            HorizontalExpand = true,
            Children = { row },
        };
        _stepPanels[index] = panel;
        return panel;
    }

    private void UpdateSteps(int completed, bool terminal)
    {
        for (var i = 0; i < _stepPanels.Length; ++i)
        {
            var done = i < completed;
            var active = i == completed && !terminal;
            _stepPanels[i].SetOnlyStyleClass(active ? StyleClass.PanelLight : StyleClass.PanelDark);
            _marks[i].Text = done
                ? Loc.GetString("surgery-ui-mark-done")
                : active ? Loc.GetString("surgery-ui-mark-current") : string.Empty;
            _marks[i].ToolTip = Loc.GetString(done
                ? "surgery-ui-mark-done-tooltip"
                : active ? "surgery-ui-mark-current-tooltip" : "surgery-ui-mark-pending-tooltip");
        }
    }

    private static BoxContainer Column(int separation = 5) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = separation,
        HorizontalExpand = true,
    };

    private static PanelContainer Card(Control child)
    {
        child.Margin = new Thickness(8, 6);
        return new PanelContainer
        {
            StyleClasses = { StyleClass.PanelDark },
            HorizontalExpand = true,
            Children = { child },
        };
    }

    private static TextureRect Image(Texture? icon, int size) => new()
    {
        Texture = icon,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        SetSize = new Vector2(size),
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private static void SetTextIfChanged(RichTextLabel label, string text, ref string? last, bool bold = false)
    {
        if (last == text)
            return;

        last = text;
        SetText(label, text, bold);
    }

    private static void SetText(RichTextLabel label, string text, bool bold = false)
    {
        var message = new FormattedMessage();
        if (bold)
            message.PushTag(new MarkupNode("bold", null, null));
        message.AddText(text);
        if (bold)
            message.Pop();
        label.SetMessage(message);
    }
}
