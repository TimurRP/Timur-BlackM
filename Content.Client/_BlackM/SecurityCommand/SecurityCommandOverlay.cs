using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client._BlackM.Overlays;
using Content.Client.UserInterface.Controls;
using Content.Client.Resources;
using Content.Shared._BlackM.SecurityCommand;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Client._BlackM.SecurityCommand;

public sealed partial class SecurityCommandOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _cache = default!;

    private const string PlacementFontPath = "/Fonts/_BlackM/Tektur-Regular.ttf";
    private const float DangerRadius = 1.6f;

    private readonly SecurityCommandClientSystem _system;
    private readonly SharedTransformSystem _transform;
    private readonly Font _placementFont;
    private readonly List<ResolvedOrder> _resolved = new();

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public SecurityCommandOverlay(SecurityCommandClientSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _transform = _entMan.System<SharedTransformSystem>();
        _placementFont = _cache.GetFont(PlacementFontPath, 9);
        ZIndex = 6;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.PlacingType != null;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } local || !_entMan.EntityExists(local) ||
            _ui.ActiveScreen?.GetWidget<MainViewport>()?.Viewport is not { } viewport ||
            !ReferenceEquals(viewport, args.ViewportControl) || args.MapId != _transform.GetMapCoordinates(local).MapId)
            return;

        DrawCursorHint(args.ScreenHandle);
    }

    private sealed class ResolvedOrder
    {
        public SecurityOrderData Data = default!;
        public MapId Map;
        public Vector2[] Points = Array.Empty<Vector2>();
        public Vector2 Anchor;
        public bool Relevant;
        public float Fade = 1f;
    }

    private static bool IsArea(SecurityOrderType type)
    {
        return type is SecurityOrderType.PatrolZone or SecurityOrderType.Post;
    }

    private static bool InsideArea(ResolvedOrder order, Vector2 position)
    {
        var min = order.Points[0];
        var max = order.Points[0];
        foreach (var p in order.Points)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        return new Box2(min, max).Contains(position);
    }

    private void ResolveOrders()
    {
        _resolved.Clear();

        if (_system.State is not { } state)
            return;

        foreach (var order in state.Orders)
        {
            Vector2[] points;
            MapId map;

            if (IsArea(order.Type))
            {
                if (!TryResolveZone(order, out map, out points))
                    continue;
            }
            else if (!TryResolvePoints(order, out map, out points))
            {
                continue;
            }

            var anchor = points[0];
            if (IsArea(order.Type))
            {
                var sum = Vector2.Zero;
                foreach (var p in points)
                {
                    sum += p;
                }

                anchor = sum / points.Length;
            }

            var relevant = _system.IsRelevantToLocal(order);
            var fade = relevant ? _system.GetMarkerFade(order) : 1f;

            if (fade <= 0f)
                continue;

            _resolved.Add(new ResolvedOrder
            {
                Data = order,
                Map = map,
                Points = points,
                Anchor = anchor,
                Relevant = relevant,
                Fade = fade,
            });
        }
    }

    private bool TryResolve(NetCoordinates net, out EntityCoordinates coords, out MapCoordinates map)
    {
        coords = default;
        map = MapCoordinates.Nullspace;

        if (!_entMan.TryGetEntity(net.NetEntity, out var ent) || !_entMan.EntityExists(ent))
            return false;

        coords = new EntityCoordinates(ent.Value, net.Position);
        map = _transform.ToMapCoordinates(coords);
        return map.MapId != MapId.Nullspace;
    }

    private bool TryResolvePoints(SecurityOrderData order, out MapId map, out Vector2[] points)
    {
        map = MapId.Nullspace;
        points = new Vector2[order.Points.Count];

        if (points.Length == 0)
            return false;

        for (var i = 0; i < order.Points.Count; i++)
        {
            if (!TryResolve(order.Points[i], out _, out var mapCoords))
                return false;

            if (map == MapId.Nullspace)
                map = mapCoords.MapId;
            else if (map != mapCoords.MapId)
                return false;

            points[i] = mapCoords.Position;
        }

        return true;
    }

    private bool TryResolveZone(SecurityOrderData order, out MapId map, out Vector2[] points)
    {
        map = MapId.Nullspace;
        points = Array.Empty<Vector2>();

        if (order.Points.Count != 2)
            return false;

        if (!TryResolve(order.Points[0], out var a, out var mapA) ||
            !TryResolve(order.Points[1], out var b, out var mapB) ||
            mapA.MapId != mapB.MapId)
            return false;

        map = mapA.MapId;

        if (a.EntityId == b.EntityId)
        {
            var min = Vector2.Min(a.Position, b.Position);
            var max = Vector2.Max(a.Position, b.Position);
            points = new[]
            {
                _transform.ToMapCoordinates(new EntityCoordinates(a.EntityId, min)).Position,
                _transform.ToMapCoordinates(new EntityCoordinates(a.EntityId, new Vector2(max.X, min.Y))).Position,
                _transform.ToMapCoordinates(new EntityCoordinates(a.EntityId, max)).Position,
                _transform.ToMapCoordinates(new EntityCoordinates(a.EntityId, new Vector2(min.X, max.Y))).Position,
            };
            return true;
        }

        var wMin = Vector2.Min(mapA.Position, mapB.Position);
        var wMax = Vector2.Max(mapA.Position, mapB.Position);
        points = new[] { wMin, new Vector2(wMax.X, wMin.Y), wMax, new Vector2(wMin.X, wMax.Y) };
        return true;
    }

    internal void CollectCompassTargets(MapCoordinates localMap, List<CompassTarget> targets)
    {
        ResolveOrders();
        foreach (var order in _resolved)
        {
            if (!order.Relevant || order.Map != localMap.MapId)
                continue;

            var target = GetGuidancePosition(order, localMap.Position);
            var distanceSquared = Vector2.DistanceSquared(target, localMap.Position);
            var caption = Truncate(SecurityCommandClientSystem.GetDisplayText(order.Data), 24);
            if (GetDistanceText(order, localMap.Position, MathF.Sqrt(distanceSquared)) is { } distance)
                caption += $" · {distance}";
            if (_system.GetPostDutyText(order.Data) is { } timer)
                caption += $" · {timer}";
            targets.Add(new CompassTarget(target, distanceSquared, order.Data.Color.WithAlpha(order.Fade), caption));
        }
    }

    private static Vector2 GetGuidancePosition(ResolvedOrder order, Vector2 position)
    {
        if (order.Data.Type != SecurityOrderType.PatrolRoute)
            return order.Anchor;

        var closest = order.Points[0];
        var closestDistance = Vector2.DistanceSquared(closest, position);
        foreach (var point in order.Points.AsSpan(1))
        {
            var distance = Vector2.DistanceSquared(point, position);
            if (distance >= closestDistance)
                continue;

            closest = point;
            closestDistance = distance;
        }

        return closest;
    }

    private static string? GetDistanceText(ResolvedOrder order, Vector2 position, float distance)
    {
        switch (order.Data.Type)
        {
            case SecurityOrderType.Label:
                return null;

            case SecurityOrderType.PatrolZone:
            case SecurityOrderType.Post:
                if (InsideArea(order, position))
                    return Loc.GetString(order.Data.Type == SecurityOrderType.Post
                        ? "security-command-dist-on-post"
                        : "security-command-dist-in-zone");

                break;

            case SecurityOrderType.PatrolRoute when distance <= SecurityCommandConstants.ArrivalDistance:
                return Loc.GetString("security-command-dist-on-route");

            case SecurityOrderType.Danger when distance <= DangerRadius:
                return Loc.GetString("security-command-dist-in-danger");

            case SecurityOrderType.Move when distance <= SecurityCommandConstants.ArrivalDistance:
                return Loc.GetString("security-command-dist-arrived");
        }

        return Loc.GetString("security-command-dist", ("meters", (int) MathF.Round(distance)));
    }

    private void DrawCursorHint(DrawingHandleScreen handle)
    {
        if (_system.PlacingType is not { } type)
            return;

        var hint = type switch
        {
            SecurityOrderType.PatrolRoute => Loc.GetString("security-command-cursor-route",
                ("count", _system.PendingPoints.Count), ("max", SecurityCommandConstants.MaxRoutePoints)),
            SecurityOrderType.Post => Loc.GetString(_system.PendingPoints.Count == 0
                ? "security-command-cursor-post-first"
                : "security-command-cursor-post-second"),
            SecurityOrderType.PatrolZone => Loc.GetString(_system.PendingPoints.Count == 0
                ? "security-command-cursor-zone-first"
                : "security-command-cursor-zone-second"),
            _ => Loc.GetString("security-command-cursor-point", ("type", SecurityCommandClientSystem.GetTypeName(type))),
        };

        var pos = _input.MouseScreenPosition.Position + new Vector2(18f, 18f);
        DrawText(handle, _placementFont, pos, hint, _system.Draft.Color);
    }

    private static void DrawText(DrawingHandleScreen handle, Font font, Vector2 pos, string text, Color color)
    {
        handle.DrawString(font, pos + new Vector2(1f, 1f), text, Color.Black.WithAlpha(0.85f));
        handle.DrawString(font, pos, text, color);
    }

    private static string Truncate(string text, int max)
    {
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }
}
