using System.Globalization;
using Content.Client._BlackM.NeedsHud;
using Content.Client.GameTicking;
using Content.Client.Resources;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._BlackM.ShiftHud;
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

    private readonly Label _clock;
    private readonly Label _location;
    private float _untilRefresh;

    public ShiftInfoHud()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 0;
        MouseFilter = MouseFilterMode.Ignore;

        _clock = CreateLabel(13, Color.FromHex("#FFA000"));
        _location = CreateLabel(12, Color.FromHex("#C2C8C4"));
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
        LayoutContainer.SetMarginLeft(this, left);
        LayoutContainer.SetMarginRight(this, right);
        LayoutContainer.SetMarginTop(this, bottom - HudHeight);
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
