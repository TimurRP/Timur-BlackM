using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.CustomHair;

public sealed class SponsorShine : Control
{
    public const float Cycle = 3.6f;
    private const float SweepStart = 0.2f;
    private const float SweepTime = 1.2f;
    private const int SweepLayers = 8;

    private readonly Vector2[] _quad = new Vector2[4];

    public float Time { get; private set; }

    public SponsorShine()
    {
        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Time = (Time + args.DeltaSeconds) % Cycle;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        var progress = (Time - SweepStart) / SweepTime;
        if (size.X <= 0 || size.Y <= 0 || progress is <= 0f or >= 1f)
            return;

        var inset = 2f * UIScale;
        var eased = progress * progress * (3f - 2f * progress);
        var width = size.Y * 0.6f;
        var slant = size.Y * 0.5f;
        var start = -width;
        var end = size.X + width + slant;
        var center = start + (end - start) * eased;
        var alpha = 0.012f * MathF.Sin(MathF.PI * progress);

        for (var i = 0; i < SweepLayers; i++)
        {
            var half = width / 2f * (1f - (float) i / SweepLayers);
            _quad[0] = new Vector2(center - half, inset);
            _quad[1] = new Vector2(center + half, inset);
            _quad[2] = new Vector2(center + half - slant, size.Y - inset);
            _quad[3] = new Vector2(center - half - slant, size.Y - inset);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, Color.White.WithAlpha(alpha));
        }
    }
}
