using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Hotbar.Widgets;

public sealed class SplitHotbarStrip : ScrollContainer
{
    internal const float EdgeInset = 5f;
    private float _contentWidth;
    private float _handCenter;
    private float _arrangedWidth;
    private (float Left, float Right) _insets = (EdgeInset, EdgeInset);

    public SplitHotbarStrip()
    {
        VScrollEnabled = false;
        HScrollBarHidden = false;
        ReturnMeasure = true;
        LayoutContainer.SetGrowHorizontal(this, LayoutContainer.GrowDirection.Constrain);
        LayoutContainer.SetGrowVertical(this, LayoutContainer.GrowDirection.Begin);
    }

    protected override bool HasPoint(Vector2 point) => false;

    internal void ReserveSides(float left, float right)
    {
        if (_insets == (left, right))
            return;

        _insets = (left, right);
        LayoutContainer.SetMarginLeft(this, left);
        LayoutContainer.SetMarginRight(this, -right);
        InvalidateMeasure();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (_arrangedWidth > 0f)
            availableSize.X = MathF.Min(availableSize.X, _arrangedWidth);
        return new Vector2(0f, base.MeasureOverride(availableSize).Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var resized = !MathHelper.CloseTo(_arrangedWidth, finalSize.X);
        if (resized)
        {
            _arrangedWidth = finalSize.X;
            InvalidateMeasure();
        }

        var result = base.ArrangeOverride(finalSize);
        foreach (var child in Children)
        {
            if (child is not HotbarGui hotbar)
                continue;

            var width = hotbar.DesiredSize.X;
            var hands = hotbar.HandContainer;
            var center = HScroll + hotbar.Position.X + hands.GlobalPosition.X - hotbar.GlobalPosition.X
                + hands.Width * 0.5f;
            if (width > finalSize.X + 0.01f &&
                (resized || !MathHelper.CloseTo(width, _contentWidth) || !MathHelper.CloseTo(center, _handCenter)))
                HScroll = Math.Clamp(center - finalSize.X * 0.5f, 0f, width - finalSize.X);

            _contentWidth = width;
            _handCenter = center;
            break;
        }

        return result;
    }
}
