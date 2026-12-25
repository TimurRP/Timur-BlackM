using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class LobbyServerSummary : Control
{
    private static readonly ProtoId<ShaderPrototype> VhsShader = "LobbySummaryVhs";
    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly ShaderInstance _shader = IoCManager.Resolve<IPrototypeManager>()
        .Index(VhsShader).Instance();
    private readonly Font _font = new VectorFont(IoCManager.Resolve<IResourceCache>()
        .GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf"), 14);

    private IRenderTexture? _texture;
    private TimeSpan _nextCapture;
    private TimeSpan _intro;
    private string? _blob;
    private string[] _lines = [];
    private bool _mapMissing;
    internal Label Status { get; set; } = default!;

    public void SetInfoBlob(string markup)
    {
        if (_blob == markup)
            return;

        if (_blob == null)
            _intro = _timing.RealTime;

        _blob = markup;
        _lines = FormattedMessage.FromMarkupOrThrow(markup).ToString()
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        for (var i = 1; i < _lines.Length && !_lines[i].Contains(':'); i++)
        {
            _lines[0] += $", {_lines[i]}";
            _lines[i] = string.Empty;
        }
        _lines = Array.FindAll(_lines, line => line.Length > 0);
        _mapMissing = markup.Contains("[color=red]", StringComparison.OrdinalIgnoreCase);
        _nextCapture = TimeSpan.Zero;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = float.IsFinite(availableSize.X) ? availableSize.X : 190f;
        return new Vector2(width, width * 300f / 430f);
    }

    protected override void Draw(IRenderHandle handle)
    {
        if (PixelWidth <= 0 || PixelHeight <= 0)
            return;

        if (_texture?.Size != PixelSize)
        {
            _texture?.Dispose();
            _texture = _clyde.CreateRenderTarget(PixelSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "lobby-server-summary");
            _nextCapture = TimeSpan.Zero;
        }

        var screen = handle.DrawingHandleScreen;
        if (_timing.RealTime >= _nextCapture)
        {
            var modulation = screen.Modulate;
            handle.RenderInRenderTarget(_texture, () =>
            {
                screen.SetTransform(Matrix3x2.Identity);
                handle.SetScissor(null);
                screen.Modulate = Color.White;
                DrawSummary(screen);
                screen.Modulate = modulation;
            }, Color.FromHex("#0B0B0B"));
            _nextCapture = _timing.RealTime + TimeSpan.FromSeconds(1d / 12d);
        }

        screen.UseShader(_shader);
        screen.DrawTextureRect(_texture.Texture, PixelSizeBox);
        screen.UseShader(null);
        screen.DrawRect(PixelSizeBox, LobbyPalette.Border, false);
    }

    private void DrawSummary(DrawingHandleScreen screen)
    {
        var w = PixelWidth;
        var h = PixelHeight;
        var unit = MathF.Min(w / 430f, h / 300f);
        var left = w * 0.04f;
        var right = w - left;
        var bodyWidth = right - left;
        screen.DrawRect(new UIBox2(0, 0, w, h * 0.15f), Color.FromHex("#E8E8E8"));
        Write(screen, Loc.GetString("blackm-server-console-brand"), left, h * 0.075f, 1.6f * unit, bodyWidth * 0.7f, Color.Black);
        Write(screen, Loc.GetString("blackm-server-console-server"), right, h * 0.075f, 1.12f * unit, bodyWidth * 0.28f, Color.Black, true);
        screen.DrawRect(new UIBox2(left, h * 0.63f, right, h * 0.63f + 1f), LobbyPalette.Border);

        var elapsed = (_timing.RealTime - _intro).TotalSeconds;
        if (_lines.Length >= 4 && elapsed >= 0.12)
        {
            var (round, number) = SplitLine(_lines[2]);
            Write(screen, round, left, h * 0.245f, 1.5f * unit, w * 0.35f, LobbyPalette.Muted);
            Write(screen, number.TrimStart('#'), left, h * 0.43f, 5.8f * unit, w * 0.36f, LobbyPalette.Accent);

            WriteStat(screen, _lines[1], 0.275f, unit);
            WriteStat(screen, _lines[3], 0.395f, unit);
            if (_lines.Length > 4)
                WriteStat(screen, _lines[4], 0.515f, unit, LobbyPalette.Warning);

            if (elapsed >= 0.28)
                Write(screen, _mapMissing ? Loc.GetString("blackm-server-console-map-missing") : _lines[0],
                    left, h * 0.73f, 1.6f * unit, bodyWidth,
                    _mapMissing ? Color.FromHex("#FF453A") : LobbyPalette.Text);
        }

        var message = Status.Text;
        if (message == Loc.GetString("lobby-state-player-status-round-not-started"))
            message = Loc.GetString("blackm-server-console-waiting");
        var full = $"> {message}_";
        var cursorOn = (int) (_timing.RealTime.TotalSeconds * 2) % 2 == 0;
        var visible = _lines.Length > 0 && elapsed >= 0.4
            ? (cursorOn ? full : full[..^1])
            : (cursorOn ? "> _" : "> ");
        Write(screen, visible, left, h * 0.9f, 1.35f * unit, bodyWidth, LobbyPalette.Text, fitText: full);
    }

    private void WriteStat(DrawingHandleScreen screen, string line, float y, float unit, Color? valueColor = null)
    {
        var (caption, value) = SplitLine(line);
        Write(screen, caption, PixelWidth * 0.44f, PixelHeight * y, 1.45f * unit, PixelWidth * 0.22f, LobbyPalette.Muted);
        Write(screen, value, PixelWidth * 0.96f, PixelHeight * y, 1.55f * unit, PixelWidth * 0.29f, valueColor ?? LobbyPalette.Text, true);
    }

    private static (string Caption, string Value) SplitLine(string line)
    {
        var colon = line.IndexOf(':');
        return colon >= 0 ? (line[..colon].ToLowerInvariant(), line[(colon + 1)..].Trim()) : (line, string.Empty);
    }

    private void Write(DrawingHandleScreen screen, string text, float x, float y, float scale, float maxWidth, Color color, bool alignRight = false, string? fitText = null)
    {
        var width = screen.GetDimensions(_font, fitText ?? text, scale).X;
        if (width > maxWidth)
            scale *= maxWidth / width;
        if (alignRight)
            x -= screen.GetDimensions(_font, text, scale).X;
        var top = y - _font.GetLineHeight(scale) * 0.5f;
        screen.DrawString(_font, new Vector2(MathF.Round(x), MathF.Round(top)), text, scale, color);
    }

    protected override void ExitedTree()
    {
        _texture?.Dispose();
        _texture = null;
        base.ExitedTree();
    }
}
