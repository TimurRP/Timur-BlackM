using System.Linq;
using System.Numerics;
using Content.Client.Research;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Lathe;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using RndStyle = Content.Client._BlackM.Research.BlackMResearchConsoleTheme;

namespace Content.Client._BlackM.Research;

public sealed partial class BlackMResearchConsoleWindow : FancyWindow
{
    private enum RowState : byte { Ready, Points, Locked, NoAccess, Disconnected, Researched }
    private enum Filter : byte { All, Ready, Locked, Researched }

    private static readonly Color Ready = Color.FromHex("#9EE3BA");
    private static readonly Color Warning = Color.FromHex("#F2C687");
    private static readonly Vector2 DefaultWindowSize = new(1180, 750);
    private static readonly Vector2 LayoutMinimum = new(740, 460);

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly ResearchSystem _research;
    private readonly AccessReaderSystem _access;
    private readonly SharedLatheSystem _lathe;
    private readonly BlackMResearchConsoleIcons _icons;

    private readonly Label _points = Caption(size: 23, semibold: true, color: RndStyle.AccentText);
    private readonly RichTextLabel _specialization;
    private readonly LineEdit _search = new BlackMResearchSearch { Name = "ResearchSearch", HorizontalExpand = true, MinHeight = 36 };
    private readonly OptionButton _discipline = new BlackMResearchOptionButton { Name = "ResearchDiscipline", HorizontalExpand = true, SizeFlagsStretchRatio = 1.6f };
    private readonly OptionButton _filter = new BlackMResearchOptionButton { Name = "ResearchStatusFilter", HorizontalExpand = true };
    private readonly Label _count = Caption(size: 12, color: RndStyle.Muted, expand: false);
    private readonly BoxContainer _list = Column(5);
    private readonly BoxContainer _detail = Column(10);
    private readonly Label _actionCost = Caption(size: 16, semibold: true, color: RndStyle.AccentText);
    private readonly Label _actionBalance = Caption(size: 12, color: RndStyle.Muted);
    private readonly BlackMResearchButton _clear = new() { Name = "ClearResearchSearch", Text = "×", MinWidth = 34, MinHeight = 36, Disabled = true };
    private readonly BlackMResearchButton _researchButton = new()
    {
        Name = "ResearchAction",
        MinHeight = 43,
        MinWidth = 150,
        Disabled = true,
    };
    private readonly ScrollContainer _listScroll;
    private readonly ScrollContainer _detailScroll;
    private readonly BoxContainer _catalogPane;
    private readonly BoxContainer _detailPane;
    private readonly BoxContainer _content;
    private readonly Dictionary<(int Size, bool Semibold), Stylesheet> _richTypography = new();

    private readonly List<Entry> _entries = new();
    private readonly List<string> _disciplineIds = new();
    private readonly Dictionary<string, BlackMResearchRowButton> _rows = new();
    private readonly Dictionary<string, RowState> _states = new();
    private readonly Dictionary<string, int> _tiers = new();
    private EntityUid _console;
    private TechnologyDatabaseComponent? _database;
    private IReadOnlyCollection<ProtoId<TechnologyPrototype>> _unlocked = Array.Empty<ProtoId<TechnologyPrototype>>();
    private string? _selected;
    private string? _activeDiscipline;
    private string? _scrollToSelection;
    private Filter _activeFilter;
    private int _balance;
    private int? _fingerprint;
    private bool _hasAccess;
    private bool _connected;
    private bool _resettingQuery;
    private bool _focusSearch;
    private float _refreshIn;
    private Vector2 _lastViewport;

    private sealed record Entry(TechnologyPrototype Tech, TechDisciplinePrototype Discipline, string Name,
        string DisciplineName, string SearchText);

    public event Action<string>? ResearchRequested;
    public event Action? ServerRequested;

