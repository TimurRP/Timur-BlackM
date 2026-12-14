using System;
using System.Collections.Generic;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.ZenIntervention;

public enum ZenStage
{
    Calm,
    Breach,
    Cascade,
}

public readonly record struct ZenBarState(
    float Level,
    float MaxLevel,
    float GainPerMinute,
    float BreachThreshold,
    bool Enabled,
    bool BreachTriggered,
    bool WaveActive,
    TimeSpan NextWaveTime,
    TimeSpan WaveInterval,
    int BreachSpawnAmount,
    int InitialWaveSpawnAmount,
    int WaveSpawnAmount,
    IReadOnlyList<float> IntermediateBreachThresholds,
    int IntermediateBreachSpawnAmount)
{
    public float Fraction => MaxLevel > 0f ? Math.Clamp(Level / MaxLevel, 0f, 1f) : 0f;
    public float BreachFraction => MaxLevel > 0f ? Math.Clamp(BreachThreshold / MaxLevel, 0f, 1f) : 0.6f;

    public ZenStage Stage =>
        Level >= MaxLevel - 0.001f ? ZenStage.Cascade
        : Level >= BreachThreshold ? ZenStage.Breach
        : ZenStage.Calm;
}

public static class ZenInterventionPalette
{
    public const string CalmHex = "#5fd38d";
    public const string BreachHex = "#e8b83c";
    public const string CascadeHex = "#e5484d";

    public static readonly Color Calm = Color.FromHex(CalmHex);
    public static readonly Color Breach = Color.FromHex(BreachHex);
    public static readonly Color Cascade = Color.FromHex(CascadeHex);

    public static Color ForStage(ZenStage stage) => stage switch
    {
        ZenStage.Cascade => Cascade,
        ZenStage.Breach => Breach,
        _ => Calm,
    };

    public static string HexForStage(ZenStage stage) => stage switch
    {
        ZenStage.Cascade => CascadeHex,
        ZenStage.Breach => BreachHex,
        _ => CalmHex,
    };
}

public sealed partial class ZenInterventionBarControl : Control
{
    public const float DesignWidth = 36f;
    public const float DesignHeight = 64f;

    internal const float IconSize = 32f;
    internal const float IconLeft = (DesignWidth - IconSize) / 2f;
    internal const float IconTop = 6f;

    internal const float DigitsTop = 46f;
    internal const int DigitCellW = 8;
    internal const int DigitCellH = 10;

    private const string CrystalPath = "/Textures/_BlackM/Interface/ZenIntervention/zen_crystal.png";
    private const string DigitsPath = "/Textures/_BlackM/Interface/ZenIntervention/zen_digits.png";

    internal static readonly Color IconNormal = Color.FromHex("#99a7b3");
    internal static readonly Color IconHover = Color.FromHex("#acbac6");

    [Dependency] private IResourceCache _resourceCache = default!;

    private Texture? _crystal;
    private Texture? _digits;

    private bool _hasState;
    private float _time;
    private float _displayFraction;
    private Color _color = ZenInterventionPalette.Calm;

    public ZenBarState State { get; private set; }

    public ZenInterventionBarControl()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Ignore;

        if (_resourceCache.TryGetResource<TextureResource>(CrystalPath, out var crystal))
            _crystal = crystal.Texture;

        if (_resourceCache.TryGetResource<TextureResource>(DigitsPath, out var digits))
            _digits = digits.Texture;
    }

    public void SetState(ZenBarState state)
    {
        State = state;

        if (!_hasState)
        {
            _displayFraction = state.Fraction;
            _color = ZenInterventionPalette.ForStage(state.Stage);
            _hasState = true;
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var dt = args.DeltaSeconds;
        _time += dt;

        var target = State.Fraction;
        _displayFraction += (target - _displayFraction) * MathF.Min(1f, dt * 6f);
        if (MathF.Abs(target - _displayFraction) < 0.0005f)
            _displayFraction = target;

        _color = Color.InterpolateBetween(_color, ZenInterventionPalette.ForStage(State.Stage), MathF.Min(1f, dt * 4f));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var px = PixelSize;
        if (px.X <= 0 || px.Y <= 0)
            return;

        var layout = new ZenTileLayout(px);
        var tint = UserInterfaceManager.CurrentlyHovered == Parent ? IconHover : IconNormal;

        var stage = State.Stage;
        var blink = stage == ZenStage.Cascade && ((int) (_time * 4f)) % 2 == 0;

        var jitter = 0f;
        if (stage == ZenStage.Cascade)
            jitter = ((int) (_time * 14f) % 4) switch { 1 => 1f, 3 => -1f, _ => 0f };

        if (_crystal != null)
        {
            var box = layout.Icon(jitter);
            handle.DrawTextureRect(_crystal, box, tint);

            var rows = (int) MathF.Round(_displayFraction * _crystal.Height);
            if (rows > 0)
            {
                var ps = box.Height / _crystal.Height;
                var fillColor = blink ? Color.InterpolateBetween(_color, Color.White, 0.35f) : _color;

                var dst = new UIBox2(box.Left, MathF.Round(box.Bottom - rows * ps), box.Right, box.Bottom);
                var src = new UIBox2(0, _crystal.Height - rows, _crystal.Width, _crystal.Height);
                handle.DrawTextureRectRegion(_crystal, dst, src, fillColor);

                var topDst = new UIBox2(dst.Left, dst.Top, dst.Right, MathF.Min(dst.Bottom, dst.Top + ps));
                var topSrc = new UIBox2(0, _crystal.Height - rows, _crystal.Width, _crystal.Height - rows + 1);
                handle.DrawTextureRectRegion(_crystal, topDst, topSrc, Color.InterpolateBetween(fillColor, Color.White, 0.5f));
            }
        }

        DrawPercent(handle, layout, (int) MathF.Floor(State.Fraction * 100f),
            stage == ZenStage.Calm ? tint : ZenInterventionPalette.ForStage(stage));
    }

    private void DrawPercent(DrawingHandleScreen handle, ZenTileLayout layout, int value, Color color)
    {
        if (_digits == null)
            return;

        var text = value + "%";
        for (var i = 0; i < text.Length; i++)
        {
            var idx = text[i] == '%' ? 10 : text[i] - '0';
            var src = new UIBox2(idx * DigitCellW, 0, (idx + 1) * DigitCellW, DigitCellH);
            handle.DrawTextureRectRegion(_digits, layout.Digit(text.Length, i), src, color);
        }
    }
}
