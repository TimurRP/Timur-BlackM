using System.Globalization;
using Content.Client._BlackM.NeedsHud;
using Content.Client.GameTicking;
using Content.Client.Resources;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._BlackM.Elevator;
using Content.Shared._BlackM.ShiftHud;
using Content.Shared._BlackM.ZenIntervention;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.ShiftHud;

public sealed partial class ShiftInfoHud : UIWidget
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IResourceCache _cache = default!;

    private const float Inset = 10f;
    private const float HudWidth = 320f;
    private const float HudHeight = 40f;
    private const int ShiftStartMinutes = 9 * 60;
    private const int MinutesPerStep = 10;
    private const string FontPath = "/Fonts/_BlackM/Bubble/Grand9KPixelCyrillic.ttf";

    private readonly BoxContainer _evacuation;
    private readonly Label _evacuationCountdown;
    private readonly Label _clock;
    private readonly Label _location;
    private float _untilRefresh;
    private EntityUid? _evacuationState;
    private int? _lastEvacuationSeconds;

    public ShiftInfoHud()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 0;
        MouseFilter = MouseFilterMode.Ignore;

        _evacuation = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 0,
            MouseFilter = MouseFilterMode.Ignore,
            Margin = new Thickness(0, 0, 0, 4),
            Visible = false,
        };
        var evacuationColor = Color.FromHex("#8FD9F5");
        var evacuationTitle = CreateLabel(13, evacuationColor);
        evacuationTitle.Text = Loc.GetString("ams-hud-countdown-title");
        _evacuationCountdown = CreateLabel(13, evacuationColor);
        _evacuation.AddChild(evacuationTitle);
        _evacuation.AddChild(_evacuationCountdown);
        _clock = CreateLabel(13, Color.FromHex("#FFA000"));
        _location = CreateLabel(12, Color.FromHex("#C2C8C4"));
        AddChild(_evacuation);
        AddChild(_clock);
        AddChild(_location);
    }

    private Label CreateLabel(int size, Color color)
    {
        return new Label
        {
            Align = Label.AlignMode.Right,
            ClipText = true,
            FontOverride = _cache.GetFont(FontPath, size),
            FontColorOverride = color,
            FontColorShadowOverride = Color.Black,
            ShadowOffsetXOverride = 1,
            ShadowOffsetYOverride = 1,
            MouseFilter = MouseFilterMode.Ignore,
        };
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _untilRefresh -= args.DeltaSeconds;
        if (_untilRefresh <= 0f)
        {
            _untilRefresh = 0.25f;
            RefreshText();
        }

        if (Parent is not LayoutContainer parent || _ui.ActiveScreen is not { } screen)
            return;

        var right = MathF.Max(0f, parent.Width - Inset);
        var left = MathF.Max(Inset, right - HudWidth);
        var bottom = parent.Height - Inset;
        var vitals = screen.GetWidget<VitalsHud>();
        if (vitals?.NeedsBounds is { } needs)
        {
            var needsTop = needs.Top - parent.GlobalPosition.Y;
            bottom = needsTop + (needs.Height + HudHeight) / 2f;
        }
        else
        {
            bottom = KeepAbove(vitals, parent, left, right, bottom);
        }

        bottom = KeepAbove(screen.GetWidget<HotbarGui>(), parent, left, right, bottom);
        var height = HudHeight + (_evacuation.Visible ? _evacuation.DesiredSize.Y : 0f);
        if (screen is SeparatedChatGameScreen)
        {
            if (vitals?.ShelfTopPixels is { } shelf)
                bottom = MathF.Min(bottom, (shelf - parent.GlobalPixelPosition.Y) / UIScale - Inset);

            if (screen.GetWidget<AlertsUI>() is { VisibleInTree: true, Width: > 0f, Height: > 0f } alerts)
            {
                var pos = alerts.GlobalPosition - parent.GlobalPosition;
                if (pos.X < right && pos.X + alerts.Width > left &&
                    pos.Y < bottom && pos.Y + alerts.Height > bottom - height)
                    bottom = MathF.Max(height, pos.Y - Inset);
            }
        }

        LayoutContainer.SetMarginLeft(this, left);
        LayoutContainer.SetMarginRight(this, right);
        LayoutContainer.SetMarginTop(this, bottom - height);
        LayoutContainer.SetMarginBottom(this, bottom);
    }

    private void RefreshText()
    {
        var ticker = _entities.System<ClientGameTicker>();
        var elapsed = ticker.IsGameStarted ? _timing.CurTime - ticker.RoundStartTimeSpan : TimeSpan.Zero;
        var steps = Math.Max(0L, elapsed.Ticks / TimeSpan.TicksPerMinute);
        var minutes = (ShiftStartMinutes + steps * MinutesPerStep) % (24 * 60);
        var time = TimeSpan.FromMinutes(minutes).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        if (_clock.Text != time)
            _clock.Text = time;

        var location = _player.LocalEntity is { } uid &&
            _entities.TryGetComponent<ShiftLocationComponent>(uid, out var component)
            ? component.Location
            : string.Empty;
        if (_location.Text != location)
            _location.Text = location;

        RefreshEvacuation();
    }

    private void RefreshEvacuation()
    {
        var seconds = GetEvacuationSeconds();
        _evacuation.Visible = seconds.HasValue;
        if (_lastEvacuationSeconds == seconds)
            return;

        _lastEvacuationSeconds = seconds;
        _evacuationCountdown.Text = seconds is { } time
            ? Loc.GetString("ams-hud-countdown", ("seconds", time))
            : string.Empty;
    }

    private int? GetEvacuationSeconds()
    {
        if (_player.LocalEntity is not { } player || _entities.HasComponent<EvacuationObserverComponent>(player))
            return null;

        if (_evacuationState is not { } uid || !_entities.TryGetComponent<ZenInterventionComponent>(uid, out var state))
        {
            var query = _entities.EntityQueryEnumerator<ZenInterventionComponent>();
            if (!query.MoveNext(out var found, out state))
                return null;

            _evacuationState = found;
        }

        return state.AmsPowerAt is { } powerAt
            ? Math.Max(0, (int) Math.Ceiling((powerAt - _timing.CurTime).TotalSeconds))
            : null;
    }

    private static float KeepAbove(Control? obstacle, Control parent, float left, float right, float bottom)
    {
        if (obstacle is not { VisibleInTree: true, Width: > 0f, Height: > 0f })
            return bottom;

        var position = obstacle.GlobalPosition - parent.GlobalPosition;
        return position.X < right && position.X + obstacle.Width > left
            ? MathF.Min(bottom, position.Y - Inset)
            : bottom;
    }
}
