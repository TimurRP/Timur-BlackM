using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.ZenIntervention;

internal sealed class ZenMenuTile : Control
{
    internal readonly MenuButton Backdrop = new()
    {
        ToggleMode = false,
        MuteSounds = true,
        MouseFilter = MouseFilterMode.Ignore,
        StyleClasses = { StyleClass.ButtonSquare },
    };

    public ZenMenuTile(ZenInterventionBarControl bar) : this((Control) bar)
    {
        TooltipSupplier = _ => new ZenInterventionTooltip(bar);
    }

    public ZenMenuTile(ZenCatalystIndicatorControl catalyst) : this((Control) catalyst)
    {
        TooltipSupplier = _ => new ZenCatalystTooltip(catalyst);
    }

    private ZenMenuTile(Control visual)
    {
        MinSize = new Vector2(42f, 64f);
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
        TooltipDelay = 0.1f;

        Backdrop.ButtonRoot.Visible = false;
        AddChild(Backdrop);
        AddChild(visual);
    }
}

internal readonly struct ZenTileLayout
{
    private readonly float _left;
    private readonly float _top;
    private readonly float _scale;

    public ZenTileLayout(Vector2i pixels)
    {
        const float width = ZenInterventionBarControl.DesignWidth;
        const float height = ZenInterventionBarControl.DesignHeight;
        _scale = MathF.Min(pixels.X / width, pixels.Y / height);
        _left = (pixels.X - width * _scale) / 2f;
        _top = (pixels.Y - height * _scale) / 2f;
    }

    private UIBox2 Box(float left, float top, float right, float bottom) => new(
        MathF.Round(_left + left * _scale), MathF.Round(_top + top * _scale),
        MathF.Round(_left + right * _scale), MathF.Round(_top + bottom * _scale));

    public UIBox2 Icon(float jitter = 0f)
    {
        var left = ZenInterventionBarControl.IconLeft + jitter;
        const float top = ZenInterventionBarControl.IconTop;
        const float size = ZenInterventionBarControl.IconSize;
        var side = MathF.Round(size * _scale);
        return UIBox2.FromDimensions(
            MathF.Round(_left + left * _scale),
            MathF.Round(_top + top * _scale), side, side);
    }

    public UIBox2 StatusBar()
    {
        const float x = ZenInterventionBarControl.DesignWidth / 2f;
        const float y = ZenInterventionBarControl.DigitsTop + ZenInterventionBarControl.DigitCellH / 2f;
        return Box(x - 6, y - 2, x + 6, y + 2);
    }

    public UIBox2 Digit(int count, int index)
    {
        const int width = ZenInterventionBarControl.DigitCellW;
        const float y = ZenInterventionBarControl.DigitsTop;
        var x = (ZenInterventionBarControl.DesignWidth - count * width) / 2f + index * width;
        return Box(x, y, x + width, y + ZenInterventionBarControl.DigitCellH);
    }
}
