using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Shared._BlackM.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Guidebook;

public sealed partial class FieldManualWindow : FancyWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceCache _resources = default!;

    private static readonly Color Shell = Color.FromHex("#202020");
    private static readonly Color Sidebar = Color.FromHex("#242424");
    private static readonly Color Paper = Color.FromHex("#1D1D1D");
    private static readonly Color Raised = Color.FromHex("#303030");
    private static readonly Color Selected = Color.FromHex("#424242");
    private static readonly Color Border = Color.FromHex("#505050");
    private static readonly Color Accent = Color.FromHex("#E5AF70");
    private static readonly Color Ink = Color.FromHex("#F1F1F1");
    private static readonly Color Muted = Color.FromHex("#C1C1C1");
    private static readonly string[] Categories = ["engineering", "science", "logistics", "operations"];

    private readonly List<FieldManualTopicPrototype> _topics;
    private readonly FieldManualRussian _russian;
    private readonly VectorFont _buttonFont;
    private readonly Stylesheet _type;
    private readonly Dictionary<string, string> _index = new(StringComparer.Ordinal);
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal) { "engineering" };
    private readonly List<FieldManualTopicPrototype?> _history = new() { null };
    private readonly FancyTree _tree = new() { Name = "FieldManualTree", HorizontalExpand = true, VerticalExpand = true };
    private readonly BoxContainer _article = Column(10);
    private readonly LineEdit _search;
    private readonly ScrollContainer _articleScroll;
    private readonly Button _back;
    private readonly Button _forward;
    private FieldManualTopicPrototype? _current;
    private string _query = "";
    private int _historyPosition;

    public FieldManualWindow()
    {
        IoCManager.InjectDependencies(this);
        _russian = new FieldManualRussian(_resources);
        var regular = _resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf");
        var semibold = _resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf");
        var bodyFont = new VectorFont(regular, 14);
        var smallFont = new VectorFont(regular, 12);
        _buttonFont = new VectorFont(semibold, 14);
        var titleFont = new VectorFont(semibold, 19);
        var headingFont = new VectorFont(semibold, 24);
        var sectionFont = new VectorFont(semibold, 17);
        _type = new Stylesheet(new StyleRule[]
        {
            Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, bodyFont),
            Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Class(StyleClass.LabelSubText).Prop(Label.StylePropertyFont, smallFont),
            Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Class(StyleClass.LabelKeyText).Prop(Label.StylePropertyFont, _buttonFont),
            Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Class(StyleClass.LabelHeading).Prop(Label.StylePropertyFont, sectionFont),
            Robust.Client.UserInterface.StylesheetHelpers.Element<RichTextLabel>().Class(StyleClass.LabelHeadingBigger).Prop(Label.StylePropertyFont, headingFont),
            Robust.Client.UserInterface.StylesheetHelpers.Element<LineEdit>()
                .Prop(Label.StylePropertyFont, bodyFont)
                .Prop(LineEdit.StylePropertyCursorColor, Ink)
                .Prop(LineEdit.StylePropertySelectionColor, Border),
        });

        Title = GuideText("field-manual-window");
        FindControl<Label>("WindowTitle").FontOverride = titleFont;
        MinSize = new(660, 445);
        SetSize = new(850, 625);
        var available = UserInterfaceManager.WindowRoot.Size - new Vector2(20);
        if (available.X > 0 && available.Y > 0)
        {
            MinSize = Vector2.Min(MinSize, available);
            SetSize = Vector2.Min(SetSize, available);
        }

        var background = Children.OfType<PanelContainer>().FirstOrDefault();
        if (background != null)
            background.PanelOverride = Flat(Shell);
        FindControl<PanelContainer>("WindowHeader").PanelOverride = Flat(Raised);

        _topics = _prototypes.EnumeratePrototypes<FieldManualTopicPrototype>()
            .OrderBy(topic => Array.IndexOf(Categories, topic.Category))
            .ThenBy(topic => topic.Order)
            .ThenBy(topic => topic.ID, StringComparer.Ordinal)
            .ToList();
        foreach (var topic in _topics)
        {
            var names = topic.Icons.Select(id => _prototypes.TryIndex(id, out var prototype) ? prototype.Name : id.Id);
            _index[topic.ID] = Normalize(string.Join(" ", new[]
            {
                topic.ID, GuideText(topic.Title), GuideText(topic.Summary), CategoryName(topic.Category)
            }.Concat(topic.Steps.Select(step => GuideText(step))).Concat(names)));
        }

        var left = Column(6);
        left.MinWidth = 202;
        left.Margin = new Thickness(8, 8, 6, 8);
        var shortcuts = Row(3);
        _back = MakeButton("FieldManualBack", "‹", GuideText("field-manual-back"));
        _forward = MakeButton("FieldManualForward", "›", GuideText("field-manual-forward"));
        _back.OnPressed += _ => MoveHistory(-1);
        _forward.OnPressed += _ => MoveHistory(1);
        var home = MakeButton("FieldManualHome", GuideText("field-manual-home"));
        home.HorizontalExpand = true;
        home.OnPressed += _ =>
        {
            ResetSearch();
            SelectTopic(null, record: true);
        };
        shortcuts.AddChild(_back);
        shortcuts.AddChild(_forward);
        shortcuts.AddChild(home);
        left.AddChild(shortcuts);

        _search = new LineEdit
        {
            Name = "FieldManualSearch",
            PlaceHolder = GuideText("field-manual-search"),
            ToolTip = GuideText("field-manual-search-hint"),
            Stylesheet = _type,
            StyleBoxOverride = Flat(Raised, 6, 3),
            HorizontalExpand = true,
        };
        _search.OnTextChanged += args => Search(args.Text);
        _search.OnTextEntered += _ =>
        {
            if (Matches().FirstOrDefault() is { } first)
                SelectTopic(first, record: true);
        };
        left.AddChild(_search);

        _tree.OnSelectedItemChanged += item =>
        {
            if (item?.Metadata is FieldManualTopicPrototype topic)
                SelectTopic(topic, record: true);
        };
        if (_tree.Children.OfType<ScrollContainer>().FirstOrDefault() is { } treeScroll)
            treeScroll.HScrollEnabled = false;
        left.AddChild(_tree);

        _article.Name = "FieldManualArticle";
        _article.Margin = new Thickness(14, 12, 14, 14);
        _articleScroll = new ScrollContainer
        {
            Name = "FieldManualArticleScroll",
            MinWidth = 300,
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
            Children = { _article },
        };

        var layout = new SplitContainer
        {
            Orientation = SplitContainer.SplitOrientation.Horizontal,
            SplitWidth = 7,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children =
            {
                Panel(left, Sidebar),
                Panel(_articleScroll, Paper),
            },
        };
        layout.SetSplitFractionOnNextArrange(0.31f);
        ContentsContainer.AddChild(layout);

        BuildTree();
        ShowArticle(null);
        RefreshHistory();
    }

    private void BuildTree()
    {
        _tree.Clear();
        var visible = Matches().ToArray();
        foreach (var category in Categories)
        {
            var group = visible.Where(topic => topic.Category == category).ToArray();
            if (group.Length == 0)
                continue;

            var root = _tree.AddItem();
            root.Metadata = category;
            SetTreeItem(root, "FieldManualCategory" + category, CategoryName(category), categoryRow: true);
            foreach (var topic in group)
            {
                var item = _tree.AddItem(root);
                item.Metadata = topic;
                SetTreeItem(item, "FieldManualTopic" + topic.ID.Replace('-', '_'), GuideText(topic.Title), categoryRow: false);
            }
            root.SetExpanded(_query.Length > 0 || _expanded.Contains(category));
        }
        SelectTreeItem();
    }

    private void SetTreeItem(TreeItem item, string name, string text, bool categoryRow)
    {
        var idle = Flat(categoryRow ? Raised : Sidebar, 2, 4);
        var active = Flat(Selected, 2, 4);
        item.Button.Name = name;
        item.Button.ToolTip = text;
        item.Button.StyleBoxOverride = idle;
        item.Label.Text = text;
        item.Label.Visible = false;
        var caption = TextBlock(text, categoryRow ? Accent : Ink, categoryRow ? StyleClass.LabelKeyText : null);
        caption.Margin = new Thickness(3, 0);
        item.Label.Parent?.AddChild(caption);
        item.OnSelected += _ =>
        {
            item.Button.StyleBoxOverride = active;
            caption.SetMessage(text, categoryRow ? Accent : Color.White);
        };
        item.OnDeselected += _ =>
        {
            item.Button.StyleBoxOverride = idle;
            caption.SetMessage(text, categoryRow ? Accent : Ink);
        };
    }

    private void SelectTreeItem()
    {
        if (_current != null && _tree.TryGetIndexFromMetadata(_current, out var index))
        {
            _tree.ExpandParentEntries(index.Value);
            _tree.SetSelectedIndex(index, invokeEvent: false);
        }
        else
        {
            _tree.SetSelectedIndex(null, invokeEvent: false);
        }
    }

    private void StoreExpanded()
    {
        if (_query.Length > 0)
            return;
        _expanded.Clear();
        foreach (var row in _tree.Items)
        {
            if (row is { Expanded: true, Metadata: string category })
                _expanded.Add(category);
        }
    }

    private IEnumerable<FieldManualTopicPrototype> Matches()
    {
        if (_query.Length == 0)
            return _topics;
        var terms = _query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return _topics.Where(topic => terms.All(term => _index[topic.ID].Contains(term, StringComparison.Ordinal)));
    }

    private void Search(string query)
    {
        StoreExpanded();
        _query = Normalize(query).Trim();
        if (_query.Length == 0)
        {
            BuildTree();
            if (_current == null)
                ShowArticle(null);
            return;
        }

        var visible = Matches().ToArray();
        if (visible.Length == 0)
        {
            _current = null;
            BuildTree();
            ResetArticle();
            _article.AddChild(Heading(GuideText("field-manual-empty"), StyleClass.LabelHeadingBigger));
            _article.AddChild(TextBlock(GuideText("field-manual-empty-hint"), Muted));
            return;
        }

        if (_current == null || !visible.Contains(_current))
            ShowArticle(visible[0]);
        BuildTree();
    }

    private void ResetSearch()
    {
        StoreExpanded();
        _query = "";
        _search.SetText("");
        BuildTree();
    }

    private void SelectTopic(FieldManualTopicPrototype? topic, bool record)
    {
        if (record && _history[_historyPosition] != topic)
        {
            if (_historyPosition < _history.Count - 1)
                _history.RemoveRange(_historyPosition + 1, _history.Count - _historyPosition - 1);
            _history.Add(topic);
            _historyPosition = _history.Count - 1;
        }

        ShowArticle(topic);
        SelectTreeItem();
        RefreshHistory();
    }

    private void MoveHistory(int direction)
    {
        var next = _historyPosition + direction;
        if (next < 0 || next >= _history.Count)
            return;
        _historyPosition = next;
        ResetSearch();
        SelectTopic(_history[next], record: false);
    }

    private void RefreshHistory()
    {
        _back.Disabled = _historyPosition == 0;
        _forward.Disabled = _historyPosition >= _history.Count - 1;
        _back.Modulate = _back.Disabled ? Color.FromHex("#A0A0A0") : Color.White;
        _forward.Modulate = _forward.Disabled ? Color.FromHex("#A0A0A0") : Color.White;
    }

    private void ShowArticle(FieldManualTopicPrototype? topic)
    {
        _current = topic;
        ResetArticle();
        if (topic == null)
        {
            _article.AddChild(Heading(GuideText("field-manual-welcome"), StyleClass.LabelHeadingBigger));
            _article.AddChild(TextBlock(GuideText("field-manual-intro"), Muted));
            foreach (var category in Categories)
            {
                _article.AddChild(Heading(CategoryName(category), StyleClass.LabelHeading, Accent));
                var titles = _topics.Where(item => item.Category == category).Select(item => GuideText(item.Title));
                _article.AddChild(TextBlock(string.Join(" · ", titles), Ink));
            }
            return;
        }

        _article.AddChild(Heading(CategoryName(topic.Category), StyleClass.LabelSubText, Muted));
        _article.AddChild(Heading(GuideText(topic.Title), StyleClass.LabelHeadingBigger));
        _article.AddChild(TextBlock(GuideText(topic.Summary), Muted));
        _article.AddChild(Divider());
        _article.AddChild(Heading(GuideText("field-manual-actions"), StyleClass.LabelHeading));

        var steps = Column(8);
        for (var i = 0; i < topic.Steps.Count; i++)
        {
            var row = Row(7);
            var marker = Heading($"{i + 1}.", StyleClass.LabelKeyText, Accent);
            marker.HorizontalExpand = false;
            marker.MinWidth = 22;
            row.AddChild(marker);
            row.AddChild(TextBlock(GuideText(topic.Steps[i])));
            steps.AddChild(row);
        }
        _article.AddChild(steps);

        if (topic.Tip is { } tip)
        {
            var note = Column(4);
            note.AddChild(Heading(GuideText("field-manual-tip"), StyleClass.LabelKeyText, Accent));
            note.AddChild(TextBlock(GuideText(tip)));
            _article.AddChild(new PanelContainer
            {
                PanelOverride = Flat(Raised, 9, 7),
                Children = { note },
            });
        }

        var assets = Column(8);
        var rowAssets = Row(8);
        foreach (var id in topic.Icons)
        {
            if (!_prototypes.TryIndex(id, out var proto))
                continue;

            var texture = _entities.System<SpriteSystem>().GetPrototypeIcon(proto).Default;
            var name = FieldManualRussian.Unquote(proto.Name);
            var chip = Column(3);
            chip.MaxWidth = 155;
            chip.AddChild(Picture(texture, new Vector2(0, 52)));
            var label = TextBlock(name, Muted, StyleClass.LabelSubText);
            label.ToolTip = name;
            chip.AddChild(label);
            rowAssets.AddChild(chip);

            if (rowAssets.ChildCount != 3)
                continue;
            assets.AddChild(rowAssets);
            rowAssets = Row(8);
        }

        if (rowAssets.ChildCount != 0)
            assets.AddChild(rowAssets);
        if (assets.ChildCount != 0)
        {
            _article.AddChild(Divider());
            _article.AddChild(Heading(GuideText("field-manual-assets"), StyleClass.LabelHeading));
            _article.AddChild(assets);
        }
    }

    private void ResetArticle()
    {
        _article.RemoveAllChildren();
        _articleScroll.SetScrollValue(Vector2.Zero);
    }

    private string CategoryName(string id) => GuideText("field-manual-category-" + id);
    private string GuideText(string id) => _russian.Get(id);
    private static string Normalize(string text) => text.ToLowerInvariant().Replace('ё', 'е');

    private static BoxContainer Column(int space) =>
        new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = space, HorizontalExpand = true };

    private static BoxContainer Row(int space) => new() { SeparationOverride = space, HorizontalExpand = true };

    private RichTextLabel Heading(string text, string style, Color? color = null) =>
        TextBlock(text, color, style);

    private RichTextLabel TextBlock(string text, Color? color = null, string? style = null)
    {
        var label = new RichTextLabel
        {
            HorizontalExpand = true,
            LineHeightScale = 1.13f,
            MouseFilter = MouseFilterMode.Ignore,
            Stylesheet = _type,
        };
        if (style != null)
            label.StyleClasses.Add(style);
        label.SetMessage(text, color ?? Ink);
        return label;
    }

    private Button MakeButton(string name, string text, string? tip = null)
    {
        var button = new Button
        {
            Name = name, Text = text, ToolTip = tip ?? text, MinHeight = 27, MinWidth = 28,
            StyleBoxOverride = Flat(Raised, 6, 3),
        };
        button.Label.FontOverride = _buttonFont;
        return button;
    }

    private static TextureRect Picture(Texture texture, Vector2 size) => new()
    {
        Texture = texture, MinSize = size, CanShrink = true, Stretch = TextureRect.StretchMode.KeepAspectCentered,
    };

    private static PanelContainer Panel(Control content, Color background) =>
        new() { PanelOverride = Flat(background), Children = { content } };

    private static PanelContainer Divider() =>
        new() { MinHeight = 1, HorizontalExpand = true, PanelOverride = Flat(Border) };

    private static StyleBoxFlat Flat(Color color, float horizontal = 0, float vertical = 0) =>
        new()
        {
            BackgroundColor = color,
            ContentMarginLeftOverride = horizontal, ContentMarginRightOverride = horizontal,
            ContentMarginTopOverride = vertical, ContentMarginBottomOverride = vertical,
        };
}
