using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Hud;

public sealed class SeparatedHudSplit : SplitContainer
{
    private float _fraction = 0.67f;
    private bool _restore = true;
    private bool _viewportOnly;
    private bool _sidebarVisible;
    private SplitResizeMode _sidebarResizeMode;

    internal void SetViewportOnly(bool enabled)
    {
        if (_viewportOnly == enabled || Splits is not { } panes)
            return;

        _viewportOnly = enabled;
        if (enabled)
        {
            _sidebarVisible = panes.Second.Visible;
            _sidebarResizeMode = ResizeMode;
            panes.Second.Visible = false;
            ResizeMode = SplitResizeMode.NotResizable;
        }
        else
        {
            panes.Second.Visible = _sidebarVisible;
            ResizeMode = _sidebarResizeMode;
            _restore = true;
        }

        InvalidateMeasure();
    }

    public SeparatedHudSplit()
    {
        OnSplitResizeFinished += () => _fraction = SplitFraction;
    }

    public void RestoreFraction(float fraction)
    {
        if (!float.IsFinite(fraction) || fraction <= 0f || fraction >= 1f)
            return;

        _fraction = fraction;
        _restore = true;
        InvalidateMeasure();
    }

    private float GetLeftWidth(float width)
    {
        var minimumViewport = MathF.Min(320f, width * 0.45f);
        var minimumChat = MathF.Min(260f, width * 0.4f);
        var target = _restore || !MathHelper.CloseTo(Width, width) ? width * _fraction : SplitCenter;
        return Math.Clamp(target, minimumViewport, width - minimumChat);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (_viewportOnly && First is { } viewport)
        {
            viewport.Measure(availableSize);
            return viewport.DesiredSize;
        }

        if (Splits is not { } panes || !float.IsFinite(availableSize.X))
            return base.MeasureOverride(availableSize);

        var left = GetLeftWidth(availableSize.X);
        panes.First.Measure(new Vector2(left, availableSize.Y));
        panes.Second.Measure(new Vector2(availableSize.X - left, availableSize.Y));
        return new Vector2(panes.First.DesiredSize.X + panes.Second.DesiredSize.X,
            MathF.Max(panes.First.DesiredSize.Y, panes.Second.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (_viewportOnly && First is { } viewport)
        {
            viewport.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
            return finalSize;
        }

        if (finalSize.X > 0f)
        {
            var left = GetLeftWidth(finalSize.X);
            if (_restore || !MathHelper.CloseTo(SplitCenter, left))
                SetSplitFractionOnNextArrange(left / finalSize.X);
            _restore = false;
        }

        return base.ArrangeOverride(finalSize);
    }
}
