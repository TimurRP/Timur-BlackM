using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class TerminalScanlines : Control
{
    public int LineStep { get; set; } = 4;

    public float LineAlpha { get; set; } = 0.07f;

    public float VignetteStrength { get; set; } = 0.015f;

    public TerminalScanlines()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var w = PixelWidth;
        var h = PixelHeight;
        if (w <= 0 || h <= 0)
            return;

        if (LineAlpha > 0f)
        {
            var line = new Color(0f, 0f, 0f, LineAlpha);
            for (var y = 0; y < h; y += LineStep)
                handle.DrawRect(new UIBox2(0, y, w, y + 1), line);
        }

        if (VignetteStrength > 0f)
        {
            const int layers = 8;
            const int thickness = 18;
            for (var i = 0; i < layers; i++)
            {
                var inset = i * thickness;
                var color = new Color(0f, 0f, 0f, (layers - i) * VignetteStrength);
                handle.DrawRect(new UIBox2(0, inset, w, inset + thickness), color);
                handle.DrawRect(new UIBox2(0, h - inset - thickness, w, h - inset), color);
                handle.DrawRect(new UIBox2(inset, 0, inset + thickness, h), color);
                handle.DrawRect(new UIBox2(w - inset - thickness, 0, w - inset, h), color);
            }
        }
    }
}
