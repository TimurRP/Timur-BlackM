using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Cargo.UI;

public sealed class CargoTerminalGlass : Control
{
    public CargoTerminalGlass()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var line = Color.FromHex("#111916").WithAlpha(0.10f);
        for (var y = 0; y < PixelSize.Y; y += 3)
            handle.DrawRect(new UIBox2(0, y, PixelSize.X, y + 1), line);
    }
}
