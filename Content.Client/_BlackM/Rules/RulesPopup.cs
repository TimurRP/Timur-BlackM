using System.Numerics;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Content.Client.Parallax;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.UserInterface.RichText;
using Content.Shared.CCVar;
using Content.Shared.Guidebook;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Rules;

public sealed partial class BlackMRulesPopup : Control, ILinkClickHandler
{
    public static readonly ProtoId<GuideEntryPrototype> GuideId = "BlackMRules";

    private static readonly (ProtoId<GuideEntryPrototype>? Guide, string Title)[] Pages =
    [
        (GuideId, "blackm-rules-welcome-title"),
        ("BlackMRule0", "blackm-rules-page-briefing"),
        ("BlackMRule2", "blackm-rules-rules-title"),
        (null, "blackm-rules-settings-title"),
    ];

    private static readonly SpriteSpecifier.Rsi SharedVideo = new(
        new ResPath("/Textures/_BlackM/RulesBriefing/current.rsi"), "loop");

    private const float CloseDuration = 0.32f;
    private const int MediaGap = 16;
    private const float MediaAspect = 4f / 3f;
    private const float ReadingAspect = MediaAspect * 2f / 3f;
    private const float SettingsCompactWidth = 1100f;
    private const float SettingsPhotoWidth = 871f;
    private static readonly Color Ink = LobbyPalette.OnAccent;
    private static readonly Color Paper = LobbyPalette.Panel;
    private static readonly Color White = LobbyPalette.Accent;
    private static readonly Color Muted = Color.FromHex("#929292");
    private static readonly Color Line = LobbyPalette.Border;

    [Dependency] private DocumentParsingManager _parser = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _config = default!;

    public event Action? OnQuitPressed;
    public event Action<bool>? OnAcceptPressed;

    private readonly BlackMRulesTypography _typography;
    private readonly ParallaxControl _backdrop;
    private readonly Control _window;
    private readonly BoxContainer _body;
    private readonly Control _mediaPane;
    private readonly VideoPane _videoPane;
    private readonly PageTransitionPanel _pageMotion;
    private readonly Control _documentHost;
    private readonly Label _title;
    private readonly Label _pageNumber;
    private readonly Label _wait;
    private readonly ProgressBar _progress;
    private readonly Button _previous;
    private readonly Button _quit;
    private readonly Button _next;
    private readonly Button _accept;

    private readonly float _duration;
    private float _remaining;
    private int _shownSecond = -1;
    private int _page = -1;
    private bool _accepted;
    private BlackMRulesSignatureSheet? _signature;
    private float _closeProgress = 1f;

    internal bool IsAnimatingClose => _accepted && _closeProgress < 1f;
    internal bool ReadyToClose => _accepted && _closeProgress >= 1f;
    private bool ReducedMotion => _config.GetCVar(CCVars.ReducedMotion);

