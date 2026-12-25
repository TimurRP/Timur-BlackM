using System.Numerics;

namespace Content.Client.UserInterface.Systems.MenuBar.Widgets;

public sealed partial class GameTopMenuBar
{
    public bool WrapInSidebar { get; set; }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (!WrapInSidebar)
            return base.MeasureOverride(availableSize);

        foreach (var child in Children)
        {
            if (child.Visible)
                child.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
        }

        return LayoutButtons(availableSize.X, false);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (!WrapInSidebar)
            return base.ArrangeOverride(finalSize);

        LayoutButtons(finalSize.X, true);
        return finalSize;
    }

    private Vector2 LayoutButtons(float width, bool arrange)
    {
        var gap = SeparationOverride ?? 0;
        var x = 0f;
        var y = 0f;
        var rowHeight = 0f;
        var maxButton = 0f;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            var size = child.DesiredSize;
            if (x > 0f && x + size.X > width)
            {
                y += rowHeight + gap;
                x = 0f;
                rowHeight = 0f;
            }

            if (arrange)
                child.Arrange(UIBox2.FromDimensions(x, y, size.X, size.Y));
            x += size.X + gap;
            rowHeight = MathF.Max(rowHeight, size.Y);
            maxButton = MathF.Max(maxButton, size.X);
        }

        return new Vector2(maxButton, y + rowHeight);
    }
}
