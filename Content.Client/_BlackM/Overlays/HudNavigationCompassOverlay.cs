using System.Numerics;
using Content.Client._BlackM.EngineeringBreakdown;
using Content.Client._BlackM.NeedsHud;
using Content.Client._BlackM.ZenRift;
using Content.Client.Resources;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._BlackM.Overlays;

internal readonly record struct CompassTarget(Vector2 Position, float DistanceSquared, Color Color, string Caption);

internal sealed partial class HudNavigationCompassOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private const string FontPath = "/Fonts/_BlackM/Bubble/Grand9KPixelCyrillic.ttf";
    private const int MaxMarkers = 4;
    private const float RowHeight = 40f;
    private const float RowGap = 4f;
    private static readonly string[] Cardinals = { "N", "E", "S", "W" };
    private static readonly Color TickColor = Color.FromHex("#C2C8C4");

    private readonly Action<MapCoordinates, List<CompassTarget>> _collectOrders;
    private readonly SharedTransformSystem _transform;
    private readonly RepairNavigatorSystem _repairs;
    private readonly ZenRiftNavigatorSystem _rifts;
    private readonly Font _font;
    private readonly List<CompassTarget> _orderTargets = new();
    private readonly List<CompassTarget> _repairTargets = new();
    private readonly List<CompassTarget> _riftTargets = new();

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public HudNavigationCompassOverlay(Action<MapCoordinates, List<CompassTarget>> collectOrders)
    {
        IoCManager.InjectDependencies(this);
        _collectOrders = collectOrders;
        _transform = _entities.System<SharedTransformSystem>();
        _repairs = _entities.System<RepairNavigatorSystem>();
        _rifts = _entities.System<ZenRiftNavigatorSystem>();
        _font = _cache.GetFont(FontPath, 10);
        ZIndex = 5;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } local || !_entities.EntityExists(local) ||
            _ui.ActiveScreen is not { } screen ||
            screen.GetWidget<MainViewport>()?.Viewport is not { } viewport ||
            !ReferenceEquals(viewport, args.ViewportControl) ||
            screen.GetWidget<HotbarGui>() is not { VisibleInTree: true } hotbar ||
            hotbar.HandContainer.Parent is not { VisibleInTree: true, Width: > 0f, Height: > 0f } slotRow)
            return;

        var map = _transform.GetMapCoordinates(local);
        if (args.MapId != map.MapId)
            return;

        _orderTargets.Clear();
        _collectOrders(map, _orderTargets);
        _repairTargets.Clear();
        if (_repairs.TryGetMarkers(local, out var repairMarkers))
        {
            foreach (var marker in repairMarkers)
                AddNavigationTarget(_repairTargets, map, marker.Map, marker.Position, marker.Color,
                    "engineering-repair-compass-distance");
        }

        _riftTargets.Clear();
        if (_rifts.TryGetMarkers(local, out var riftMarkers))
        {
            foreach (var marker in riftMarkers)
                AddNavigationTarget(_riftTargets, map, marker.Map, marker.Position, marker.Color,
                    "zen-rift-compass-distance");
        }

        var rowCount = (_orderTargets.Count > 0 ? 1 : 0) + (_repairTargets.Count > 0 ? 1 : 0) +
            (_riftTargets.Count > 0 ? 1 : 0);
        if (rowCount == 0)
            return;

        var topOfSlots = (float) slotRow.GlobalPixelPosition.Y;
        if (hotbar.SingleStorageContainer.ChildCount > 0 || hotbar.LeftStorageContainer.ChildCount > 0 ||
            hotbar.RightStorageContainer.ChildCount > 0)
            topOfSlots = MathF.Min(topOfSlots, hotbar.GlobalPixelPosition.Y);

        if (screen.GetWidget<VitalsHud>()?.ShelfTopPixels is { } shelf)
            topOfSlots = MathF.Min(topOfSlots, shelf);

        var slotCenter = hotbar.Parent is SplitHotbarStrip { Width: > 0f } strip && slotRow.Width > strip.Width
            ? strip.GlobalPixelPosition.X + strip.PixelWidth / 2f
            : slotRow.GlobalPixelPosition.X + slotRow.PixelWidth / 2f;

        if (!TryGetLayout(args.ViewportBounds, slotCenter, topOfSlots, slotRow.UIScale, rowCount, out var layout))
            return;

        var projection = viewport.GetWorldToScreenMatrix();
        var north = Bearing(Vector2.TransformNormal(Vector2.UnitY, projection));
        var row = 0;
        if (_orderTargets.Count > 0)
            DrawRow(args.ScreenHandle, map.Position, north, projection, _orderTargets, layout.GetRow(row++), layout.Scale);
        if (_repairTargets.Count > 0)
            DrawRow(args.ScreenHandle, map.Position, north, projection, _repairTargets, layout.GetRow(row++), layout.Scale);
        if (_riftTargets.Count > 0)
            DrawRow(args.ScreenHandle, map.Position, north, projection, _riftTargets, layout.GetRow(row), layout.Scale);
    }

    private static void AddNavigationTarget(List<CompassTarget> targets, MapCoordinates player, MapId targetMap,
        Vector2 target, Color color, string captionKey)
    {
        if (targetMap != player.MapId)
            return;

        var distanceSquared = Vector2.DistanceSquared(player.Position, target);

        var meters = (int) MathF.Round(MathF.Sqrt(distanceSquared));
        targets.Add(new CompassTarget(target, distanceSquared, color,
            Loc.GetString(captionKey, ("meters", meters))));
    }

    internal static float Bearing(Vector2 screenDelta) =>
        screenDelta.LengthSquared() < 0.0001f ? 0f : MathF.Atan2(screenDelta.X, -screenDelta.Y);

    internal readonly record struct Layout(float Center, float Bottom, float Width, float Scale)
    {
        public UIBox2 GetRow(int index)
        {
            var bottom = Bottom - index * (RowHeight + RowGap) * Scale;
            return UIBox2.FromDimensions(Center - Width / 2f, bottom - RowHeight * Scale, Width, RowHeight * Scale);
        }
    }

    internal static bool TryGetLayout(UIBox2i bounds, float slotCenter, float topOfSlots, float uiScale,
        int rowCount, out Layout layout)
    {
        layout = default;
        if (rowCount <= 0)
            return false;

        var bottom = MathF.Min(topOfSlots - RowGap * uiScale, bounds.Bottom);
        var height = rowCount * RowHeight + (rowCount - 1) * RowGap;
        var scale = MathF.Min(uiScale, (bottom - bounds.Top) / height);
        var width = MathF.Min(296f * scale, bounds.Width - 12f * scale);
        if (scale < 0.5f || width < 48f * scale)
            return false;

        var center = Math.Clamp(slotCenter, bounds.Left + width / 2f, bounds.Right - width / 2f);
        layout = new Layout(center, bottom, width, scale);
        return true;
    }

    private void DrawRow(DrawingHandleScreen handle, Vector2 origin, float north, Matrix3x2 projection,
        List<CompassTarget> targets, UIBox2 bounds, float scale)
    {
        targets.Sort(static (a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));
        var center = (bounds.Left + bounds.Right) / 2f;
        var band = bounds.Width / 2f - 9f * scale;
        var tickY = bounds.Top + 12f * scale;
        for (var i = 0; i < 24; i++)
        {
            var bearing = MathF.IEEERemainder(north + i * MathF.Tau / 24f, MathF.Tau);
            var x = center + bearing / MathF.PI * band;
            var major = i % 6 == 0;
            if (major)
                DrawText(handle, Cardinals[i / 6], x, bounds.Top, scale, TickColor, bounds);
            handle.DrawRect(UIBox2.FromDimensions(x, tickY, MathF.Max(1f, scale),
                (major ? 5f : 2.5f) * scale), TickColor);
        }

        for (var i = Math.Min(targets.Count, MaxMarkers) - 1; i >= 0; i--)
        {
            var target = targets[i];
            var bearing = Bearing(Vector2.TransformNormal(target.Position - origin, projection));
            var x = center + bearing / MathF.PI * band;
            var half = (i == 0 ? 3.2f : 2f) * scale;
            handle.DrawRect(UIBox2.FromDimensions(x - half, tickY + 6f * scale,
                half * 2f, (i == 0 ? 4.5f : 3f) * scale), target.Color);
        }

        var nearest = targets[0];
        DrawText(handle, nearest.Caption, center, bounds.Top + 24f * scale, scale, nearest.Color, bounds);
    }

    private void DrawText(DrawingHandleScreen handle, string text, float x, float y, float scale,
        Color color, UIBox2 bounds)
    {
        var available = bounds.Width - 4f * scale;
        var span = text.AsSpan();
        while (span.Length > 0 && handle.GetDimensions(_font, span, scale).X > available)
            span = span[..^1];
        var width = handle.GetDimensions(_font, span, scale).X;
        var left = Math.Clamp(x - width / 2f, bounds.Left, bounds.Right - width);
        handle.DrawString(_font, new Vector2(left, y), span, scale, color);
    }
}