    public BlackMRulesPopup(float seconds)
    {
        IoCManager.InjectDependencies(this);
        _duration = _remaining = float.IsFinite(seconds) ? Math.Max(0f, seconds) : 75f;
        MouseFilter = MouseFilterMode.Stop;

        _typography = new BlackMRulesTypography(_resources);

        _backdrop = new ParallaxControl
        {
            ParallaxPrototype = "BlackM",
            SpeedX = 12,
            SpeedY = 5,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_backdrop);

        _videoPane = CreateVideoPane();
        _mediaPane = new RulesVideoFrame(_videoPane, () => ReducedMotion);

        _title = new Label { FontOverride = _typography.Title, FontColorOverride = White, ClipText = true };
        _pageNumber = new Label { FontOverride = _typography.Interface, FontColorOverride = Muted, Align = Label.AlignMode.Right };
        _documentHost = new Control { HorizontalExpand = true, VerticalExpand = true };

        _wait = new Label { FontOverride = _typography.Interface, FontColorOverride = Muted, ClipText = true };
        _progress = new ProgressBar
        {
            MinHeight = 3,
            MaxValue = 1,
            BackgroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Line },
            ForegroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = White },
        };
        _previous = new AdmissionButton(Loc.GetString("blackm-rules-previous"), _typography.Interface, ButtonAppearance.Back)
        {
            MinWidth = 92,
            MinHeight = 34,
        };
        _quit = new AdmissionButton(Loc.GetString("ui-escape-quit"), _typography.Interface, ButtonAppearance.Exit)
        {
            MinWidth = 92,
            MinHeight = 34,
        };
        _next = new AdmissionButton(Loc.GetString("blackm-rules-continue"), _typography.Action);
        _accept = new AdmissionButton(Loc.GetString("ui-rules-accept"), _typography.Action);

        _previous.OnPressed += _ => GoBack();
        _next.OnPressed += _ => ShowPage(_page + 1);
        _accept.OnPressed += _ => AcceptOrSign();
        _quit.OnPressed += _ =>
        {
            if (!_accepted && _page == 0 && _signature == null)
                OnQuitPressed?.Invoke();
        };

        var actions = Column(8);
        actions.AddChild(new BoxContainer
        {
            SeparationOverride = 8,
            Children = { _previous, new Control { HorizontalExpand = true } },
        });
        actions.AddChild(_wait);
        actions.AddChild(_progress);
        actions.AddChild(new Control { MinHeight = 50, Children = { _next, _accept } });

        var text = Column(16);
        text.AddChild(new BoxContainer
        {
            SeparationOverride = 8,
            Children = { _quit, new Control { HorizontalExpand = true }, _pageNumber },
        });
        text.AddChild(_title);
        text.AddChild(_documentHost);
        _pageMotion = new PageTransitionPanel(text);
        var reading = Column(12);
        reading.AddChild(_pageMotion);
        reading.AddChild(actions);

        _body = new BoxContainer { VerticalExpand = true, SeparationOverride = MediaGap };
        _body.AddChild(_mediaPane);

        var readingStyle = BoxStyle(Paper, new Thickness(30, 24, 30, 22));
        readingStyle.BorderColor = Line;
        readingStyle.BorderThickness = new Thickness(1);
        var readingPanel = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = readingStyle,
            Children = { reading },
        };
        _body.AddChild(new RulesVhsPanel(readingPanel,
            () => _page >= 0 && !_accepted && !ReducedMotion));
        _window = new Control
        {
            RectClipContent = true,
            Children = { _body },
        };
        AddChild(_window);
        ShowPage(0);
        UpdateCountdown();
    }

    public void HandleClick(string link)
    {
        for (var i = 0; i < Pages.Length; i++)
        {
            if (Pages[i].Guide is { } guide && guide.Id == link)
            {
                ShowPage(i);
                return;
            }
        }
    }

    private void ShowPage(int index)
    {
        if (_accepted || _signature != null || (uint) index >= Pages.Length || _page == index)
            return;

        var outgoing = _page;
        _page = index;
        InvalidateMeasure();
        var page = Pages[index];
        _title.Text = Loc.GetString(page.Title);
        _pageNumber.Text = Loc.GetString("blackm-rules-page-count", ("page", index + 1), ("total", Pages.Length));
        _previous.Disabled = index == 0;
        _quit.Visible = index == 0;
        var last = index == Pages.Length - 1;
        _next.Disabled = last;
        _next.Visible = !last;
        _accept.Visible = last;
        var document = Column(12);
        if (page.Guide is { } guide)
        {
            _parser.TryAddMarkup(document, guide);
            if (document.ChildCount == 1 && document.GetChild(0) is Document doc)
                _typography.Format(doc, showIntroduction: index == 1);
        }
        else
        {
            document.AddChild(new SettingsGuidePage());
        }

        _documentHost.Children.Clear();
        _documentHost.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { document },
        });

        if (outgoing >= 0 && !ReducedMotion)
            _pageMotion.Start(Math.Sign(index - outgoing));
        else
            _pageMotion.Finish();
    }

    private VideoPane CreateVideoPane()
    {
        if (_resources.TryGetResource<RSIResource>(SharedVideo.RsiPath, out var clip) &&
            clip.RSI.TryGetState(SharedVideo.RsiState, out _))
        {
            var film = new AnimatedTextureRect { MouseFilter = MouseFilterMode.Ignore };
            film.DisplayRect.Stretch = TextureRect.StretchMode.KeepAspectCovered;
            film.DisplayRect.CanShrink = true;
            film.DisplayRect.MouseFilter = MouseFilterMode.Ignore;
            film.SetFromSpriteSpecifier(SharedVideo);
            return new VideoPane(film);
        }

        return new VideoPane(new Label
        {
            Text = Loc.GetString("blackm-rules-feed-unavailable"),
            FontColorOverride = Muted,
            Align = Label.AlignMode.Center,
            VerticalAlignment = VAlignment.Center,
        });
    }

    private sealed class PageTransitionPanel : Control
    {
        private const float Duration = 0.22f;
        private const float Travel = 26f;
        private readonly Control _content;
        private float _time = Duration;
        private int _direction;

        public PageTransitionPanel(Control content)
        {
            _content = content;
            RectClipContent = true;
            VerticalExpand = true;
            HorizontalExpand = true;
            AddChild(content);
        }

        public void Start(int direction)
        {
            _direction = direction;
            _time = 0f;
            Apply();
        }

        public void Update(float delta, bool reduceMotion)
        {
            if (_time >= Duration)
                return;

            _time = reduceMotion ? Duration : Math.Min(Duration, _time + delta);
            Apply();
        }

        public void Finish()
        {
            if (_time >= Duration)
                return;

            _time = Duration;
            Apply();
        }

        private float Offset
        {
            get
            {
                var remaining = 1f - _time / Duration;
                return _direction * Travel * remaining * remaining * remaining;
            }
        }

        private void Apply()
        {
            _content.Modulate = Color.White.WithAlpha(1f - 0.60f * (Math.Abs(Offset) / Travel));
            InvalidateArrange();
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            _content.Arrange(UIBox2.FromDimensions(new Vector2(Offset, 0f), finalSize));
            return finalSize;
        }
    }


    private sealed class VideoPane : Control
    {
        private static readonly Color GlassDark = LobbyPalette.Panel;
        private static readonly Color Phosphor = LobbyPalette.Accent;
        private readonly Control _content;
        private Texture? _closingFrame;

        public float Shutoff { get; set; }

        public VideoPane(Control content)
        {
            _content = content;
            RectClipContent = true;
            MouseFilter = MouseFilterMode.Ignore;
            AddChild(content);
        }

        public void BeginShutoff()
        {
            _closingFrame = (_content as AnimatedTextureRect)?.DisplayRect.Texture;
            _content.Visible = false;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            handle.DrawRect(PixelSizeBox, GlassDark);
            if (_content.Visible || Shutoff >= 1f || PixelWidth <= 0 || PixelHeight <= 0)
                return;

            var squash = SmoothStep(Shutoff / 0.57f);
            var collapse = SmoothStep((Shutoff - 0.51f) / 0.49f);
            var screen = (Vector2) PixelSize;
            var height = Math.Max(1f, screen.Y * (1f - squash));
            var remaining = Math.Max(1f, screen.X * (1f - collapse));
            var size = new Vector2(remaining, height);
            var rect = UIBox2.FromDimensions((screen - size) * 0.5f, size);

            if (_closingFrame is { } frame)
            {
                var source = (Vector2) frame.Size;
                var scale = Math.Max(screen.X / source.X, screen.Y / source.Y);
                var cropSize = screen / scale;
                var region = UIBox2.FromDimensions((source - cropSize) * 0.5f, cropSize);
                handle.DrawTextureRectRegion(frame, rect, region, Color.White.WithAlpha(1f - collapse));
            }

            var glow = 0.42f * SmoothStep((Shutoff - 0.38f) / 0.20f) * (1f - collapse);
            if (glow > 0f)
            {
                var lineSize = new Vector2(remaining, Math.Min(2f * UIScale, height));
                handle.DrawRect(UIBox2.FromDimensions((screen - lineSize) * 0.5f, lineSize), Phosphor.WithAlpha(glow));
            }
        }
    }

    private static float SmoothStep(float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return amount * amount * (3f - 2f * amount);
    }


    private void GoBack()
    {
        if (_accepted)
            return;

        if (_signature == null)
        {
            ShowPage(_page - 1);
            return;
        }

        var sheet = _signature;
        _signature = null;
        SetSignatureStyle(false);
        sheet.Orphan();
        foreach (var child in _documentHost.Children)
            child.Visible = true;

        _title.Text = Loc.GetString(Pages[_page].Title);
        _accept.Text = Loc.GetString("ui-rules-accept");
        _accept.Disabled = false;
        _wait.Visible = true;
        _progress.Visible = true;
        if (!ReducedMotion)
            _pageMotion.Start(-1);
    }

    private void AcceptOrSign()
    {
        if (_accepted || _page != Pages.Length - 1 || _remaining > 0f)
            return;

        if (_signature != null)
        {
            BeginAcceptance();
            return;
        }

        _pageMotion.Finish();
        foreach (var child in _documentHost.Children)
            child.Visible = false;

        var sheet = new BlackMRulesSignatureSheet(_resources, _typography, ReducedMotion);
        _signature = sheet;
        SetSignatureStyle(true);
        sheet.MarkChanged += () =>
        {
            if (_signature == sheet)
                _accept.Disabled = _accepted || !sheet.HasMark;
        };
        sheet.OnKeyboardConfirm += BeginAcceptance;
        _title.Text = Loc.GetString("blackm-rules-sign-title");
        _accept.Text = Loc.GetString("blackm-rules-sign-confirm");
        _accept.Disabled = true;
        _wait.Visible = false;
        _progress.Visible = false;
        _documentHost.AddChild(sheet);
        if (sheet.IsInsideTree)
            sheet.GrabKeyboardFocus();
    }

    private void BeginAcceptance()
    {
        if (_accepted || _page != Pages.Length - 1 || _remaining > 0f || _signature is not { HasMark: true } sheet)
            return;

        _accepted = true;
        sheet.Lock();
        _accept.Disabled = true;
        _previous.Disabled = true;
        _pageMotion.Finish();
        if (!ReducedMotion)
        {
            _closeProgress = 0f;
            _videoPane.BeginShutoff();
        }

        OnAcceptPressed?.Invoke(false);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var delta = Math.Max(0f, args.DeltaSeconds);
        if (_remaining > 0f)
        {
            _remaining = Math.Max(0f, _remaining - delta);
            UpdateCountdown();
        }

        var reduced = ReducedMotion;
        _pageMotion.Update(delta, reduced);
        _signature?.AdvanceEntrance(delta, reduced);
        if (!IsAnimatingClose)
            return;

        _closeProgress = reduced ? 1f : Math.Min(1f, _closeProgress + delta / CloseDuration);
        _videoPane.Shutoff = _closeProgress;
        _window.Modulate = Color.White.WithAlpha(1f - 0.72f * SmoothStep((_closeProgress - 0.48f) / 0.52f));

    }


    private void UpdateCountdown()
    {
        _progress.Value = _duration <= 0f ? 1f : 1f - _remaining / _duration;
        var wholeSeconds = (int) MathF.Ceiling(_remaining);
        if (wholeSeconds == _shownSecond)
            return;

        _shownSecond = wholeSeconds;
        _accept.Disabled = wholeSeconds > 0;
        _wait.Text = wholeSeconds > 0
            ? Loc.GetString("blackm-rules-countdown-compact", ("seconds", wholeSeconds))
            : Loc.GetString("blackm-rules-ready");
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = WindowSize(availableSize);
        var settingsPage = ShowingSettings;
        var compact = size.X < (settingsPage ? SettingsCompactWidth : 740f);
        _body.Orientation = compact ? BoxContainer.LayoutOrientation.Vertical : BoxContainer.LayoutOrientation.Horizontal;
        _mediaPane.MinWidth = compact ? 0f : size.Y * MediaAspect;
        var mediaFraction = settingsPage ? 0.40f : _signature != null && size.Y < 560f ? 0.21f : 0.34f;
        _mediaPane.MinHeight = compact ? Math.Clamp(size.Y * mediaFraction, 56f, settingsPage ? 280f : 210f) : 0f;

        _backdrop.Measure(availableSize);
        _window.Measure(size);
        return Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var size = WindowSize(finalSize);
        _backdrop.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        _window.Arrange(UIBox2.FromDimensions((finalSize - size) * 0.5f, size));
        return finalSize;
    }

    private bool ShowingSettings => _page == Pages.Length - 1 && _signature == null;

    private Vector2 WindowSize(Vector2 size)
    {
        var height = Math.Clamp(size.Y - (size.Y >= 660f ? 94f : 20f), 0f, 655f);
        if (ShowingSettings)
        {
            var scale = MathF.Max(UIScale, 0.25f);
            var readingWidth = MathF.Max(960f, SettingsPhotoWidth / scale + 96f);
            var availableWidth = MathF.Max(0f, size.X - (size.X >= 1000f ? 96f : 46f));
            var settingsWidth = MathF.Min(availableWidth, height * MediaAspect + MediaGap + readingWidth);
            if (settingsWidth < SettingsCompactWidth)
                return new Vector2(settingsWidth, height);

            var readingFloor = MathF.Min(760f / scale, settingsWidth * 0.62f);
            var minimumReading = MathF.Min(readingWidth, MathF.Max(readingFloor, MathF.Max(520f, settingsWidth * 0.5f)));
            height = MathF.Min(height, (settingsWidth - MediaGap - minimumReading) / MediaAspect);
            return new Vector2(settingsWidth, height);
        }

        var width = Math.Clamp(size.X - (size.X >= 1000f ? 96f : 46f), 0f, 1500f);
        if (width < 740f)
            return new Vector2(width, height);

        height = MathF.Min(height, (width - MediaGap) / (MediaAspect + ReadingAspect));
        width = MathF.Max(740f, height * (MediaAspect + ReadingAspect) + MediaGap);
        return new Vector2(width, height);
    }

    private static BoxContainer Column(int gap)
        => new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };


    private void SetSignatureStyle(bool signing)
    {
        _title.Align = signing ? Label.AlignMode.Center : Label.AlignMode.Left;
        InvalidateMeasure();
    }

    private static StyleBoxFlat BoxStyle(Color color, Thickness margin)
        => new()
        {
            BackgroundColor = color,
            ContentMarginLeftOverride = margin.Left,
            ContentMarginRightOverride = margin.Right,
            ContentMarginTopOverride = margin.Top,
            ContentMarginBottomOverride = margin.Bottom,
        };

    private enum ButtonAppearance
    {
        Primary,
        Back,
        Exit,
    }

    private sealed class AdmissionButton : Button
    {
        private readonly ButtonAppearance _appearance;

        public AdmissionButton(string text, Font font, ButtonAppearance appearance = ButtonAppearance.Primary)
        {
            _appearance = appearance;
            Text = text;
            ClipText = true;
            Label.FontOverride = font;
            ModulateSelfOverride = Color.White;
            MinHeight = 50;
            DrawModeChanged();
        }

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();

            var background = _appearance switch
            {
                ButtonAppearance.Exit => DrawMode switch
                {
                    DrawModeEnum.Hover => LobbyPalette.Field,
                    DrawModeEnum.Pressed => LobbyPalette.Raised,
                    _ => Color.Transparent,
                },
                ButtonAppearance.Back => DrawMode switch
                {
                    DrawModeEnum.Hover => LobbyPalette.Hover,
                    DrawModeEnum.Pressed => LobbyPalette.Raised,
                    DrawModeEnum.Disabled => LobbyPalette.Raised,
                    _ => LobbyPalette.Field,
                },
                _ => DrawMode switch
                {
                    DrawModeEnum.Hover => Color.White,
                    DrawModeEnum.Pressed => Color.FromHex("#D7D7D7"),
                    DrawModeEnum.Disabled => LobbyPalette.Field,
                    _ => White,
                },
            };

            var style = BoxStyle(background, new Thickness(10, 5));
            if (_appearance == ButtonAppearance.Exit)
            {
                style.BorderColor = Disabled ? Line : White;
                style.BorderThickness = new Thickness(1);
            }

            StyleBoxOverride = style;
            if (Label != null)
                Label.FontColorOverride = Disabled ? LobbyPalette.DisabledText : _appearance == ButtonAppearance.Primary ? Ink : White;
        }
    }
}
