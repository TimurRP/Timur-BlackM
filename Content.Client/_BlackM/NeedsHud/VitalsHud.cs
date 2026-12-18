using System.Numerics;
using System.Text;
using Content.Shared.Damage.Systems;
using Content.Client.Alerts;
using Content.Client.Damage.Systems;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Shared.Alert;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.NeedsHud;

public sealed partial class VitalsHud : UIWidget
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IResourceCache _cache = default!;

    private const string SpritePath = "/Textures/_BlackM/Interface/vitals_hud.rsi";

    private static readonly AlertKey HealthCategory = AlertKey.ForCategory("Health");
    private static readonly AlertKey StaminaCategory = AlertKey.ForCategory("Stamina");

    private const float PreferredScale = 1.25f;
    private const float CompactViewportWidth = 1440f;
    private const float VitalMeterGap = 12f;
    private const float NeedsMeterGap = 8f;
    private const float SlotGapPixels = 10f;
    private const float BottomOffsetPixels = 10f;

    private const float BlockHeight = 32f;
    private const float DigitWidth = 20f;

    private static readonly Color HudOrange = Color.FromHex("#FFA000");
    private static readonly Color PainRed = Color.FromHex("#FA0000");

    private readonly HealthBlock _health;
    private readonly StaminaBlock _stamina;
    private readonly BoxContainer _needsMeters;
    private readonly BoxContainer _vitalMeters;
    private readonly Control _groupSpace;
    private float _untilRefresh;
    private (UIBox2 Bounds, float Scale) _vitalLayout;
    private (UIBox2 Bounds, float Scale) _needsLayout;

    internal float? ShelfTopPixels { get; private set; }

    internal UIBox2? NeedsBounds => _needsMeters.VisibleInTree &&
        _needsMeters.Width > 0f && _needsMeters.Height > 0f
        ? UIBox2.FromDimensions(_needsMeters.GlobalPosition, _needsMeters.Size)
        : null;

    public VitalsHud()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 0;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;

        var sprites = new HudSprites(_cache);
        _health = new HealthBlock(sprites);
        _stamina = new StaminaBlock(sprites);
        _food = new NeedBlock(sprites, "blackm-needs-food",
            _cache.GetResource<RSIResource>("/Textures/Interface/Alerts/hunger.rsi").RSI["peckish"].Frame0,
            new UIBox2(0f, 9f, 32f, 32f));
        _water = new NeedBlock(sprites, "blackm-needs-water",
            _cache.GetResource<RSIResource>("/Textures/Interface/Alerts/thirst.rsi").RSI["thirsty"].Frame0,
            new UIBox2(8f, 5f, 24f, 28f));
        _needsMeters = CreateGroup(_food, _water);
        _vitalMeters = CreateGroup(_health, _stamina);
        _groupSpace = new Control { HorizontalExpand = true, MouseFilter = MouseFilterMode.Ignore };
        AddChild(_vitalMeters);
        AddChild(_groupSpace);
        AddChild(_needsMeters);
    }

    private static BoxContainer CreateGroup(HudBlock first, HudBlock second)
    {
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            VerticalAlignment = VAlignment.Bottom,
            MouseFilter = MouseFilterMode.Ignore,
            Children = { first, second },
        };
    }

    private static bool IsHealthAlert(string id)
    {
        return id is "HumanHealth" or "HumanCrit" or "HumanDead" or "BorgHealth" or "BorgCrit" or "BorgDead";
    }

    public IReadOnlyDictionary<AlertKey, AlertState> FilterAlerts(IReadOnlyDictionary<AlertKey, AlertState> alerts)
    {
        if (_player.LocalEntity is not { Valid: true } uid || _entities.Deleted(uid))
            return alerts;

        var satiation = _entities.System<SatiationSystem>();
        var food = satiation.TryGetNeedsHudValues(uid, SatiationSystem.Hunger, out _, out _, out _, out _);
        var water = satiation.TryGetNeedsHudValues(uid, SatiationSystem.Thirst, out _, out _, out _, out _);
        Dictionary<AlertKey, AlertState>? filtered = null;
        foreach (var (key, state) in alerts)
        {
            var id = state.Type.Id;
            if (!IsHealthAlert(id) && id != "Stamina" &&
                !(food && id is "Peckish" or "Starving") &&
                !(water && id is "Thirsty" or "Parched"))
                continue;

            filtered ??= new Dictionary<AlertKey, AlertState>(alerts);
            filtered.Remove(key);
        }

        return filtered ?? alerts;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _health.Tick(args.DeltaSeconds);
        _stamina.Tick(args.DeltaSeconds);
        _food.Tick(args.DeltaSeconds);
        _water.Tick(args.DeltaSeconds);

        _untilRefresh -= args.DeltaSeconds;
        if (_untilRefresh <= 0)
        {
            _untilRefresh = 0.1f;
            RefreshVitals();
            RefreshNeeds();
        }

        LayoutNextToHotbar();
    }

    private void RefreshVitals()
    {
        var alerts = _entities.System<ClientAlertsSystem>();
        if (_player.LocalEntity is not { Valid: true } uid || alerts.ActiveAlerts is not { } active)
        {
            _health.Visible = false;
            _stamina.Visible = false;
            return;
        }

        _health.Visible = active.TryGetValue(HealthCategory, out var health) && IsHealthAlert(health.Type.Id);
        var dead = _health.Visible && health.Type.Id is "HumanDead" or "BorgDead";
        if (_health.Visible)
        {
            var critical = health.Type.Id is "HumanCrit" or "BorgCrit";
            var value = dead || critical ? 0f : GetHealth(uid, alerts, health);
            _health.SetValue(ToPercent(value));
        }

        if (dead || !active.TryGetValue(StaminaCategory, out var stamina) || stamina.Type.Id != "Stamina")
        {
            _stamina.Visible = false;
            return;
        }

        _stamina.Visible = true;
        _stamina.SetValue(ToPercent(GetStamina(uid, alerts, stamina)));
    }

    private void LayoutNextToHotbar()
    {
        var screen = _ui.ActiveScreen;
        var hotbar = screen?.GetWidget<HotbarGui>();
        var strip = hotbar?.Parent as SplitHotbarStrip;
        if ((!_health.Visible && !_stamina.Visible && !_food.Visible && !_water.Visible) ||
            Parent is not LayoutContainer parent ||
            screen == null || hotbar == null ||
            hotbar.HandContainer.Parent is not { Width: > 0f, Height: > 0f } row)
        {
            strip?.ReserveSides(SplitHotbarStrip.EdgeInset, SplitHotbarStrip.EdgeInset);
            ShelfTopPixels = null;
            _vitalMeters.Visible = false;
            _needsMeters.Visible = false;
            _groupSpace.Visible = false;
            return;
        }

        var origin = parent.GlobalPosition;
        var bottom = strip == null ? parent.Height - BottomOffsetPixels / UIScale
            : Math.Clamp(row.GlobalPosition.Y + row.Height - origin.Y, 0f, parent.Height);
        var leftEdge = 0f;
        if (screen.GetWidget<InventoryGui>() is { Visible: true, Width: > 0f, Height: > 0f } inventory)
        {
            leftEdge = GetInventoryEdge(inventory, origin, bottom);
        }

        var rowTop = row.GlobalPosition.Y - origin.Y;
        var hotbarLeft = row.GlobalPosition.X - origin.X;
        var vitalWidth = (_health.Visible ? _health.NativeWidth : 0f) +
                         (_stamina.Visible ? _stamina.NativeWidth : 0f);
        var needsWidth = (_food.Visible ? _food.NativeWidth : 0f) +
                         (_water.Visible ? _water.NativeWidth : 0f);
        var maxVitalWidth = (_health.Visible ? _health.MaxNativeWidth : 0f) +
                            (_stamina.Visible ? _stamina.MaxNativeWidth : 0f);
        var maxNeedsWidth = (_food.Visible ? _food.MaxNativeWidth : 0f) +
                            (_water.Visible ? _water.MaxNativeWidth : 0f);
        var vitalGap = _health.Visible && _stamina.Visible ? VitalMeterGap : 0f;
        var needsGap = _food.Visible && _water.Visible ? NeedsMeterGap : 0f;
        if (hotbar.SingleStorageContainer.ChildCount > 0 || hotbar.LeftStorageContainer.ChildCount > 0 ||
            hotbar.RightStorageContainer.ChildCount > 0)
            rowTop = MathF.Min(rowTop, hotbar.GlobalPosition.Y - origin.Y);

        (UIBox2 Bounds, float Scale) vitalLayout, needsLayout;
        if (strip != null)
        {
            var layoutViewport = new Vector2(parent.Width, bottom + BottomOffsetPixels / UIScale);
            var naturalSlotWidth = MathF.Max(row.DesiredSize.X, hotbar.DesiredSize.X);
            var (vital, needs, stripLeft, stripRight) = PlaceSplitMeters(layoutViewport, UIScale, leftEdge,
                naturalSlotWidth, vitalWidth, maxVitalWidth, vitalGap, needsWidth, maxNeedsWidth, needsGap);
            strip.ReserveSides(stripLeft, parent.Width - stripRight);
            vitalLayout = vital;
            needsLayout = needs;
            ShelfTopPixels = null;
        }
        else
        {
            var (vital, needs, shelf) = PlaceMeters(parent.Size, UIScale, leftEdge, hotbarLeft,
                hotbarLeft + row.Width, rowTop, vitalWidth, maxVitalWidth, vitalGap, needsWidth, maxNeedsWidth, needsGap);
            vitalLayout = vital;
            needsLayout = needs;
            ShelfTopPixels = shelf ? parent.GlobalPixelPosition.Y +
                (vitalWidth > 0f ? vitalLayout : needsLayout).Bounds.Top * UIScale : null;
        }

        _vitalMeters.Visible = vitalLayout.Scale > 0f;
        _needsMeters.Visible = needsLayout.Scale > 0f;
        _groupSpace.Visible = _vitalMeters.Visible && _needsMeters.Visible;
        if ((!_vitalMeters.Visible && !_needsMeters.Visible) ||
            (vitalLayout == _vitalLayout && needsLayout == _needsLayout))
            return;

        _vitalLayout = vitalLayout;
        _needsLayout = needsLayout;
        _health.SetScale(vitalLayout.Scale);
        _stamina.SetScale(vitalLayout.Scale);
        _food.SetScale(needsLayout.Scale);
        _water.SetScale(needsLayout.Scale);
        _vitalMeters.SeparationOverride = (int) (vitalGap * vitalLayout.Scale);
        _needsMeters.SeparationOverride = (int) (needsGap * needsLayout.Scale);

        var bounds = _vitalMeters.Visible ? vitalLayout.Bounds : needsLayout.Bounds;
        if (_groupSpace.Visible)
        {
            bounds = new UIBox2(bounds.Left, MathF.Min(bounds.Top, needsLayout.Bounds.Top),
                needsLayout.Bounds.Right, bounds.Bottom);
        }

        LayoutContainer.SetMarginLeft(this, bounds.Left);
        LayoutContainer.SetMarginTop(this, bounds.Top);
        LayoutContainer.SetMarginRight(this, bounds.Right);
        LayoutContainer.SetMarginBottom(this, bounds.Bottom);
    }


    internal static ((UIBox2 Bounds, float Scale) Vitals, (UIBox2 Bounds, float Scale) Needs, bool Shelf)
        PlaceMeters(Vector2 viewport, float uiScale, float leftEdge, float rowLeft, float rowRight, float shelfBottom,
            float vitalWidth, float maxVitalWidth, float vitalGap, float needsWidth, float maxNeedsWidth, float needsGap)
    {
        var vital = CalculateLayout(viewport, uiScale, leftEdge, rowLeft, vitalWidth, maxVitalWidth, vitalGap, true);
        var needs = CalculateLayout(viewport, uiScale, rowRight, viewport.X, needsWidth, maxNeedsWidth, needsGap, false);
        const float minUnitPixels = 0.72f;
        if ((vitalWidth == 0f || vital.Scale * uiScale >= minUnitPixels) &&
            (needsWidth == 0f || needs.Scale * uiScale >= minUnitPixels))
            return (vital, needs, false);

        var padding = SlotGapPixels / uiScale;
        var middleGap = vitalWidth > 0f && needsWidth > 0f ? padding * 2f : 0f;
        var maxWidth = maxVitalWidth + vitalGap + maxNeedsWidth + needsGap;
        var bottom = Math.Clamp(shelfBottom - padding, 0f, viewport.Y);
        var scale = MathF.Max(0f, MathF.Min(MathF.Min((viewport.X - 2f * padding - middleGap) / maxWidth,
            bottom / BlockHeight), MathF.Min(PreferredScale, 1.25f / uiScale)));
        var height = BlockHeight * scale;
        var leftWidth = vitalWidth * scale + (int) (vitalGap * scale);
        var rightWidth = needsWidth * scale + (int) (needsGap * scale);
        var x = (viewport.X - leftWidth - rightWidth - middleGap) * 0.5f;
        var y = bottom - height;
        vital = vitalWidth > 0f ? (UIBox2.FromDimensions(x, y, leftWidth, height), scale) : default;
        needs = needsWidth > 0f ? (UIBox2.FromDimensions(x + leftWidth + middleGap, y, rightWidth, height), scale) : default;
        return (vital, needs, true);
    }


    internal static ((UIBox2 Bounds, float Scale) Vitals, (UIBox2 Bounds, float Scale) Needs,
        float StripLeft, float StripRight) PlaceSplitMeters(Vector2 viewport, float uiScale, float inventoryRight,
            float naturalSlotWidth, float vitalWidth, float maxVitalWidth, float vitalGap, float needsWidth,
            float maxNeedsWidth, float needsGap)
    {
        const float minimumUnitPixels = 0.72f;
        var inset = MathF.Min(SplitHotbarStrip.EdgeInset, viewport.X * 0.5f);
        var centeredLeft = (viewport.X - naturalSlotWidth) * 0.5f;
        var centeredRight = viewport.X - centeredLeft;
        var vital = CalculateLayout(viewport, uiScale, inventoryRight, centeredLeft, vitalWidth,
            maxVitalWidth, vitalGap, true);
        var needs = CalculateLayout(viewport, uiScale, centeredRight, viewport.X, needsWidth,
            maxNeedsWidth, needsGap, false);
        if (centeredLeft >= inset &&
            (vitalWidth <= 0f || vital.Scale * uiScale >= minimumUnitPixels) &&
            (needsWidth <= 0f || needs.Scale * uiScale >= minimumUnitPixels))
            return (vital, needs, inset, viewport.X - inset);

        var inventoryEdge = Math.Clamp(inventoryRight, inset, viewport.X - inset);
        var budget = viewport.X - inset - inventoryEdge;
        var minStripWidth = MathF.Min(64f, budget / 3f);
        var vitalUnits = vitalWidth > 0f ? maxVitalWidth + vitalGap : 0f;
        var needsUnits = needsWidth > 0f ? maxNeedsWidth + needsGap : 0f;
        var units = vitalUnits + needsUnits;
        var groups = (vitalUnits > 0f ? 1 : 0) + (needsUnits > 0f ? 1 : 0);
        if (groups == 0)
            return (vital, needs, inset, viewport.X - inset);

        var meterBudget = budget - minStripWidth;
        var gap = MathF.Min(SlotGapPixels / uiScale, meterBudget / (4f * groups));
        var unit = MathF.Min(1.05f / uiScale, (meterBudget - 2f * gap * groups) / units);
        var left = inventoryEdge + (vitalUnits > 0f ? unit * vitalUnits + 2f * gap : 0f);
        var right = viewport.X - inset - (needsUnits > 0f ? unit * needsUnits + 2f * gap : 0f);
        var visibleWidth = MathF.Min(naturalSlotWidth, right - left);
        var visibleLeft = (left + right - visibleWidth) * 0.5f;
        vital = CalculateLayout(viewport, uiScale, inventoryEdge, visibleLeft, vitalWidth,
            maxVitalWidth, vitalGap, true, gap);
        needs = CalculateLayout(viewport, uiScale, visibleLeft + visibleWidth, viewport.X - inset,
            needsWidth, maxNeedsWidth, needsGap, false, gap);
        return (vital, needs, left, right);
    }

    private static float GetInventoryEdge(InventoryGui inventory, Vector2 origin, float bottom)
    {
        var inventoryPos = inventory.GlobalPosition - origin;
        var edge = inventoryPos.X + inventory.Width;
        if (!inventory.InventoryHotbar.VisibleInTree)
            return edge;

        float? lastSlotEdge = null;
        var top = bottom - BlockHeight * PreferredScale;
        foreach (var slot in inventory.InventoryHotbar.Children)
        {
            if (!slot.VisibleInTree || slot.Width <= 0f)
                continue;

            var slotPos = slot.GlobalPosition - origin;
            if (slotPos.Y < bottom && slotPos.Y + slot.Height > top)
                lastSlotEdge = MathF.Max(lastSlotEdge ?? inventoryPos.X, slotPos.X + slot.Width);
        }

        return lastSlotEdge ?? edge;
    }

    private static (UIBox2 Bounds, float Scale) CalculateLayout(Vector2 viewport, float uiScale, float leftEdge,
        float rightEdge, float metersWidth, float maxMetersWidth, float spacing, bool alignRight,
        float? gapOverride = null)
    {
        if (metersWidth <= 0f)
            return default;

        var gap = gapOverride ?? SlotGapPixels / uiScale;
        var left = Math.Clamp(leftEdge + gap, 0f, viewport.X);
        var right = Math.Clamp(rightEdge - gap, left, viewport.X);
        var bottom = MathF.Max(0f, viewport.Y - BottomOffsetPixels / uiScale);
        var viewportFactor = Math.Clamp(viewport.X * uiScale / CompactViewportWidth, 0.7f, 1f);
        var scale = MathF.Min((right - left) / (maxMetersWidth + spacing), PreferredScale * viewportFactor);
        scale = MathF.Min(scale, bottom / BlockHeight);
        var width = metersWidth * scale + (int) (spacing * scale);
        var height = BlockHeight * scale;
        var x = alignRight ? right - width : left;
        var bounds = UIBox2.FromDimensions(x, bottom - height, width, height);
        return (bounds, scale);
    }

    private static int ToPercent(float fraction)
    {
        return Math.Clamp((int) MathF.Ceiling(fraction * 100f - 0.0001f), 0, 100);
    }

    private float GetHealth(EntityUid uid, ClientAlertsSystem alerts, AlertState alert)
    {
        var thresholds = _entities.System<MobThresholdSystem>();
        if (_entities.TryGetComponent(uid, out MobThresholdsComponent? limits) &&
            _entities.TryGetComponent(uid, out DamageableComponent? damageable) &&
            thresholds.TryGetIncapThreshold(uid, out var threshold, limits) && threshold.Value > 0)
        {
            var damage = _entities.System<DamageableSystem>().GetTotalDamage((uid, damageable));
            return Math.Clamp(1f - damage.Float() / threshold.Value.Float(), 0f, 1f);
        }

        return 1f - GetAlertFraction(alerts, alert);
    }

    private float GetStamina(EntityUid uid, ClientAlertsSystem alerts, AlertState alert)
    {
        if (_entities.TryGetComponent(uid, out StaminaComponent? stamina) && stamina.CritThreshold > 0f)
        {
            if (stamina.Critical)
                return 0f;

            var damage = _entities.System<StaminaSystem>().GetStaminaDamage(uid, stamina);
            return Math.Clamp(1f - damage / stamina.CritThreshold, 0f, 1f);
        }

        return GetAlertFraction(alerts, alert);
    }

    private static float GetAlertFraction(ClientAlertsSystem alerts, AlertState alert)
    {
        if (alert.Severity is not { } severity || !alerts.TryGet(alert.Type, out var prototype) ||
            prototype.MaxSeverity <= prototype.MinSeverity)
            return 0f;

        return Math.Clamp((float) (severity - prototype.MinSeverity) / (prototype.MaxSeverity - prototype.MinSeverity), 0f, 1f);
    }

    private sealed class HudSprites
    {
        private const int DigitHeight = 19;
        public readonly VectorFont NumberFont;
        public readonly float NumberScale;
        public readonly Texture Cross;
        public readonly Texture Stamina;

        public HudSprites(IResourceCache cache)
        {
            NumberFont = new VectorFont(cache.GetResource<FontResource>("/Fonts/_BlackM/Tektur-Bold.ttf"), 20);
            var height = NumberFont.GetCharMetrics(new Rune('0'), 1f)?.BearingY ?? DigitHeight;
            NumberScale = (float) DigitHeight / Math.Max(1, height);

            var rsi = cache.GetResource<RSIResource>(SpritePath).RSI;
            Cross = Get(rsi, "cross");
            Stamina = cache.GetResource<TextureResource>("/Textures/_BlackM/Interface/NeedsHud/stamina_bolt.png").Texture;
        }

        private static Texture Get(RSI rsi, string state)
        {
            return rsi.TryGetState(state, out var found) ? found.Frame0 : Texture.Transparent;
        }
    }

    private abstract class HudBlock : Control
    {
        private const float IdleAlpha = 0.26f;
        private const float ChangeAlpha = 0.56f;
        private const float FadeSeconds = 1.8f;

        protected readonly HudSprites Sprites;
        protected int Value = -1;
        private readonly float _numberX;
        private float _scale;
        private float _fade;
        public float NativeWidth => _numberX + DigitWidth * (Value >= 100 ? 3 : Value >= 10 ? 2 : 1);
        public float MaxNativeWidth => _numberX + DigitWidth * 3;

        protected HudBlock(HudSprites sprites, string tooltip, float numberX)
        {
            Sprites = sprites;
            _numberX = numberX;
            Visible = false;
            MouseFilter = MouseFilterMode.Pass;
            ToolTip = Loc.GetString(tooltip);
            VerticalAlignment = VAlignment.Bottom;
            SetScale(PreferredScale);
        }

        public void SetScale(float scale)
        {
            _scale = scale;
            MinSize = new Vector2(NativeWidth, BlockHeight) * scale;
        }

        public void SetValue(int value)
        {
            if (value == Value)
                return;

            Value = value;
            _fade = 1f;
        }

        public void Tick(float delta)
        {
            if (_fade > 0f)
                _fade = MathF.Max(0f, _fade - delta / FadeSeconds);
        }

        protected float Alpha => MathHelper.Lerp(IdleAlpha, ChangeAlpha, _fade);
        protected float Unit => _scale * UIScale;

        protected void DrawSprite(DrawingHandleScreen handle, Texture texture, float x, Color color)
        {
            var unit = Unit;
            var left = MathF.Round(x * unit);
            handle.DrawTextureRect(texture, new UIBox2(left, 0f,
                left + MathF.Round(texture.Width * unit), MathF.Round(texture.Height * unit)), color);
        }

        protected void DrawNumber(DrawingHandleScreen handle, Color color)
        {
            var value = Math.Max(Value, 0);
            var unit = Unit;
            var scale = MathF.Floor(unit * Sprites.NumberScale * 16f) / 16f;
            if (scale <= 0f)
                return;

            var font = Sprites.NumberFont;
            var ink = color.WithAlpha(MathF.Min(1f, color.A + 0.2f));
            var shadow = Color.Black.WithAlpha(ink.A * 0.65f);
            var offset = new Vector2(0f, MathF.Max(1f, MathF.Round(unit)));
            var x = _numberX + DigitWidth * 0.5f;
            for (var divisor = value >= 100 ? 100 : value >= 10 ? 10 : 1; divisor > 0; divisor /= 10, x += DigitWidth)
            {
                var digit = new Rune('0' + value / divisor % 10);
                if (!font.TryGetCharMetrics(digit, scale, out var metrics))
                    continue;

                var baseline = new Vector2(
                    MathF.Round(x * unit - metrics.Width * 0.5f) - metrics.BearingX,
                    MathF.Round((BlockHeight * unit + metrics.BearingY) * 0.5f));
                font.DrawChar(handle, digit, baseline + offset, scale, shadow);
                font.DrawChar(handle, digit, baseline, scale, ink);
            }
        }
    }

    private sealed class HealthBlock : HudBlock
    {
        private const float NumberX = 22f;

        public HealthBlock(HudSprites sprites)
            : base(sprites, "blackm-vitals-health-tooltip", NumberX)
        {
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var value = Math.Max(Value, 0);
            var alpha = value <= 15 ? MathF.Max(Alpha, 0.62f) : Alpha;
            var color = (value > 25 ? HudOrange : PainRed).WithAlpha(alpha);

            DrawSprite(handle, Sprites.Cross, 0f, color);
            DrawNumber(handle, color);
        }
    }

    private sealed class StaminaBlock : HudBlock
    {
        private const float IconWidth = 24f;
        private const float IconScale = 0.875f;

        public StaminaBlock(HudSprites sprites)
            : base(sprites, "blackm-vitals-stamina-tooltip", IconWidth)
        {
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var alpha = Alpha;
            var color = HudOrange.WithAlpha(alpha);

            var icon = Sprites.Stamina;
            var unit = Unit;
            var width = IconWidth * IconScale;
            var height = BlockHeight * IconScale;
            var left = (IconWidth - width) / 2f;
            var top = (BlockHeight - height) / 2f;
            var bounds = new UIBox2(MathF.Round(left * unit), MathF.Round(top * unit),
                MathF.Round((left + width) * unit), MathF.Round((top + height) * unit));
            handle.DrawTextureRect(icon, bounds, HudOrange.WithAlpha(alpha * 0.3f));

            var fraction = Math.Clamp(Value / 100f, 0f, 1f);
            var filledHeight = MathF.Round(bounds.Height * fraction);
            if (filledHeight > 0f)
            {
                var fillTop = bounds.Bottom - filledHeight;
                var cut = icon.Height * (1f - filledHeight / bounds.Height);
                handle.DrawTextureRectRegion(icon, new UIBox2(bounds.Left, fillTop, bounds.Right, bounds.Bottom),
                    new UIBox2(0f, cut, icon.Width, icon.Height), color);
            }

            DrawNumber(handle, color);
        }
    }

}
