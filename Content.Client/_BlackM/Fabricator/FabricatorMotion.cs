using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client._BlackM.Fabricator;

internal sealed class FabricatorMotion(Control catalog, Control result, Control status, FabricatorMotionAccent accent)
{
    private float _catalogTime = 1f;
    private float _resultTime = 1f;
    private float _statusTime = 1f;

    public bool Running => _catalogTime < 1f || _resultTime < 1f || _statusTime < 1f;

    public void BeginCatalog()
    {
        _catalogTime = 0f;
        catalog.Modulate = Color.White.WithAlpha(0.66f);
    }

    public void BeginResult()
    {
        _resultTime = 0f;
        PaintResult();
    }

    public void BeginStatus()
    {
        _statusTime = 0f;
        status.Modulate = Color.White.WithAlpha(0.75f);
    }

    public void Update(float delta, bool reduced)
    {
        if (!Running)
            return;

        if (_catalogTime < 1f)
        {
            _catalogTime = Advance(_catalogTime, delta, 0.16f, reduced);
            catalog.Modulate = Color.White.WithAlpha(0.66f + 0.34f * EaseOut(_catalogTime));
        }

        if (_resultTime < 1f)
        {
            _resultTime = Advance(_resultTime, delta, 0.23f, reduced);
            PaintResult();
        }

        if (_statusTime < 1f)
        {
            _statusTime = Advance(_statusTime, delta, 0.15f, reduced);
            status.Modulate = Color.White.WithAlpha(0.75f + 0.25f * EaseOut(_statusTime));
        }
    }

    private void PaintResult()
    {
        result.Modulate = Color.White.WithAlpha(0.73f + 0.27f * EaseOut(Math.Min(1f, _resultTime * 1.5f)));
        accent.Progress = _resultTime;
    }

    private static float Advance(float current, float delta, float duration, bool reduced) =>
        reduced ? 1f : Math.Clamp(current + Math.Max(0f, delta) / duration, 0f, 1f);

    internal static float EaseOut(float frame) => 1f - (1f - frame) * (1f - frame) * (1f - frame);
}

internal sealed class FabricatorMotionAccent : Control
{
    public float Progress = 1f;

    public FabricatorMotionAccent()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (Progress >= 1f || PixelSize.X < 1 || PixelSize.Y < 1)
            return;

        var size = PixelSize;
        var width = size.X * (0.18f + 0.82f * FabricatorMotion.EaseOut(Progress));
        var height = MathF.Min(size.Y, 2f * UIScale);
        var intensity = 0.47f * (1f - Progress) * (1f - Progress);
        handle.DrawRect(new UIBox2(0f, size.Y - height, width, size.Y), BlackMFabricatorStyle.Accent.WithAlpha(intensity));
    }
}
