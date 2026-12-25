using System.Numerics;
using Content.Shared._BlackM.CustomHair;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._BlackM.CustomHair;

internal sealed partial class HairModerationFrame : Control
{
    [Dependency] private IResourceCache _resources = default!;

    private readonly record struct Run(int X, int Y, int Width, Color Color);
    private readonly List<Run> _runs = new();
    private readonly int _direction;
    private readonly RSI.State _head;
    private readonly RSI.State _eyes;
    private bool _ready;
    private static readonly Color Back = Color.FromHex("#292E38");
    private static readonly Color Paper = Color.FromHex("#39404A");
    private static readonly Color Skin = Color.FromHex("#CBAE9D");
    private static readonly Color Eyes = Color.FromHex("#778C9D");

    public HairModerationFrame(int direction)
    {
        IoCManager.InjectDependencies(this);
        _direction = direction;
        _head = _resources.GetResource<RSIResource>("/Textures/Mobs/Species/Human/parts.rsi").RSI["head_m"];
        _eyes = _resources.GetResource<RSIResource>("/Textures/Mobs/Customization/eyes.rsi").RSI["eyes"];
        MouseFilter = MouseFilterMode.Ignore;
        HorizontalExpand = true;
        VerticalExpand = true;
        MinSize = new Vector2(48, 64);
    }

    public void SetPixels(byte[]? canonical)
    {
        _runs.Clear();
        _ready = canonical != null;
        if (canonical == null)
            return;
        for (var y = 0; y < HairPixelCodec.Size; y++)
        {
            var x = 0;
            while (x < HairPixelCodec.Size)
            {
                var start = x;
                var index = HairPixelCodec.IndexAt(canonical, _direction, x++, y);
                if (index == 0)
                    continue;
                while (x < HairPixelCodec.Size && HairPixelCodec.IndexAt(canonical, _direction, x, y) == index)
                    x++;
                _runs.Add(new Run(start, y, x - start, HairPixelCodec.ColorAt(canonical, _direction, start, y)));
            }
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, size), Back);
        if (!_ready)
            return;
        var scale = Math.Max(1, MathF.Floor(Math.Min(size.X, size.Y) / HairPixelCodec.Size));
        var side = HairPixelCodec.Size * scale;
        var origin = new Vector2(MathF.Floor((size.X - side) / 2f), MathF.Floor((size.Y - side) / 2f));
        var rect = UIBox2.FromDimensions(origin, new Vector2(side));
        handle.DrawRect(rect, Paper);
        handle.DrawTextureRect(_head.GetFrame((RsiDirection) _direction, 0), rect, Skin);
        handle.DrawTextureRect(_eyes.GetFrame((RsiDirection) _direction, 0), rect, Eyes);
        foreach (var run in _runs)
            handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(run.X, run.Y) * scale,
                new Vector2(run.Width * scale, scale)), run.Color);
    }
}