    public BlackMResearchConsoleWindow()
    {
        IoCManager.InjectDependencies(this);
        _research = _entities.System<ResearchSystem>();
        _access = _entities.System<AccessReaderSystem>();
        _lathe = _entities.System<SharedLatheSystem>();
        _icons = new(_prototypes, _entities.System<SpriteSystem>());

        Title = Loc.GetString("blackm-rnd-title");
        RndStyle.Apply(FindControl<Label>("WindowTitle"), 16, semibold: true);
        MinSize = LayoutMinimum;
        SetSize = DefaultWindowSize;

        _specialization = Text(string.Empty, RndStyle.Muted);
        var server = new BlackMResearchButton
        {
            Name = "ResearchServerButton",
            Text = Loc.GetString("blackm-rnd-server"),
            MinHeight = 36,
            MinWidth = 92,
            VerticalAlignment = VAlignment.Center,
        };
        server.OnPressed += _ => ServerRequested?.Invoke();
        var summary = Column(2, Row(10, _points, server), _specialization);
        summary.MinHeight = 58;

        _search.PlaceHolder = Loc.GetString("blackm-rnd-search");
        _search.ToolTip = Loc.GetString("blackm-rnd-search-tip");
        _clear.ToolTip = Loc.GetString("blackm-rnd-clear-search");
        _clear.OnPressed += _ =>
        {
            _search.SetText(string.Empty, invokeEvent: true);
            _search.GrabKeyboardFocus();
        };
        _search.OnTextChanged += _ =>
        {
            _clear.Disabled = _search.Text.Length == 0;
            if (!_resettingQuery)
                RefreshList(resetScroll: true);
        };
        _search.OnTextEntered += _ =>
        {
            if (_selected is { } id)
            {
                Select(id);
                _scrollToSelection = id;
            }
        };

        foreach (var view in Enum.GetValues<Filter>())
            _filter.AddItem(Loc.GetString("blackm-rnd-filter-" + view.ToString().ToLowerInvariant()), (int)view);
        _filter.SelectId((int)Filter.All);
        _filter.OnItemSelected += args =>
        {
            _activeFilter = (Filter)args.Id;
            _filter.SelectId(args.Id);
            RefreshList(resetScroll: true);
        };
        _discipline.OnItemSelected += args =>
        {
            _activeDiscipline = args.Id > 0 ? _disciplineIds[args.Id - 1] : null;
            _discipline.SelectId(args.Id);
            RefreshList(resetScroll: true);
        };

        var catalogHeading = Row(7, Caption(Loc.GetString("blackm-rnd-catalog"), 15, semibold: true), _count);
        _count.VerticalAlignment = VAlignment.Center;
        _catalogPane = Column(6, catalogHeading, Row(5, _search, _clear), Row(5, _discipline, _filter), Divider());
        _catalogPane.MinWidth = 315;
        _catalogPane.VerticalExpand = true;
        _list.Name = "ResearchCatalog";
        _list.Margin = new Thickness(5);
        _listScroll = Scroll(_list);
        _catalogPane.AddChild(StockPanel(_listScroll));

        _detailPane = Column(7);
        _detailPane.MinWidth = 344;
        _detailPane.SizeFlagsStretchRatio = 1.18f;
        _detailPane.VerticalExpand = true;
        _detail.Name = "ResearchDetails";
        _detail.Margin = new Thickness(11, 9);
        _detailScroll = Scroll(_detail);
        _detailPane.AddChild(StockPanel(_detailScroll));

        _researchButton.Text = Loc.GetString("blackm-rnd-research");
        _researchButton.OnPressed += _ =>
        {
            Refresh();
            if (_selected is { } id && _states.TryGetValue(id, out var state) && state == RowState.Ready)
                ResearchRequested?.Invoke(id);
        };
        var purchase = Row(9, Column(2, _actionCost, _actionBalance), _researchButton);
        purchase.Margin = new Thickness(6, 1, 0, 1);
        _researchButton.VerticalAlignment = VAlignment.Center;
        _detailPane.AddChild(Divider());
        _detailPane.AddChild(purchase);

        _content = Row(12, _catalogPane, _detailPane);
        _content.VerticalExpand = true;
        var body = Column(8, summary, Divider(), _content);
        body.Margin = new Thickness(12, 8, 12, 10);
        body.VerticalExpand = true;
        ContentsContainer.AddChild(body);
        FitViewport(IoCManager.Resolve<IUserInterfaceManager>().WindowRoot.Size, resetSize: true);
    }

