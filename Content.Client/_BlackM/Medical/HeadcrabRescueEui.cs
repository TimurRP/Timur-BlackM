using Content.Client.Eui;
using Content.Client.Stylesheets;
using Content.Shared._BlackM.Medical;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Medical;

[UsedImplicitly]
public sealed class HeadcrabRescueEui : BaseEui
{
    private readonly PanelContainer _banner;
    private readonly Label _title = new() { StyleClasses = { StyleClass.LabelHeading } };
    private readonly RichTextLabel _description = new() { HorizontalExpand = true, MouseFilter = Control.MouseFilterMode.Ignore };
    private readonly RichTextLabel _warning = new() { HorizontalExpand = true, MouseFilter = Control.MouseFilterMode.Ignore, Visible = false };
    private readonly BoxContainer _choices = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Visible = false };
    private readonly Button _action = new() { HorizontalExpand = true, MinHeight = 27 };
    private readonly Button _stay = new() { HorizontalExpand = true, MinHeight = 27 };
    private readonly Button _decline = new() { HorizontalExpand = true, MinHeight = 27 };
    private HeadcrabRescuePhase? _phase;
    private bool _requested;
    private bool _dismissed;

    public HeadcrabRescueEui()
    {
        _banner = new RescueBanner
        {
            Name = "HeadcrabRescueBanner",
            StyleClasses = { StyleClass.PanelDark },
            MouseFilter = Control.MouseFilterMode.Ignore,
            Visible = false,
        };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(12, 8),
            SeparationOverride = 5,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        _title.MouseFilter = Control.MouseFilterMode.Ignore;
        _stay.Text = Loc.GetString("rescue-ui-stay");
        _decline.Text = Loc.GetString("rescue-ui-confirm-decline");
        _choices.MouseFilter = Control.MouseFilterMode.Ignore;
        _choices.AddChild(_stay);
        _choices.AddChild(_decline);
        SetText(_warning, Loc.GetString("rescue-ui-confirm-warning"));
        body.AddChild(_title);
        body.AddChild(_description);
        body.AddChild(_warning);
        body.AddChild(_choices);
        body.AddChild(_action);
        _banner.AddChild(body);
        _action.OnPressed += _ => BeginExit();
        _stay.OnPressed += _ => ShowConfirmation(false);
        _decline.OnPressed += _ =>
        {
            if (!IsPending() || _requested)
                return;

            _requested = true;
            ShowConfirmation(false);
            _action.Disabled = true;
            SendMessage(new HeadcrabRescueDeclineMessage());
        };
    }

    public override void Opened()
    {
        var ui = IoCManager.Resolve<IUserInterfaceManager>();
        ui.PopupRoot.AddChild(_banner);
        LayoutContainer.SetAnchorPreset(_banner, LayoutContainer.LayoutPreset.CenterTop);
        LayoutContainer.SetMarginLeft(_banner, -210f);
        LayoutContainer.SetMarginRight(_banner, 210f);
        LayoutContainer.SetMarginTop(_banner, 76f);
        LayoutContainer.SetMarginBottom(_banner, 76f);
        LayoutContainer.SetGrowHorizontal(_banner, LayoutContainer.GrowDirection.Constrain);
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not HeadcrabRescueEuiState rescue)
            return;

        var changed = _phase != rescue.Phase;
        if (changed)
        {
            _dismissed = false;
        }

        _requested = false;
        _phase = rescue.Phase;
        _banner.Visible = !_dismissed && rescue.Phase != HeadcrabRescuePhase.Rescued;
        if (!_banner.Visible)
            return;

        _title.Text = Loc.GetString(IsPending() ? "rescue-ui-title-waiting" : "rescue-ui-title-lost");
        var key = rescue.Phase switch
        {
            HeadcrabRescuePhase.PendingAttached => "rescue-ui-attached",
            HeadcrabRescuePhase.PendingDead => "rescue-ui-dead",
            HeadcrabRescuePhase.PendingRevive => "rescue-ui-revive",
            HeadcrabRescuePhase.Declined => "rescue-ui-declined",
            _ => "rescue-ui-lost",
        };
        var text = Loc.GetString(key);
        if (!string.IsNullOrEmpty(rescue.Reason) && Loc.TryGetString(rescue.Reason, out var reason))
            text += "\n" + reason;
        SetText(_description, text);
        _action.Text = Loc.GetString(IsPending() ? "rescue-ui-decline" : "rescue-ui-ghost");
        _action.Disabled = _requested;
        if (changed || !IsPending())
            ShowConfirmation(false);
    }

    public override void Closed()
    {
        _banner.Dispose();
        base.Closed();
    }

    private bool IsPending() =>
        _phase is HeadcrabRescuePhase.PendingAttached or HeadcrabRescuePhase.PendingDead or HeadcrabRescuePhase.PendingRevive;

    private void BeginExit()
    {
        if (_requested)
            return;

        if (IsPending())
            ShowConfirmation(true);
        else
        {
            _dismissed = true;
            _banner.Visible = false;
        }
    }

    private void ShowConfirmation(bool visible)
    {
        _warning.Visible = visible;
        _choices.Visible = visible;
        _action.Visible = !visible;
    }

    private sealed class RescueBanner : PanelContainer
    {
        private float _halfWidth = 210f;

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);
            if (Parent is not { Width: > 0f } parent)
                return;

            var next = Math.Min(210f, Math.Max(1f, (parent.Width - 24f) / 2f));
            if (Math.Abs(next - _halfWidth) < 0.5f)
                return;

            _halfWidth = next;
            LayoutContainer.SetMarginLeft(this, -next);
            LayoutContainer.SetMarginRight(this, next);
        }
    }

    private static void SetText(RichTextLabel label, string text, Color? color = null)
    {
        var message = new FormattedMessage();
        message.AddText(text);
        label.SetMessage(message, color);
    }
}
