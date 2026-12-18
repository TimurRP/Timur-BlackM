using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Hotbar.Widgets;

public sealed class SplitHotbarStrip : ScrollContainer
{
    internal const float EdgeInset = 5f;
    private bool _wasOverflowing;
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
        if (!MathHelper.CloseTo(_arrangedWidth, finalSize.X))
        {
            _arrangedWidth = finalSize.X;
            InvalidateMeasure();
        }

        var result = base.ArrangeOverride(finalSize);
        var width = 0f;
        foreach (var child in Children)
        {
            if (child is HotbarGui hotbar)
            {
                width = hotbar.DesiredSize.X;
                break;
            }
        }

        var overflow = width > finalSize.X + 0.01f;
        if (overflow && !_wasOverflowing)
            HScrollTarget = (width - finalSize.X) / 2f;

        _wasOverflowing = overflow;
        return result;
    }
}