    public void SetConsole(EntityUid console)
    {
        _console = console;
        this.SetGuidebookFromEntity(_entities, console);
        _focusSearch = true;
        ReloadCatalog();
    }

    public void UpdateState(ResearchConsoleBoundInterfaceState state)
    {
        _balance = state.Points;
        Refresh();
    }

    public void ReloadCatalog()
    {
        _entries.Clear();
        foreach (var tech in _prototypes.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (tech.Hidden || !_prototypes.TryIndex(tech.Discipline, out var discipline))
                continue;
            var name = Loc.GetString(tech.Name);
            var disciplineName = Loc.GetString(discipline.Name);
            var recipeNames = tech.RecipeUnlocks.Select(id => _prototypes.TryIndex(id, out var recipe)
                ? _lathe.GetRecipeName(recipe) : id.Id);
            var searchText = NormalizeSearch(string.Join("\n", recipeNames.Prepend(tech.ID).Prepend(disciplineName).Prepend(name)));
            _entries.Add(new Entry(tech, discipline, name, disciplineName, searchText));
        }

        _disciplineIds.Clear();
        _discipline.Clear();
        _discipline.AddItem(Loc.GetString("blackm-rnd-all-disciplines"), 0);
        foreach (var discipline in _entries.DistinctBy(e => e.Discipline.ID).OrderBy(e => e.DisciplineName))
        {
            _disciplineIds.Add(discipline.Discipline.ID);
            _discipline.AddItem(discipline.DisciplineName, _disciplineIds.Count);
        }

        var active = _activeDiscipline is { } id ? _disciplineIds.IndexOf(id) + 1 : 0;
        _discipline.SelectId(active);
        if (active == 0)
            _activeDiscipline = null;
        _fingerprint = null;
        Refresh();
    }

