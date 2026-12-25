using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Rules;

internal sealed class RulesVideoFrame : Control
{
    private const float MonitorAspect = 4f / 3f;
    private static readonly ResPath Footage = new("/Textures/_BlackM/RulesBriefing/current.rsi");
    private static readonly ProtoId<ShaderPrototype> GreyEffect = "Greyscale";

    private readonly AnimatedTextureRect? _film;
    private readonly RulesVhsPanel _monitor;
    private ShaderInstance? _grey;
    private ShaderInstance? _originalShader;

    public RulesVideoFrame(Control picture, Func<bool> reducedMotion)
    {
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        var resources = IoCManager.Resolve<IResourceCache>();
        foreach (var child in picture.Children)
        {
            if (child is AnimatedTextureRect film)
            {
                _film = film;
                break;
            }
        }

        if (_film != null)
            _film.DisplayRect.Stretch = TextureRect.StretchMode.KeepAspectCovered;

        var screen = new ScreenContents(picture, new PlaybackDisplay(_film, resources));
        _monitor = new RulesVhsPanel(screen,
            () => !reducedMotion() && _film is { VisibleInTree: true });
        AddChild(_monitor);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _monitor.Measure(availableSize);
        return Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var padding = 1f / MathF.Max(UIScale, 0.01f);
        var available = Vector2.Max(Vector2.Zero, finalSize - new Vector2(padding * 2f));
        var width = MathF.Min(available.X, available.Y * MonitorAspect);
        var size = new Vector2(width, width / MonitorAspect);
        _monitor.Arrange(UIBox2.FromDimensions((finalSize - size) * 0.5f, size));
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_monitor.PixelWidth <= 0 || _monitor.PixelHeight <= 0)
            return;

        var border = Vector2.One;
        var origin = (Vector2) _monitor.PixelPosition;
        var size = (Vector2) _monitor.PixelSize;
        handle.DrawRect(UIBox2.FromDimensions(origin - border, size + border * 2f), LobbyPalette.Border);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (_film == null || _grey != null ||
            !IoCManager.Resolve<IPrototypeManager>().TryIndex(GreyEffect, out var prototype))
            return;

        try
        {
            _grey = prototype.InstanceUnique();
            _originalShader = _film.DisplayRect.ShaderOverride;
            _film.DisplayRect.ShaderOverride = _grey;
        }
        catch (Exception exception)
        {
            _grey?.Dispose();
            _grey = null;
            UserInterfaceManager.ControlSawmill.Warning($"Rules footage greyscale unavailable: {exception.Message}");
        }
    }

    protected override void ExitedTree()
    {
        if (_film != null && _grey != null && ReferenceEquals(_film.DisplayRect.ShaderOverride, _grey))
            _film.DisplayRect.ShaderOverride = _originalShader;

        _grey?.Dispose();
        _grey = null;
        _originalShader = null;
        base.ExitedTree();
    }

    private sealed class ScreenContents : Control
    {
        private readonly Control _picture;
        private readonly Control _display;

        public ScreenContents(Control picture, Control display)
        {
            _picture = picture;
            _display = display;
            MouseFilter = MouseFilterMode.Ignore;
            RectClipContent = true;
            AddChild(picture);
            AddChild(display);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            _picture.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
            _display.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
            return finalSize;
        }
    }

    private sealed class PlaybackDisplay : Control
    {
        private readonly AnimatedTextureRect? _film;
        private readonly Font _font;
        private readonly Dictionary<Texture, double> _frameTimes = new(ReferenceEqualityComparer.Instance);
        private readonly Vector2[] _playArrow = new Vector2[3];

        public PlaybackDisplay(AnimatedTextureRect? film, IResourceCache resources)
        {
            _film = film;
            MouseFilter = MouseFilterMode.Ignore;
            RectClipContent = true;
            _font = new VectorFont(resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf"), 14);
            if (film == null || !resources.TryGetResource<RSIResource>(Footage, out var clip) ||
                !clip.RSI.TryGetState("loop", out var state))
                return;

            double elapsed = 0;
            for (var i = 0; i < state.DelayCount; i++)
            {
                _frameTimes.TryAdd(state.GetFrame(film.RsiDirection, i), elapsed);
                elapsed += state.GetDelay(i);
            }
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (_film is not { VisibleInTree: true } || _film.DisplayRect.Texture is not { } frame ||
                PixelWidth < 80 || PixelHeight < 44)
                return;

            var scale = Math.Clamp(PixelWidth / 512f, 0.57f, 1.6f);
            var pad = MathF.Max(4f, PixelWidth * 0.033f);
            var line = _font.GetLineHeight(scale);
            var top = pad;
            var bottom = PixelHeight - pad - line;
            var tint = Color.FromHex("#F1F1F1");

            Write(handle, "PLAY", new Vector2(pad, top), scale, tint);
            var arrowX = pad + handle.GetDimensions(_font, "PLAY", scale).X + 4f * scale;
            var arrowY = top + line * 0.52f;
            _playArrow[0] = new Vector2(arrowX, arrowY - 4f * scale);
            _playArrow[1] = new Vector2(arrowX + 7f * scale, arrowY);
            _playArrow[2] = new Vector2(arrowX, arrowY + 4f * scale);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _playArrow, tint);

            WriteRight(handle, "SP", PixelWidth - pad, top, scale, tint);
            Write(handle, "ИНСТРУКТАЖ", new Vector2(pad, bottom), scale, tint);

            if (_frameTimes.TryGetValue(frame, out var elapsed))
            {
                var second = (int) Math.Floor(elapsed + 0.0001);
                var timecode = $"{second / 3600:00}:{second / 60 % 60:00}:{second % 60:00}";
                WriteRight(handle, timecode, PixelWidth - pad, bottom, scale, tint);
            }
        }

        private void WriteRight(DrawingHandleScreen handle, string text, float right, float y, float scale, Color tint)
        {
            var width = handle.GetDimensions(_font, text, scale).X;
            Write(handle, text, new Vector2(right - width, y), scale, tint);
        }

        private void Write(DrawingHandleScreen handle, string text, Vector2 position, float scale, Color tint)
        {
            handle.DrawString(_font, position + new Vector2(1f, 1f), text, scale, Color.Black.WithAlpha(0.62f));
            handle.DrawString(_font, position, text, scale, tint);
        }
    }
}
