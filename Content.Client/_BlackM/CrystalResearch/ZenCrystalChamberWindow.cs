using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.CrystalResearch;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.CrystalResearch;

public sealed class ZenCrystalChamberWindow : FancyWindow
{
    public event Action<ZenCrystalCommandMessage>? Command;
    private readonly Label _sample = ZenResearchUi.Label(style: StyleClass.LabelHeading);
    private readonly Label _stage = ZenResearchUi.Label(style: StyleClass.LabelSubText);
    private readonly TextureRect _device = ZenResearchUi.Image(64);
    private readonly PanelContainer _measurements;
    private readonly PanelContainer _mediumRow;
    private readonly PanelContainer _outputRow;
    private readonly RichTextLabel _growthLabel = ZenResearchUi.Text();
    private readonly RichTextLabel _temperature = ZenResearchUi.Text();
    private readonly RichTextLabel _readings = ZenResearchUi.Text();
    private readonly RichTextLabel _status = ZenResearchUi.Text();
    private readonly RichTextLabel _reaction = ZenResearchUi.Text();
    private readonly RichTextLabel _medium = ZenResearchUi.Text();
    private readonly RichTextLabel _output = ZenResearchUi.Text();
    private readonly RichTextLabel _hazard = ZenResearchUi.Text();
    private readonly RichTextLabel _risk = ZenResearchUi.Text();
    private readonly ProgressBar _progress = ZenResearchUi.Gauge();
    private readonly ProgressBar _instability = ZenResearchUi.Gauge();
    private readonly BoxContainer _actions = ZenResearchUi.Column(6);
    private readonly BoxContainer _growthModes = new() { SeparationOverride = 6 };
    private readonly BoxContainer _generationModes = new() { SeparationOverride = 6 };
    private readonly Button _growth;
    private readonly Button _finalize;
    private readonly Button _normal;
    private readonly Button _forced;
    private readonly Button _stop;
    private readonly Button _accelerate;
    private readonly Button _quench;
    private bool _confirmQuench;
    private bool _canQuench;
    private NetEntity? _sampleEntity;
    private bool? _resonator;

    public ZenCrystalChamberWindow()
    {
        Title = Loc.GetString("zen-crystal-ui-chamber-title");
        MinSize = new Vector2(620, 360);
        SetSize = new Vector2(690, 440);
        var root = ZenResearchUi.Body();
        var sample = ZenResearchUi.Column(5);
        var identity = ZenResearchUi.Column(3);
        identity.AddChild(ZenResearchUi.Label(Loc.GetString("zen-lab-ui-sample")));
        identity.AddChild(_stage);
        sample.AddChild(ZenResearchUi.Row(ZenResearchUi.WithIcon(ZenResearchUi.Image(32, "ZenCrystalSample"), identity)));
        var gauges = ZenResearchUi.Column(6);
        gauges.AddChild(_growthLabel);
        gauges.AddChild(_progress);
        gauges.AddChild(_readings);
        gauges.AddChild(_instability);
        gauges.AddChild(_temperature);
        _measurements = ZenResearchUi.Row(gauges);
        sample.AddChild(_measurements);
        sample.AddChild(_risk);

        var page = ZenResearchUi.Page();
        var header = ZenResearchUi.Column(3);
        header.AddChild(_sample);
        header.AddChild(_status);
        page.AddChild(ZenResearchUi.WithIcon(_device, header));
        page.AddChild(ZenResearchUi.Divider());
        page.AddChild(_reaction);
        _mediumRow = ZenResearchUi.Row(_medium);
        _outputRow = ZenResearchUi.Row(_output);
        page.AddChild(_mediumRow);
        page.AddChild(_outputRow);
        var controls = ZenResearchUi.Column();
        controls.AddChild(ZenResearchUi.Scroll(page));
        root.AddChild(ZenResearchUi.Columns(ZenResearchUi.Scroll(sample), controls, 220));
        root.AddChild(_hazard);

        _actions.Visible = false;
        _actions.AddChild(_growthModes);
        _growth = Action("zen-crystal-ui-growth", ZenCrystalCommand.StartGrowth, parent: _growthModes);
        _accelerate = Action("zen-lab-accelerate", ZenCrystalCommand.AccelerateGrowth, parent: _growthModes);
        _accelerate.ToolTip = Loc.GetString("zen-lab-accelerate-tooltip");
        _finalize = Action("zen-crystal-ui-finalize", ZenCrystalCommand.Finalize);
        _normal = Action("zen-crystal-ui-normal", ZenCrystalCommand.Generate, 0, _generationModes);
        _forced = Action("zen-crystal-ui-forced", ZenCrystalCommand.Generate, 1, _generationModes);
        _normal.ToggleMode = true;
        _forced.ToggleMode = true;
        _normal.ToolTip = Loc.GetString("zen-crystal-ui-normal-tooltip");
        _forced.ToolTip = Loc.GetString("zen-crystal-ui-forced-tooltip");
        _actions.AddChild(_generationModes);
        _stop = Action("zen-crystal-ui-stop", ZenCrystalCommand.Stop);
        _quench = new Button { Text = Loc.GetString("zen-lab-quench"), HorizontalExpand = true, MinHeight = 30 };
        _quench.Label.FontColorOverride = ZenResearchUi.Warning;
        _quench.ToolTip = Loc.GetString("zen-lab-quench-tooltip");
        _quench.OnPressed += _ =>
        {
            if (!_canQuench)
                return;
            if (!_confirmQuench)
            {
                _confirmQuench = true;
                _quench.Text = Loc.GetString("zen-lab-quench-confirm");
                return;
            }
            _confirmQuench = false;
            Command?.Invoke(new ZenCrystalCommandMessage(ZenCrystalCommand.Quench, sample: _sampleEntity));
        };
        _actions.AddChild(_quench);
        root.AddChild(_actions);
        ContentsContainer.AddChild(root);
    }

