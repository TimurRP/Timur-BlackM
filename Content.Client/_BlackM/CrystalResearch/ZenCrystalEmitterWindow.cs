using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.CrystalResearch;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.CrystalResearch;

public sealed class ZenCrystalEmitterWindow : FancyWindow
{
    public event Action<ZenCrystalEmitterCommandMessage>? Command;
    private readonly Label _title = ZenResearchUi.Label(style: StyleClass.LabelHeading);
    private readonly TextureRect _device = ZenResearchUi.Image(64);
    private readonly RichTextLabel _target = ZenResearchUi.Text();
    private readonly PanelContainer _resourceRow;
    private ZenCrystalExposure? _exposure;
    private readonly RichTextLabel _status = ZenResearchUi.Text();
    private readonly RichTextLabel _readings = ZenResearchUi.Text();
    private readonly RichTextLabel _rate = ZenResearchUi.Text();
    private readonly RichTextLabel _resource = ZenResearchUi.Text();
    private readonly RichTextLabel _hazard = ZenResearchUi.Text();
    private readonly ProgressBar _instability = ZenResearchUi.Gauge();
    private readonly ProgressBar _reserve = ZenResearchUi.Gauge();
    private readonly Button _toggle = new() { HorizontalExpand = true, MinHeight = 32, Disabled = true };

    public ZenCrystalEmitterWindow()
    {
        MinSize = new Vector2(560, 305);
        SetSize = new Vector2(650, 365);
        var root = ZenResearchUi.Body();
        var monitor = ZenResearchUi.Column(5);
        var sample = ZenResearchUi.Column(5);
        sample.AddChild(ZenResearchUi.Label(Loc.GetString("zen-lab-ui-sample")));
        sample.AddChild(_readings);
        sample.AddChild(_instability);
        monitor.AddChild(ZenResearchUi.Row(sample));
        var resource = ZenResearchUi.Column(5);
        resource.AddChild(_resource);
        resource.AddChild(_reserve);
        _resourceRow = ZenResearchUi.Row(resource);
        monitor.AddChild(_resourceRow);

        var page = ZenResearchUi.Page();
        var header = ZenResearchUi.Column(3);
        header.AddChild(_title);
        header.AddChild(_rate);
        page.AddChild(ZenResearchUi.WithIcon(_device, header));
        page.AddChild(ZenResearchUi.Divider());
        page.AddChild(ZenResearchUi.Label(Loc.GetString("zen-lab-ui-target")));
        page.AddChild(ZenResearchUi.Row(ZenResearchUi.WithIcon(ZenResearchUi.Image(32, "MachineZenCrystalChamber"), _target)));
        page.AddChild(_status);
        root.AddChild(ZenResearchUi.Columns(ZenResearchUi.Scroll(monitor), ZenResearchUi.Scroll(page)));
        root.AddChild(_hazard);
        root.AddChild(_toggle);
        ContentsContainer.AddChild(root);
        _toggle.OnPressed += _ => Command?.Invoke(new ZenCrystalEmitterCommandMessage());
    }

    public void UpdateState(ZenCrystalEmitterState state)
    {
        var thermal = state.Exposure is ZenCrystalExposure.Heat or ZenCrystalExposure.Cold;
        if (_exposure != state.Exposure)
        {
            _exposure = state.Exposure;
            Title = Loc.GetString("zen-lab-apparatus-" + state.Exposure.ToString().ToLowerInvariant());
            _device.Texture = ZenResearchUi.Icon(state.Exposure switch
            {
                ZenCrystalExposure.Heat => "ZenCrystalHeater",
                ZenCrystalExposure.Cold => "ZenCrystalCooler",
                ZenCrystalExposure.Electricity => "ZenCrystalDischarger",
                _ => "ZenCrystalIrradiator",
            });
        }

        _title.Text = Loc.GetString(state.Active ? "zen-lab-ui-active" : "zen-lab-ui-idle");
        _target.SetMessage(state.Connected ? state.Target : Loc.GetString("zen-lab-link-required"),
            state.Connected ? ZenResearchUi.Ink : ZenResearchUi.Warning);
        _hazard.Visible = !string.IsNullOrEmpty(state.Hazard);
        _hazard.SetMessage(FormattedMessage.FromMarkupPermissive(state.Hazard), ZenResearchUi.Warning);
        var status = !state.Powered ? Loc.GetString("zen-crystal-ui-no-power") : state.Status;
        _status.Visible = !string.IsNullOrWhiteSpace(status) && (state.Connected || status != Loc.GetString("zen-lab-link-required"));
        _status.SetMessage(status, state.Powered ? ZenResearchUi.Ink : ZenResearchUi.Warning);
        _readings.SetMessage(!state.HasSample ? Loc.GetString("zen-crystal-ui-no-crystal") :
            thermal ? Loc.GetString("zen-lab-thermal-readings", ("temperature", state.SampleTemperature.ToString("F1")),
                ("instability", (int) state.Instability)) :
            Loc.GetString("zen-lab-ui-emitter-readings", ("dose", state.Dose.ToString("F1")),
                ("instability", (int) state.Instability)));
        _rate.SetMessage(Loc.GetString("zen-lab-fixed-rate-" + state.Exposure.ToString().ToLowerInvariant(),
            ("rate", state.Power.ToString("F1"))));
        _instability.Visible = state.HasSample;
        ZenResearchUi.SetInstability(_instability, state.Instability);
        var consumable = state.Exposure is ZenCrystalExposure.Cold or ZenCrystalExposure.Electricity;
        _resourceRow.Visible = consumable;
        _reserve.Visible = consumable && state.Consumable >= 0f;
        _reserve.Value = Math.Clamp(state.Consumable / Math.Max(1f, state.ConsumableCapacity), 0f, 1f);
        _resource.SetMessage(state.Consumable < 0f ? Loc.GetString("zen-lab-resource-missing") :
            Loc.GetString(state.Exposure == ZenCrystalExposure.Cold ? "zen-lab-coolant-left" : "zen-lab-capacitor-left",
                ("amount", (int) state.Consumable)), state.Consumable <= 0f ? ZenResearchUi.Warning : ZenResearchUi.Ink);
        _toggle.Text = Loc.GetString(state.Active ? "zen-crystal-ui-stop" : "zen-lab-ui-start-apparatus");
        _toggle.Disabled = !state.Powered || (!state.Active && (!state.Connected || !state.HasSample));
    }
}
