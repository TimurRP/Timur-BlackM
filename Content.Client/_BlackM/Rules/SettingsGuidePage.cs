using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Rules;

public sealed partial class SettingsGuidePage : BoxContainer
{
    private const string PhotoRoot = "/Textures/_BlackM/Rules/SettingsGuide/";

    private readonly IResourceCache _resources;
    private readonly Font _heading;
    private readonly Font _caption;
    private readonly Stylesheet _bodySheet;

    public SettingsGuidePage()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 7;
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Ignore;

        _resources = IoCManager.Resolve<IResourceCache>();
        var regular = _resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf");
        var semibold = _resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf");
        _heading = new VectorFont(semibold, 15);
        _caption = new VectorFont(semibold, 13);
        _bodySheet = TextSheet(new VectorFont(regular, 13));

        AddChild(Paragraph("blackm-rules-settings-intro"));
        AddChild(Photo("settings-overview.png"));

        AddChild(Heading("blackm-rules-settings-chat-title"));
        AddChild(Paragraph("blackm-rules-settings-chat-description"));
        AddChild(Photo("chat-mode-classic.png"));
        AddChild(new ChatComparison(
            CaptionedPhoto("blackm-rules-settings-mode-modern", "chat-modern.png"),
            CaptionedPhoto("blackm-rules-settings-mode-classic", "chat-classic.png")));

        AddChild(Heading("blackm-rules-settings-radio-title"));
        AddChild(Paragraph("blackm-rules-settings-radio-description"));
        AddChild(Photo("radio-placement.png"));

        AddChild(Heading("blackm-rules-settings-ambient-title"));
        AddChild(Paragraph("blackm-rules-settings-ambient-description"));
        AddChild(Photo("audio-settings.png"));
    }

    private Control CaptionedPhoto(string title, string file)
    {
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 3,
            MouseFilter = MouseFilterMode.Ignore,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString(title),
                    FontOverride = _caption,
                    FontColorOverride = LobbyPalette.Accent,
                    HorizontalExpand = true,
                    ClipText = true,
                    MouseFilter = MouseFilterMode.Ignore,
                },
                Photo(file),
            },
        };
    }

    private Control Photo(string file)
    {
        if (_resources.TryGetResource<TextureResource>(new ResPath(PhotoRoot + file), out var resource))
            return new FittedPhoto(resource.Texture);

        return new Label
        {
            Text = file,
            FontOverride = _caption,
            FontColorOverride = LobbyPalette.Muted,
            ClipText = true,
            HorizontalAlignment = HAlignment.Left,
            MouseFilter = MouseFilterMode.Ignore,
        };
    }

    private Control Heading(string key)
    {
        return new Label
        {
            Text = Loc.GetString(key),
            FontOverride = _heading,
            FontColorOverride = LobbyPalette.Accent,
            Margin = new Thickness(0, 5, 0, 0),
            ClipText = true,
            HorizontalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
        };
    }

    private RichTextLabel Paragraph(string key)
    {
        var label = new RichTextLabel
        {
            Stylesheet = _bodySheet,
            LineHeightScale = 1.13f,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Top,
            MouseFilter = MouseFilterMode.Ignore,
        };
        label.SetMessage(Loc.GetString(key), LobbyPalette.Muted);
        return label;
    }

    private static Stylesheet TextSheet(Font font) => new(
    [
        Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, font),
    ]);

    private sealed class ChatComparison : Container
    {
        private const float Gap = 9f;
        private const float NativeWidth = 871f;
        private readonly Control _modern;
        private readonly Control _classic;

        public ChatComparison(Control modern, Control classic)
        {
            _modern = modern;
            _classic = classic;
            HorizontalExpand = true;
            MouseFilter = MouseFilterMode.Ignore;
            AddChild(modern);
            AddChild(classic);
        }

        private bool SideBySide(float width)
            => (width - Gap) * UIScale >= 2f * (NativeWidth + 1f);

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var width = float.IsFinite(availableSize.X)
                ? MathF.Max(0f, availableSize.X)
                : (NativeWidth + 1f) / UIScale * 2f + Gap;
            var beside = SideBySide(width);
            var columnWidth = beside ? (width - Gap) / 2f : width;
            var limit = new Vector2(columnWidth, float.PositiveInfinity);
            _modern.Measure(limit);
            _classic.Measure(limit);
            var height = beside
                ? MathF.Max(_modern.DesiredSize.Y, _classic.DesiredSize.Y)
                : _modern.DesiredSize.Y + Gap + _classic.DesiredSize.Y;
            return new Vector2(width, height);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            if (SideBySide(finalSize.X))
            {
                var columnWidth = (finalSize.X - Gap) / 2f;
                var size = new Vector2(columnWidth, finalSize.Y);
                _modern.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                _classic.Arrange(UIBox2.FromDimensions(new Vector2(columnWidth + Gap, 0f), size));
            }
            else
            {
                var firstHeight = MathF.Min(_modern.DesiredSize.Y, finalSize.Y);
                _modern.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(finalSize.X, firstHeight)));
                var secondHeight = MathF.Max(0f, finalSize.Y - firstHeight - Gap);
                _classic.Arrange(UIBox2.FromDimensions(new Vector2(0f, firstHeight + Gap),
                    new Vector2(finalSize.X, secondHeight)));
            }

            return finalSize;
        }
    }

    private sealed class FittedPhoto : Control
    {
        private readonly Texture _texture;

        public FittedPhoto(Texture texture)
        {
            _texture = texture;
            HorizontalAlignment = HAlignment.Left;
            MouseFilter = MouseFilterMode.Ignore;
            RectClipContent = true;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var availablePixels = float.IsFinite(availableSize.X)
                ? MathF.Max(0f, availableSize.X * UIScale)
                : _texture.Width + 1f;
            var width = MathF.Min(_texture.Width, MathF.Floor(availablePixels));
            if (width <= 0f)
                return Vector2.Zero;

            var height = MathF.Ceiling(width * _texture.Height / _texture.Width);
            return new Vector2(MathF.Min(availablePixels, width + 1f), height + 1f) / UIScale;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (PixelWidth <= 0 || PixelHeight <= 0)
                return;

            var nativeSize = new Vector2(_texture.Width, _texture.Height);
            var scale = MathF.Min(1f, MathF.Min(PixelWidth / nativeSize.X, PixelHeight / nativeSize.Y));
            var size = nativeSize * scale;
            handle.DrawTextureRect(_texture, UIBox2.FromDimensions(Vector2.Zero, size));
        }
    }
}
