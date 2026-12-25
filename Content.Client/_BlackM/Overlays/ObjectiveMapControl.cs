using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;

namespace Content.Client._BlackM.Overlays;

public abstract class ObjectiveMapControl : NavMapControl
{
    private readonly SharedTransformSystem _transform;
    private readonly Font _markerFont;

    protected override Vector2 MidPointVector => new(PixelWidth * 0.5f, PixelHeight * 0.5f);

    protected ObjectiveMapControl()
    {
        _transform = EntManager.System<SharedTransformSystem>();
        _markerFont = IoCManager.Resolve<IResourceCache>().GetFont("/Fonts/_BlackM/Tektur-Regular.ttf", 9);
        SetSize = new Vector2(float.NaN);
        InheritChildMeasure = false;
        foreach (var child in Children)
        {
            if (child is not BoxContainer { ChildCount: > 0 } || child.GetChild(0) is not PanelContainer toolbar)
                continue;

            toolbar.SetWidth = float.NaN;
            SetAnchorRight(child, AnchorEnd);
        }
    }

    public void SetGrid(EntityUid? grid)
    {
        if (MapUid == grid)
            return;

        MapUid = grid;
        Offset = Vector2.Zero;
        TargetOffset = Vector2.Zero;
        ForceNavMapUpdate();
    }

    protected void DrawObjective(DrawingHandleScreen handle, MapId map, NetEntity? grid,
        Vector2 worldPosition, Color color, string label)
    {
        if (MapUid is not { } current || Xform == null || Xform.MapID != map ||
            (grid != null && grid != EntManager.GetNetEntity(current)))
            return;

        var p = Vector2.Transform(worldPosition, _transform.GetInvWorldMatrix(Xform)) - GetOffset();
        var center = ScalePosition(new Vector2(p.X, -p.Y));
        if (center.X < 0 || center.Y < 0 || center.X > PixelWidth || center.Y > PixelHeight)
            return;

        var radius = Math.Clamp(1.1f * MinimapScale, 5f, 9f);
        handle.DrawCircle(center, radius, Color.Black.WithAlpha(0.9f));
        handle.DrawCircle(center, radius, color, false);
        handle.DrawCircle(center, radius * 0.48f, color);

        var size = handle.GetDimensions(_markerFont, label, 1f);
        var textPos = center + new Vector2(-size.X / 2f, radius + 1f);
        handle.DrawString(_markerFont, textPos + Vector2.One, label, Color.Black);
        handle.DrawString(_markerFont, textPos, label, color);
    }
}