    private Button Action(string key, ZenCrystalCommand command, int value = 0, BoxContainer? parent = null)
    {
        var button = new Button { Text = Loc.GetString(key), HorizontalExpand = true, MinHeight = 30 };
        button.OnPressed += _ => Command?.Invoke(new ZenCrystalCommandMessage(command, value));
        (parent ?? _actions).AddChild(button);
        return button;
    }

    public void UpdateState(ZenCrystalChamberState state)
    {
        if (_sampleEntity != state.Sample)
        {
            _sampleEntity = state.Sample;
            _confirmQuench = false;
        }
        if (_resonator != state.Resonator)
        {
            _resonator = state.Resonator;
            Title = Loc.GetString(state.Resonator ? "zen-crystal-ui-resonator-title" : "zen-crystal-ui-chamber-title");
            _device.Texture = ZenResearchUi.Icon(state.Resonator ? "MachineZenCrystalResonator" : "MachineZenCrystalChamber");
        }

        _sample.Text = _sample.ToolTip = state.HasCrystal ? state.Name : Loc.GetString("zen-crystal-ui-no-crystal");
        _stage.Text = _stage.ToolTip = state.HasCrystal
            ? Loc.GetString("zen-crystal-stage-" + state.Stage.ToString().ToLowerInvariant())
            : Loc.GetString("zen-lab-ui-empty");
        _measurements.Visible = state.HasCrystal;
        _growthLabel.Visible = state.HasCrystal;
        _growthLabel.SetMessage(state.Resonator
            ? Loc.GetString("zen-crystal-ui-energy", ("energy", (int) state.Energy), ("capacity", (int) state.EnergyCapacity))
            : Loc.GetString("zen-lab-ui-growth-progress", ("progress", (int) Math.Round(state.Growth * 100f))));
        _readings.Visible = state.HasCrystal && !state.Resonator;
        _readings.SetMessage(Loc.GetString("zen-lab-ui-readings", ("step", state.Step), ("total", state.Tasks),
            ("quality", (int) Math.Round(state.Quality * 100f)), ("instability", (int) state.Instability)));
        _progress.Visible = state.HasCrystal;
        _progress.Value = state.Resonator
            ? Math.Clamp(state.Energy / Math.Max(1f, state.EnergyCapacity), 0f, 1f)
            : state.Growth;
        _instability.Visible = state.HasCrystal && !state.Resonator;
        ZenResearchUi.SetInstability(_instability, state.Instability);
        _hazard.Visible = state.Runaway;
        _hazard.SetMessage(FormattedMessage.FromMarkupPermissive(state.Hazard), ZenResearchUi.Warning);
        _risk.Visible = state.HasCrystal && !state.Resonator && state.Stage is not (ZenCrystalStage.Researched or ZenCrystalStage.Exhausted);
        _risk.SetMessage(Loc.GetString("zen-lab-growth-reward", ("progress", (int) Math.Round(state.BonusProgress * 100f))),
            ZenResearchUi.Muted);
        var status = !state.Powered ? Loc.GetString("zen-crystal-ui-no-power") : state.Status;
        if (state.Operation != null)
            status += " " + Loc.GetString("zen-crystal-ui-seconds", ("seconds", state.RemainingSeconds));
        var needsServer = state.HasCrystal && !state.Connected &&
            (state.Resonator ? state.Stage == ZenCrystalStage.Researched : state.Stage == ZenCrystalStage.Mature);
        if (state.Powered && needsServer)
            status = Loc.GetString("zen-crystal-no-server");
        else if (state.Powered && state.Resonator && state.Running)
            status = Loc.GetString(state.Forced ? "zen-crystal-generating-forced" : "zen-crystal-generating");
        else if (state.Powered && state.Resonator && !state.HasCrystal)
            status = Loc.GetString("zen-lab-ui-resonator-empty");
        _status.Visible = !string.IsNullOrWhiteSpace(status);
        _status.SetMessage(status, !state.Powered || needsServer ? ZenResearchUi.Warning : ZenResearchUi.Ink);
        _temperature.Visible = state.HasCrystal && !state.Resonator;
        _temperature.SetMessage(Loc.GetString("zen-lab-temperature-live", ("temperature", state.Temperature.ToString("F1"))));
        _reaction.Visible = _temperature.Visible && state.Exposing && !string.IsNullOrWhiteSpace(state.Reaction);
        _reaction.SetMessage(state.Reaction);
        _mediumRow.Visible = !state.Resonator;
        _medium.SetMessage(Loc.GetString(state.LidOpen ? "zen-lab-lid-open" : "zen-lab-lid-closed") + "\n" +
            (state.MediumPresent
                ? Loc.GetString("zen-lab-cartridge-state", ("medium", state.MediumName),
                    ("state", Loc.GetString(state.MediumSpent ? "zen-lab-medium-spent" : "zen-lab-medium-fresh")))
                : Loc.GetString("zen-lab-medium-missing")));
        _outputRow.Visible = state.Resonator && state.HasCrystal;
        _output.SetMessage(Loc.GetString("zen-lab-resonator-output",
            ("rate", state.Running && state.Powered && state.Connected ? state.Forced ? 900 : 480 : 0),
            ("minutes", (int) Math.Ceiling(state.Energy / (state.Forced ? 150f : 60f)))));
        var ready = state.Powered && !state.Exposing && state.Operation == null && !state.Runaway;
        _growthModes.Visible = !state.Resonator && state.Stage == ZenCrystalStage.Growth;
        _growth.Disabled = !ready || state.LidOpen || (state.Running && !state.AcceleratedGrowth);
        _accelerate.Disabled = !ready || state.LidOpen || (state.Running && state.AcceleratedGrowth);
        _finalize.Visible = !state.Resonator && state.Stage == ZenCrystalStage.Mature;
        _finalize.Disabled = !ready || state.LidOpen || !state.Connected;
        _generationModes.Visible = state.Resonator && state.Stage == ZenCrystalStage.Researched;
        _normal.Pressed = state.Running && !state.Forced;
        _forced.Pressed = state.Running && state.Forced;
        _normal.Disabled = !ready || !state.Connected || (state.Running && !state.Forced);
        _forced.Disabled = !ready || !state.Connected || (state.Running && state.Forced);
        _stop.Visible = !state.Exposing && (state.Running || state.Operation != null);
        _stop.Disabled = !state.Powered;
        _canQuench = state.HasCrystal && !state.Resonator && (state.Runaway || state.Instability >= 65f) &&
            state.Stage is not (ZenCrystalStage.Researched or ZenCrystalStage.Exhausted);
        _quench.Visible = _canQuench;
        _quench.Disabled = !_canQuench;
        _actions.Visible = state.HasCrystal && (_growthModes.Visible || _generationModes.Visible ||
            _finalize.Visible || _stop.Visible || _quench.Visible);
        if (!_canQuench)
            _confirmQuench = false;
        _quench.Text = Loc.GetString(_confirmQuench ? "zen-lab-quench-confirm" : "zen-lab-quench");
    }
}
