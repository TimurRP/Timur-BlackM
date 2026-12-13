using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Radio;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Radio;

public sealed class MusicRadioWindow : FancyWindow
{
    public event Action? OnTogglePlaying;
    public event Action? OnPrevTrack;
    public event Action? OnNextTrack;
    public event Action<int>? OnTrackSelected;

    private readonly Button _prevButton = Command("PrevButton", "music-radio-ui-back", "music-radio-ui-prev");
    private readonly Button _nextButton = Command("NextButton", "music-radio-ui-forward", "music-radio-ui-next");
    private readonly Button _playButton = Command("PlayButton", "music-radio-ui-start", "music-radio-ui-play");
    private readonly Label _status = new() { Name = "PlaybackStatus", StyleClasses = { StyleClass.LabelHeading } };
    private readonly Label _position = new() { StyleClasses = { StyleClass.LabelSubText } };
    private readonly RichTextLabel _current = new() { Name = "CurrentTrack" };
    private readonly RichTextLabel _next = new();
    private readonly BoxContainer _upNext = Column(4);
    private readonly LineEdit _search = new() { Name = "Search", PlaceHolder = Loc.GetString("music-radio-ui-search") };
    private readonly BoxContainer _tracks = Column(5);
    private readonly ScrollContainer _scroll = new() { VerticalExpand = true, HScrollEnabled = false };
    private readonly Label _noResults = new()
    {
        Text = Loc.GetString("music-radio-ui-no-results"),
        StyleClasses = { StyleClass.LabelWeak },
        Visible = false,
    };

    public MusicRadioWindow()
    {
        Title = Loc.GetString("music-radio-ui-title");
        MinSize = new Vector2(600, 315);
        SetSize = new Vector2(690, 410);

        var selector = Column(5);
        selector.SetWidth = 254;
        selector.AddChild(new Label { Text = Loc.GetString("music-radio-ui-frequencies"), StyleClasses = { StyleClass.LabelKeyText } });
        selector.AddChild(_search);
        selector.AddChild(_noResults);
        _tracks.Name = "Tracks";
        _scroll.AddChild(_tracks);
        selector.AddChild(_scroll);
        _search.OnTextChanged += _ =>
        {
            Filter();
            _scroll.VScroll = _scroll.VScrollTarget = 0;
        };

        var sprites = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();
        var radio = IoCManager.Resolve<IPrototypeManager>().Index(new ProtoId<EntityPrototype>("MusicRadio"));
        var header = Column(3);
        header.VerticalAlignment = VAlignment.Center;
        header.HorizontalExpand = true;
        header.AddChild(_status);
        header.AddChild(_position);
        var icon = new TextureRect
        {
            Texture = sprites.GetPrototypeIcon(radio).Default,
            SetSize = new Vector2(64),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
        };

        var details = Column(10);
        details.AddChild(new BoxContainer { SeparationOverride = 10, Children = { icon, header } });
        details.AddChild(Divider());
        details.AddChild(_current);
        _upNext.AddChild(Divider());
        _upNext.AddChild(new Label { Text = Loc.GetString("music-radio-ui-next"), StyleClasses = { StyleClass.LabelWeak } });
        _upNext.AddChild(_next);
        details.AddChild(_upNext);

        var page = Column(10);
        page.Margin = new Thickness(12, 10);
        page.AddChild(new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { details } });
        page.AddChild(Divider());
        page.AddChild(new BoxContainer { SeparationOverride = 6, Children = { _prevButton, _playButton, _nextButton } });
        var panel = new PanelContainer { HorizontalExpand = true, StyleClasses = { StyleClass.PanelDark }, Children = { page } };
        ContentsContainer.AddChild(new BoxContainer
        {
            Margin = new Thickness(10, 8, 10, 10),
            SeparationOverride = 10,
            Children = { selector, panel },
        });