    private void FitViewport(Vector2 viewport, bool resetSize)
    {
        if (viewport.X <= 0 || viewport.Y <= 0 || (!resetSize && viewport == _lastViewport))
            return;

        _lastViewport = viewport;
        var available = Vector2.Max(viewport - new Vector2(24, 44), Vector2.One);
        MinSize = Vector2.Min(LayoutMinimum, available);
        SetSize = Vector2.Clamp(resetSize ? DefaultWindowSize : SetSize, MinSize, available);
        var stacked = SetSize.X < 710;
        _content.Orientation = stacked ? BoxContainer.LayoutOrientation.Vertical : BoxContainer.LayoutOrientation.Horizontal;
        _catalogPane.MinWidth = stacked ? 0 : 315;
        _detailPane.MinWidth = stacked ? 0 : 344;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Parent is { } parent)
            FitViewport(parent.Size, resetSize: false);
        if (_focusSearch && _search.VisibleInTree)
        {
            _focusSearch = false;
            _search.GrabKeyboardFocus();
        }
        if (_scrollToSelection is { } id && _rows.TryGetValue(id, out var row) && row.Height > 0)
        {
            _listScroll.VScroll = row.Position.Y;
            _scrollToSelection = null;
        }
        _refreshIn -= args.DeltaSeconds;
        if (_refreshIn > 0)
            return;
        _refreshIn = 0.25f;
        Refresh();
    }

    private void Refresh()
    {
        if (!_console.IsValid())
            return;

        _entities.TryGetComponent(_console, out _database);
        _unlocked = _database is { } linked ? linked.UnlockedTechnologies : Array.Empty<ProtoId<TechnologyPrototype>>();
        _connected = _database?.SupportedDisciplines.Count > 0;
        _hasAccess = !_entities.TryGetComponent<AccessReaderComponent>(_console, out var reader) ||
                     _players.LocalEntity is { } local && _access.IsAllowed(local, _console, reader);
        var signature = new HashCode();
        signature.Add(_balance);
        signature.Add(_hasAccess);
        signature.Add(_database?.MainDiscipline);
        if (_database is { } db)
        {
            foreach (var discipline in db.SupportedDisciplines)
                signature.Add(discipline);
            foreach (var tech in db.UnlockedTechnologies)
                signature.Add(tech);
        }
        var checksum = signature.ToHashCode();
        if (_fingerprint == checksum)
            return;
        _fingerprint = checksum;

        _tiers.Clear();
        if (_database is { } techDb)
        {
            foreach (var (id, tier) in _research.GetDisciplineTiers(techDb))
                _tiers.Add(id, tier);
        }

        _states.Clear();
        foreach (var entry in _entries)
            _states.Add(entry.Tech.ID, GetState(entry));
        _points.Text = Loc.GetString("blackm-rnd-points", ("points", _balance));
        _specialization.Visible = _connected;
        if (_connected)
            _specialization.SetMessage(
                _database?.MainDiscipline is { } main && _prototypes.TryIndex(main, out var disciplineProto)
                    ? Loc.GetString("blackm-rnd-main-discipline", ("name", Loc.GetString(disciplineProto.Name)))
                    : Loc.GetString("blackm-rnd-main-none"), RndStyle.Muted);
        RefreshList();
    }

    private RowState GetState(Entry entry)
    {
        if (!_connected || _database is not { } db)
            return RowState.Disconnected;
        if (_unlocked.Contains(entry.Tech.ID))
            return RowState.Researched;
        if (!_research.IsTechnologyAvailable(db, entry.Tech, _tiers))
            return RowState.Locked;
        if (!_hasAccess)
            return RowState.NoAccess;
        return _balance < entry.Tech.Cost ? RowState.Points : RowState.Ready;
    }


    private static string NormalizeSearch(string value) => value.Replace('ё', 'е').Replace('Ё', 'Е');

    private bool Matches(Filter filter, RowState state) => filter switch
    {
        Filter.Ready => state == RowState.Ready,
        Filter.Locked => state is not (RowState.Ready or RowState.Researched),
        Filter.Researched => state == RowState.Researched,
        _ => true,
    };

    private void RefreshList(bool resetScroll = false)
    {
        if (_states.Count == 0 && _entries.Count != 0)
            return;
        var query = NormalizeSearch(_search.Text.Trim());
        var visible = _entries.Where(e =>
                (_activeDiscipline == null || e.Discipline.ID == _activeDiscipline) &&
                Matches(_activeFilter, _states[e.Tech.ID]) &&
                e.SearchText.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(e => _states[e.Tech.ID]).ThenBy(e => e.Tech.Tier).ThenBy(e => e.Name).ToList();

        if (_selected is null || !visible.Any(e => e.Tech.ID == _selected))
        {
            _selected = visible.FirstOrDefault()?.Tech.ID;
            _detailScroll.VScroll = 0;
        }
        var scroll = resetScroll ? 0 : _listScroll.VScroll;
        _rows.Clear();
        _list.Children.Clear();
        foreach (var entry in visible)
        {
            var state = _states[entry.Tech.ID];
            var tier = Loc.GetString("blackm-rnd-list-tier", ("tier", entry.Tech.Tier), ("discipline", entry.DisciplineName));
            var price = Loc.GetString("blackm-rnd-badge-price", ("cost", entry.Tech.Cost));
            var reason = Explain(entry, state);
            var row = new BlackMResearchRowButton
            {
                Name = "Technology_" + entry.Tech.ID,
                Selected = entry.Tech.ID == _selected,
                MinHeight = 42,
                ToolTip = reason is null ? $"{entry.Name}\n{tier}" : $"{entry.Name}\n{tier}\n{reason}",
            };
            var description = Column(2, Text(entry.Name, RndStyle.Text, 14, semibold: true),
                Text($"{tier}  ·  {price}", RndStyle.Muted, 12));
            if (Badge(state) is { } badge)
                description.AddChild(Text(badge, Tone(state), 12, semibold: true));
            description.VerticalAlignment = VAlignment.Center;

            var line = Row(7, _icons.Technology(entry.Tech, entry.Discipline, 30), description);
            line.Margin = new Thickness(5, 3);
            line.MouseFilter = MouseFilterMode.Ignore;
            row.AddChild(line);
            row.OnPressed += _ => Select(entry.Tech.ID);
            _rows.Add(entry.Tech.ID, row);
            _list.AddChild(row);
        }
        if (visible.Count == 0)
        {
            var empty = Column(4,
                Caption(Loc.GetString("blackm-rnd-empty-title"), 15, semibold: true),
                Text(Loc.GetString("blackm-rnd-empty"), RndStyle.Muted, 13));
            empty.Margin = new Thickness(11, 10);
            _list.AddChild(empty);
        }
        _count.Text = Loc.GetString("blackm-rnd-count", ("shown", visible.Count), ("total", _entries.Count));
        _listScroll.VScroll = scroll;
        UpdateDetail();
    }

    private void Select(string id)
    {
        _selected = id;
        foreach (var (key, row) in _rows)
            row.Selected = key == id;
        _detailScroll.VScroll = 0;
        UpdateDetail();
    }

    private void FindPrerequisite(string id)
    {
        _selected = id;
        _resettingQuery = true;
        _search.SetText(string.Empty, invokeEvent: true);
        _resettingQuery = false;
        _activeFilter = Filter.All;
        _activeDiscipline = null;
        _filter.SelectId((int)Filter.All);
        _discipline.SelectId(0);
        _detailScroll.VScroll = 0;
        RefreshList(resetScroll: true);
        _scrollToSelection = id;
    }

    private void UpdateDetail()
    {
        _detail.Children.Clear();
        if (_selected is not { } id || _entries.FirstOrDefault(e => e.Tech.ID == id) is not { } entry)
        {
            _detail.AddChild(Caption(Loc.GetString("blackm-rnd-overview"), 17, semibold: true));
            _detail.AddChild(Text(Loc.GetString("blackm-rnd-select"), RndStyle.Muted));
            _researchButton.Text = Loc.GetString("blackm-rnd-research");
            _researchButton.ToolTip = Loc.GetString("blackm-rnd-select");
            _researchButton.Disabled = true;
            _actionCost.Text = string.Empty;
            _actionBalance.Text = string.Empty;
            return;
        }

        var icon = _icons.Technology(entry.Tech, entry.Discipline, 51);
        var metadata = Row(5, _icons.Discipline(entry.Discipline, 15),
            Text(Loc.GetString("blackm-rnd-list-tier", ("tier", entry.Tech.Tier),
                ("discipline", entry.DisciplineName)), RndStyle.Muted));
        var title = Column(3, Text(entry.Name, RndStyle.Text, 20, semibold: true), metadata);
        title.VerticalAlignment = VAlignment.Center;
        _detail.AddChild(Row(10, icon, title));

        var state = _states[id];
        var reason = Explain(entry, state);
        if (reason is not null)
            _detail.AddChild(Text(reason, Tone(state)));
        if (state is RowState.Ready or RowState.Points && _database?.MainDiscipline == null && entry.Tech.Tier >= entry.Discipline.LockoutTier)
            _detail.AddChild(Text(Loc.GetString("blackm-rnd-specialization-warning",
                ("discipline", entry.DisciplineName)), Warning, semibold: true));

        if (entry.Tech.TechnologyPrerequisites.Count > 0)
        {
            var requirements = Column(4, SectionTitle("blackm-rnd-prerequisites"));
            foreach (var prereq in entry.Tech.TechnologyPrerequisites)
            {
                if (!_prototypes.TryIndex(prereq, out var prototype))
                    continue;
                var researched = _unlocked.Contains(prereq);
                var prerequisiteName = Loc.GetString(prototype.Name);
                var prereqText = Loc.GetString(researched ? "blackm-rnd-requirement-done" : "blackm-rnd-requirement-missing",
                    ("name", prerequisiteName));
                if (prototype.Hidden)
                {
                    requirements.AddChild(Text(prereqText, researched ? Ready : Warning));
                    continue;
                }

                var prerequisiteDiscipline = _prototypes.TryIndex(prototype.Discipline, out var d) ? d : entry.Discipline;
                var requirement = new BlackMResearchRowButton()
                {
                    Name = "Prerequisite_" + prereq.Id,
                    MinHeight = 36,
                    ToolTip = prereqText + "\n" + Loc.GetString("blackm-rnd-open-prerequisite"),
                };
                var requirementRow = Row(7, _icons.Technology(prototype, prerequisiteDiscipline, 23),
                    Text(prereqText, researched ? Ready : Warning, 13, semibold: true));
                requirementRow.Margin = new Thickness(7, 4);
                requirementRow.MouseFilter = MouseFilterMode.Ignore;
                requirement.AddChild(requirementRow);
                var prereqId = prereq.Id;
                requirement.OnPressed += _ => FindPrerequisite(prereqId);
                requirements.AddChild(requirement);
            }
            _detail.AddChild(requirements);
        }

        var unlockedContent = Column(4, SectionTitle("blackm-rnd-unlocks"));
        foreach (var recipe in entry.Tech.RecipeUnlocks)
        {
            if (!_prototypes.TryIndex(recipe, out var prototype))
                continue;
            unlockedContent.AddChild(UnlockRow(_icons.Recipe(prototype, entry.Discipline, 25),
                _lathe.GetRecipeName(prototype)));
        }
        foreach (var generic in entry.Tech.GenericUnlocks)
        {
            unlockedContent.AddChild(UnlockRow(_icons.Discipline(entry.Discipline, 22),
                Loc.GetString(generic.UnlockDescription)));
        }
        if (entry.Tech.RecipeUnlocks.Count == 0 && entry.Tech.GenericUnlocks.Count == 0)
            unlockedContent.AddChild(Text(Loc.GetString("blackm-rnd-no-unlocks"), RndStyle.Muted));
        _detail.AddChild(unlockedContent);

        _researchButton.Text = Loc.GetString(state == RowState.Researched ? "blackm-rnd-studied" : "blackm-rnd-research");
        _researchButton.Disabled = state != RowState.Ready;
        _researchButton.ToolTip = reason;
        _actionCost.Text = Loc.GetString("blackm-rnd-footer-cost", ("cost", entry.Tech.Cost));
        _actionBalance.Text = state switch
        {
            RowState.Ready => Loc.GetString("blackm-rnd-balance-after", ("points", _balance - entry.Tech.Cost)),
            RowState.Points => Loc.GetString("blackm-rnd-balance-deficit", ("points", entry.Tech.Cost - _balance)),
            _ => string.Empty,
        };
        _actionBalance.FontColorOverride = state == RowState.Points ? Warning : RndStyle.Muted;
    }

    private Control UnlockRow(Control icon, string title)
    {
        var row = Row(6, icon, Text(title, RndStyle.Text, 13));
        row.Margin = new Thickness(6, 3);
        row.MinHeight = 27;
        return row;
    }

    private string? Explain(Entry entry, RowState state)
    {
        if (state is RowState.Ready or RowState.Disconnected)
            return null;
        if (state == RowState.Researched)
            return Loc.GetString("blackm-rnd-reason-researched");
        if (state == RowState.NoAccess)
            return Loc.GetString("blackm-rnd-reason-access");
        if (state == RowState.Points)
            return Loc.GetString("blackm-rnd-reason-points", ("amount", entry.Tech.Cost - _balance));
        if (_database is not { } db)
            return null;
        if (!_tiers.TryGetValue(entry.Discipline.ID, out var highest))
            return Loc.GetString("blackm-rnd-reason-unsupported");
        if (entry.Tech.Tier >= entry.Discipline.LockoutTier && db.MainDiscipline is { } main && main.Id != entry.Discipline.ID)
            return Loc.GetString("blackm-rnd-reason-specialization");

        if (entry.Tech.Tier > highest)
        {
            var preceding = _entries.Where(e => e.Discipline == entry.Discipline && e.Tech.Tier == highest).ToArray();
            if (preceding.Length > 0 && entry.Discipline.TierPrerequisites.TryGetValue(highest + 1, out var fraction))
            {
                var target = Enumerable.Range(0, preceding.Length + 1).FirstOrDefault(
                    n => (float)n / preceding.Length >= fraction, preceding.Length);
                var unlocked = preceding.Count(e => _unlocked.Contains(e.Tech.ID));
                return Loc.GetString("blackm-rnd-reason-tier-progress",
                    ("needTier", entry.Tech.Tier), ("openTier", highest),
                    ("nextTier", highest + 1), ("done", unlocked), ("target", target));
            }
            return Loc.GetString("blackm-rnd-reason-tier", ("tier", entry.Tech.Tier), ("open", highest));
        }
        return Loc.GetString("blackm-rnd-reason-prerequisites");
    }

    private static string? Badge(RowState state) => state switch
    {
        RowState.Points => Loc.GetString("blackm-rnd-badge-points"),
        RowState.Researched => Loc.GetString("blackm-rnd-badge-researched"),
        RowState.NoAccess => Loc.GetString("blackm-rnd-tag-access"),
        RowState.Locked => Loc.GetString("blackm-rnd-badge-locked"),
        _ => null,
    };

    private static Color Tone(RowState state) => state switch
    {
        RowState.Points or RowState.NoAccess => Warning,
        RowState.Researched => RndStyle.AccentText,
        _ => RndStyle.Muted,
    };


    private static Label SectionTitle(string key)
    {
        var title = Caption(Loc.GetString(key), 14, semibold: true, color: RndStyle.AccentText);
        title.Margin = new Thickness(1, 3, 0, 1);
        return title;
    }

    private static Label Caption(string text = "", int size = 13, bool semibold = false, Color? color = null,
        bool expand = true)
    {
        var label = new Label { Text = text, HorizontalExpand = expand, MouseFilter = MouseFilterMode.Ignore };
        RndStyle.Apply(label, size, semibold, color ?? RndStyle.Text);
        return label;
    }

    private RichTextLabel Text(string text, Color color, int size = 13, bool semibold = false)
    {
        var styleKey = (size, semibold);
        if (!_richTypography.TryGetValue(styleKey, out var style))
        {
            style = new Stylesheet([Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, RndStyle.Font(size, semibold))]);
            _richTypography.Add(styleKey, style);
        }
        var label = new RichTextLabel { HorizontalExpand = true, Stylesheet = style, MouseFilter = MouseFilterMode.Ignore };
        label.SetMessage(text, color);
        return label;
    }

    private static BoxContainer Column(int separation, params Control[] children) =>
        Box(BoxContainer.LayoutOrientation.Vertical, separation, children);

    private static BoxContainer Row(int separation, params Control[] children) =>
        Box(BoxContainer.LayoutOrientation.Horizontal, separation, children);

    private static BoxContainer Box(BoxContainer.LayoutOrientation orientation, int separation, Control[] children)
    {
        var box = new BoxContainer
        {
            Orientation = orientation,
            HorizontalExpand = true,
            SeparationOverride = separation,
            MouseFilter = MouseFilterMode.Ignore,
        };
        foreach (var child in children)
            box.AddChild(child);
        return box;
    }

    private static ScrollContainer Scroll(Control child) => new()
    {
        HScrollEnabled = false,
        ReserveScrollbarSpace = true,
        HorizontalExpand = true,
        VerticalExpand = true,
        Children = { child },
    };

    private static Separator Divider() => new() { StyleClasses = { StyleClass.LowDivider } };

    private static PanelContainer StockPanel(Control child) => new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        MouseFilter = MouseFilterMode.Ignore,
        StyleClasses = { StyleClass.PanelDeep },
        Children = { child },
    };
}
