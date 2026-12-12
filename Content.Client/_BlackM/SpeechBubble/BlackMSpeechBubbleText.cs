using System.Numerics;
using System.Text;
using Content.Client.Stylesheets.Fonts;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.Chat.UI;

// BlackM: keep all glyph layout and rendering out of the upstream chat controls.
internal sealed class BlackMSpeechBubbleText : BoxContainer
{
    private const string PixelFont = "/Fonts/_BlackM/Bubble/Grand9KPixelCyrillic.ttf";
    private readonly List<GlyphLine> _rows = new();

    // The typewriter counts UTF-16 positions in the displayed rows, not the omitted wrap spaces.
    public string Text { get; }
    public int TotalLength => Text.Length;

    public BlackMSpeechBubbleText(string text, int fontSize, Color color, Color outline, float maxWidth, bool revealAll)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 0;

        var cache = IoCManager.Resolve<IResourceCache>();
        var timing = IoCManager.Resolve<IGameTiming>();
        var fallback = new NotoFontFamilyStack(cache).GetFont(fontSize);
        Font font = cache.TryGetResource<FontResource>(PixelFont, out var pixel)
            ? new StackedFont(new VectorFont(pixel, fontSize), fallback)
            : fallback;

        var rows = Wrap(text, font, maxWidth);
        Text = string.Concat(rows);
        foreach (var row in rows)
        {
            var line = new GlyphLine(row, font, fontSize, color, outline, timing, revealAll);
            _rows.Add(line);
            AddChild(line);
        }
    }

    public void SetRevealed(int count)
    {
        var left = Math.Clamp(count, 0, TotalLength);
        foreach (var row in _rows)
        {
            var visible = Math.Min(left, row.Length);
            row.Reveal(visible);
            left -= visible;
        }
    }

    public void InvalidateLines()
    {
        foreach (var row in _rows)
            row.InvalidateMeasure();

        InvalidateMeasure();
    }

    // Wrap once, at logical scale, so revealing letters or changing UI scale never moves
    // the typewriter cursor to a different character.
    private static List<string> Wrap(string text, Font font, float maxWidth)
    {
        var normalized = string.Join(' ', text.Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries));
        var rows = new List<string>();
        var start = 0;
        var next = 0;
        var space = -1;
        var bounds = new GlyphBounds();
        while (next < normalized.Length)
        {
            if (normalized[next] == ' ')
                space = next;

            if (!Rune.TryGetRuneAt(normalized, next, out var rune))
                rune = Rune.ReplacementChar;

            bounds.Append(font, rune, 1f);
            if (next > start && bounds.Width > maxWidth)
            {
                // A word longer than one row can break only at a complete rune.
                var end = space >= start ? space : next;
                rows.Add(normalized[start..end]);
                start = space >= start ? end + 1 : end;
                next = start;
                space = -1;
                bounds = default;
                continue;
            }

            next += rune.Utf16SequenceLength;
        }

        rows.Add(normalized[start..]);
        return rows;
    }

    private struct GlyphBounds
    {
        private int _advance;
        private int _right;
        public int Left { get; private set; }
        public int Above { get; private set; }
        public int Below { get; private set; }
        public readonly int Width => Math.Max(_advance, _right) - Left;

        public void Append(Font font, Rune rune, float scale)
        {
            if (!font.TryGetCharMetrics(rune, scale, out var metrics))
                return;

            var x = _advance + metrics.BearingX;
            Left = Math.Min(Left, x);
            _right = Math.Max(_right, x + metrics.Width);
            Above = Math.Max(Above, metrics.BearingY);
            Below = Math.Max(Below, metrics.Height - metrics.BearingY);
            _advance += metrics.Advance;
        }
    }

    private sealed class GlyphLine : Control
    {
        private const double RiseSeconds = 0.14;
        private const float RisePixels = 3f;
        private readonly string _value;
        private readonly Font _font;
        private readonly Color _color;
        private readonly Color _outline;
        private readonly float _strokeWidth;
        private readonly IGameTiming _timing;
        private readonly double[]? _appeared;
        private int _visible;
        private Vector2 _baseline;
        private float _strokePixels;

        public int Length => _value.Length;

        public GlyphLine(string value, Font font, int fontSize, Color color, Color outline, IGameTiming timing, bool revealAll)
        {
            HorizontalAlignment = HAlignment.Center;
            _value = value;
            _font = font;
            _color = color;
            _outline = outline;
            _timing = timing;
            // One pixel of the eight-pixel font design at 96 DPI.
            _strokeWidth = fontSize * (96f / 72f / 8f);
            if (revealAll)
                _visible = value.Length;
            else
                _appeared = new double[value.Length];
        }

        public void Reveal(int count)
        {
            if (count > 0 && count < Length && char.IsSurrogatePair(_value, count - 1))
                count--;

            if (_appeared != null && count > _visible)
                _appeared.AsSpan(_visible, count - _visible).Fill(_timing.RealTime.TotalSeconds);

            _visible = count;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var scale = UIScale;
            var bounds = new GlyphBounds();
            foreach (var rune in _value.EnumerateRunes())
                bounds.Append(_font, rune, scale);

            _strokePixels = Math.Clamp(MathF.Round(_strokeWidth * scale), 1f, 3f);
            var margin = MathF.Max(_strokePixels, MathF.Round(MathF.Ceiling(_strokeWidth) * scale));
            var ascent = Math.Max(bounds.Above, _font.GetAscent(scale));
            var height = Math.Max(_font.GetHeight(scale), _font.GetLineHeight(scale));
            height = Math.Max(height, ascent + bounds.Below);
            _baseline = new Vector2(margin - bounds.Left, margin + ascent);
            return new Vector2(bounds.Width + 2 * margin + 1, height + 2 * margin) / scale;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (_visible == 0)
                return;

            var scale = UIScale;
            var now = _timing.RealTime.TotalSeconds;
            // Render all outlines first so adjacent strokes never paint over a glyph.
            DrawRow(handle, scale, now, true);
            DrawRow(handle, scale, now, false);
        }

        private void DrawRow(DrawingHandleScreen handle, float scale, double now, bool stroke)
        {
            var position = _baseline;
            var index = 0;
            // Use the string rune enumerator supported by Robust content assemblies.
            foreach (var rune in _value.EnumerateRunes())
            {
                if (index >= _visible)
                    break;

                var remaining = _appeared == null
                    ? 0f
                    : (float) Math.Clamp(1d - (now - _appeared[index]) / RiseSeconds, 0d, 1d);
                var offset = remaining * remaining * remaining;
                var origin = position + new Vector2(0, MathF.Round(RisePixels * scale * offset));
                if (stroke)
                {
                    var outline = new TextOutline(_strokePixels / scale, _outline.WithAlpha(_outline.A * (1f - offset)));
                    position.X += _font.DrawCharOutline(handle, rune, origin, scale, outline);
                }
                else
                {
                    var tint = Color.InterpolateBetween(_color, Color.White.WithAlpha(0f), offset);
                    position.X += _font.DrawChar(handle, rune, origin, scale, tint);
                }

                index += rune.Utf16SequenceLength;
            }
        }
    }
}