        _prevButton.OnPressed += _ => OnPrevTrack?.Invoke();
        _playButton.OnPressed += _ => OnTogglePlaying?.Invoke();
        _nextButton.OnPressed += _ => OnNextTrack?.Invoke();
        UpdateState(new MusicRadioBoundUserInterfaceState([], -1, false));
    }

    public void UpdateState(MusicRadioBoundUserInterfaceState state)
    {
        var names = state.TrackNames;
        var current = state.CurrentTrack;
        var hasTrack = current >= 0 && current < names.Count;
        _current.SetMessage(hasTrack ? names[current] : Loc.GetString("music-radio-ui-empty"));
        _position.Visible = hasTrack;
        if (hasTrack)
            _position.Text = Loc.GetString("music-radio-ui-position", ("index", current + 1), ("count", names.Count));

        _status.Text = Loc.GetString(state.Playing ? "music-radio-ui-playing" : "music-radio-ui-stopped");
        _upNext.Visible = hasTrack && names.Count > 1;
        if (_upNext.Visible)
            _next.SetMessage(names[(current + 1) % names.Count]);

        _search.Editable = names.Count > 0;
        _prevButton.Disabled = _nextButton.Disabled = names.Count == 0;
        _playButton.Disabled = !hasTrack && !state.Playing;
        _playButton.Text = Loc.GetString(state.Playing ? "music-radio-ui-off" : "music-radio-ui-start");
        _playButton.ToolTip = Loc.GetString(state.Playing ? "music-radio-ui-stop" : "music-radio-ui-play");

        if (_tracks.ChildCount != names.Count)
        {
            _tracks.RemoveAllChildren();
            for (var i = 0; i < names.Count; i++)
            {
                var index = i;
                var card = new TrackButton(index);
                card.OnPressed += _ => OnTrackSelected?.Invoke(index);
                _tracks.AddChild(card);
            }
        }

        for (var i = 0; i < names.Count; i++)
        {
            var card = (TrackButton) _tracks.GetChild(i);
            card.SetTrack(names[i]);
            card.Pressed = i == current;
        }
        Filter();
    }

    private void Filter()
    {
        var query = _search.Text.Trim();
        var any = false;
        foreach (TrackButton card in _tracks.Children)
        {
            card.Visible = card.TrackName.Contains(query, StringComparison.OrdinalIgnoreCase);
            any |= card.Visible;
        }
        _noResults.Visible = !any && _tracks.ChildCount > 0;
    }

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
    };

    private static Separator Divider() => new() { StyleClasses = { StyleClass.LowDivider } };

    private static Button Command(string name, string label, string tip) => new()
    {
        Name = name,
        Text = Loc.GetString(label),
        TextAlign = Label.AlignMode.Center,
        ToolTip = Loc.GetString(tip),
        MinHeight = 36,
        HorizontalExpand = true,
    };

    private sealed class TrackButton : ContainerButton
    {
        private static readonly StyleBoxFlat Normal = new(Color.FromHex("#232328"));
        private static readonly StyleBoxFlat Hover = new(Color.FromHex("#303036"));
        private static readonly StyleBoxFlat Selected = new(Color.FromHex("#3A3A42"))
        {
            BorderColor = Color.FromHex("#CACAD0"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 0,
        };

        private readonly Label _title = new() { ClipText = true, StyleClasses = { StyleClass.LabelKeyText } };
        private readonly Label _station = new() { ClipText = true, StyleClasses = { StyleClass.LabelSubText } };
        public string TrackName { get; private set; } = string.Empty;

        public TrackButton(int index)
        {
            MinHeight = 56;
            var number = new Label
            {
                Text = (index + 1).ToString("00"),
                SetWidth = 32,
                Align = Label.AlignMode.Center,
                VerticalAlignment = VAlignment.Center,
                StyleClasses = { StyleClass.LabelWeak },
            };
            var text = Column(2);
            text.VerticalAlignment = VAlignment.Center;
            text.HorizontalExpand = true;
            text.AddChild(_title);
            text.AddChild(_station);
            AddChild(new BoxContainer
            {
                Margin = new Thickness(9, 4),
                SeparationOverride = 10,
                Children = { number, text },
            });
        }

        public void SetTrack(string name)
        {
            if (TrackName == name)
                return;

            TrackName = name;
            ToolTip = name;
            const string separator = " — ";
            var split = name.IndexOf(separator, StringComparison.Ordinal);
            var hasStation = split > 0 && split + separator.Length < name.Length;
            _title.Text = hasStation ? name.Substring(split + separator.Length) : name;
            _station.Visible = hasStation;
            _station.Text = hasStation ? name.Substring(0, split) : string.Empty;
        }

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            StyleBoxOverride = DrawMode switch
            {
                DrawModeEnum.Pressed => Selected,
                DrawModeEnum.Hover => Hover,
                _ => Normal,
            };
        }
    }
}
