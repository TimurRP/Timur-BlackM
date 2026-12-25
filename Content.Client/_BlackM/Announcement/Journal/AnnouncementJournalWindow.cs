using System.Linq;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared._BlackM.Announcement;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Announcement;

public sealed partial class AnnouncementJournalWindow : DefaultWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceCache _resources = default!;

    private static readonly ResPath IconPath = new("/Textures/_BlackM/Objects/Devices/department_radio_journal.rsi");
    private const string HeadingFontPath = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";

    private static readonly Color Shell = Color.FromHex("#202020");
    private static readonly Color Surface = Color.FromHex("#2B2B2B");
    private static readonly Color Divider = Color.FromHex("#515151");
    private static readonly Color Paper = Color.FromHex("#F1F1F1");
    private static readonly Color Muted = Color.FromHex("#C3C3C3");
    private static readonly Color Accent = Color.FromHex("#E0E0E0");
    private static readonly Color ButtonIdle = Color.FromHex("#343434");
    private static readonly Color ButtonHover = Color.FromHex("#464646");
    private static readonly Color ButtonPressed = Color.FromHex("#5C5C5C");
    private static readonly Color ButtonDisabled = Color.FromHex("#272727");
    private static readonly Color Unread = Color.FromHex("#f5d597");

    private readonly BoxContainer _rows;
    private readonly ScrollContainer _detailScroll;
    private readonly BoxContainer _details;
    private readonly RichTextLabel _empty;
    private readonly RichTextLabel _title;
    private readonly Label _source;
    private readonly Label _sourceRole;
    private readonly RichTextLabel _elapsed;
    private readonly Label _status;
    private readonly RichTextLabel _body;
    private readonly Label _entryCount;
    private readonly Dictionary<JournalFilter, Button> _filterButtons = new();
    private readonly Font _headingFont;

    private readonly Dictionary<long, (ContainerButton Button, Label Unread)> _rowControls = new();
    private readonly HashSet<long> _read = new();
    private List<AnnouncementJournalEntry> _entries = new();
    private long? _selected;
    private string? _displayedBody;
    private JournalFilter _filter;
    private bool _loaded;

    public event Action<long>? EntryRead;

    public AnnouncementJournalWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("blackm-announce-journal-title");
        MinSize = new Vector2(420, 305);
        SetSize = new Vector2(595, 405);
        _headingFont = _resources.GetFont(HeadingFontPath, 15);

        var root = Vertical(7);
        root.Margin = new Thickness(7);
        Contents.AddChild(root);

        var header = Panel(Surface, Divider, new Thickness(0, 0, 0, 2), 7);
        var masthead = Horizontal(9);
        masthead.AddChild(new TextureRect
        {
            Name = "JournalIcon",
            Texture = _entities.System<SpriteSystem>().Frame0(new SpriteSpecifier.Rsi(IconPath, "icon")),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MinSize = new Vector2(32),
            MaxSize = new Vector2(32),
            VerticalAlignment = VAlignment.Center,
        });
        var headings = Vertical(1);
        headings.AddChild(new Label
        {
            Text = Loc.GetString("blackm-announce-journal-heading"),
            FontOverride = _headingFont,
            FontColorOverride = Paper,
            ClipText = true,
        });
        headings.AddChild(new Label
        {
            Text = Loc.GetString("blackm-announce-journal-order"),
            FontColorOverride = Muted,
            ClipText = true,
        });
        masthead.AddChild(headings);
        header.AddChild(masthead);
        root.AddChild(header);

        var filters = Horizontal(5);
        AddFilter(filters, JournalFilter.All, "JournalFilterAll", "blackm-announce-journal-filter-all");
        AddFilter(filters, JournalFilter.Active, "JournalFilterActive", "blackm-announce-journal-filter-active");
        AddFilter(filters, JournalFilter.Archive, "JournalFilterArchive", "blackm-announce-journal-filter-archive");
        root.AddChild(filters);

        var layout = Horizontal(7);
        layout.VerticalExpand = true;
        var left = Panel(Shell, Surface, new Thickness(1), 5);
        left.HorizontalExpand = true;
        left.SizeFlagsStretchRatio = 0.39f;
        left.MinWidth = 150;
        var leftColumn = Vertical(5);
        _entryCount = new Label { Name = "JournalEntryCount", FontColorOverride = Accent, ClipText = true };
        leftColumn.AddChild(_entryCount);
        var listScroll = Scroll("JournalEntries");
        _rows = Vertical(3);
        _rows.Name = "JournalRows";
        listScroll.AddChild(_rows);
        leftColumn.AddChild(listScroll);
        left.AddChild(leftColumn);
        layout.AddChild(left);

        var detailPanel = Panel(Shell, Divider, new Thickness(2, 1, 1, 1), 9);
        detailPanel.SizeFlagsStretchRatio = 0.61f;
        detailPanel.MinWidth = 220;
        _detailScroll = Scroll("JournalDetail");
        var detailColumn = Vertical(7);
        _empty = TextBlock("JournalEmpty");
        _empty.SetMessage(Loc.GetString("blackm-announce-journal-loading"), Muted);
        detailColumn.AddChild(_empty);

        _details = Vertical(5);
        _details.Visible = false;
        _title = TextBlock("JournalTitle");
        _source = new Label { Name = "JournalSource", ClipText = true, FontColorOverride = Muted };
        _sourceRole = new Label { Name = "JournalSourceRole", ClipText = true, FontColorOverride = Muted };
        _elapsed = TextBlock("JournalElapsed");
        _status = new Label { Name = "JournalStatus", ClipText = true };
        _body = TextBlock("JournalBody");
        _details.AddChild(_title);
        _details.AddChild(_source);
        _details.AddChild(_sourceRole);
        _details.AddChild(_elapsed);
        _details.AddChild(_status);
        _details.AddChild(Panel(Surface, Surface, new Thickness(0, 0, 0, 1), 0));
        _details.AddChild(_body);
        detailColumn.AddChild(_details);
        _detailScroll.AddChild(detailColumn);
        detailPanel.AddChild(_detailScroll);
        layout.AddChild(detailPanel);
        root.AddChild(layout);
    }

    public void SetEntries(IEnumerable<AnnouncementJournalEntry> entries, IEnumerable<long> read)
    {
        _read.Clear();
        _read.UnionWith(read);
        _entries = entries.Reverse().ToList();
        _loaded = true;
        RebuildRows();
    }

    private void AddFilter(BoxContainer filters, JournalFilter filter, string name, string locale)
    {
        var button = new JournalFilterButton
        {
            Name = name,
            Text = Loc.GetString(locale),
            HorizontalExpand = true,
            MinHeight = 25,
            ToggleMode = true,
            Pressed = filter == _filter,
        };
        button.OnPressed += _ =>
        {
            _filter = filter;
            foreach (var (key, other) in _filterButtons)
                other.Pressed = key == _filter;

            if (_loaded)
                RebuildRows();
        };
        _filterButtons.Add(filter, button);
        filters.AddChild(button);
    }

    private void RebuildRows()
    {
        var shown = _entries.Where(entry => _filter switch
        {
            JournalFilter.Active => entry.Status == AnnouncementJournalEntryStatus.Active,
            JournalFilter.Archive => entry.Status != AnnouncementJournalEntryStatus.Active,
            _ => true,
        }).ToList();

        _rows.DisposeAllChildren();
        _rowControls.Clear();
        _entryCount.Text = Loc.GetString("blackm-announce-journal-entries", ("count", shown.Count));
        if (shown.Count == 0)
        {
            _selected = null;
            _displayedBody = null;
            _details.Visible = false;
            _empty.SetMessage(Loc.GetString(_filter switch
            {
                JournalFilter.Active => "blackm-announce-journal-empty-active",
                JournalFilter.Archive => "blackm-announce-journal-empty-archive",
                _ => "blackm-announce-journal-empty",
            }), Muted);
            _empty.Visible = true;
            return;
        }

        var selectedIndex = shown.FindIndex(entry => entry.Id == _selected);
        var selected = shown[Math.Max(0, selectedIndex)];
        foreach (var entry in shown)
            AddRow(entry);

        ShowEntry(selected);
    }

    private void AddRow(AnnouncementJournalEntry entry)
    {
        var button = new JournalRowButton
        {
            Name = "JournalEntry",
            MinHeight = 54,
            ToggleMode = true,
        };
        button.AddStyleClass(ContainerButton.StyleClassButton);
        var row = Vertical(1);
        var preview = entry.Text.TrimStart();
        var lineBreak = preview.IndexOf('\n');
        if (lineBreak >= 0)
            preview = preview[..lineBreak].TrimEnd();

        row.AddChild(new Label
        {
            Name = "JournalRowTitle",
            Text = entry.Title,
            ClipText = true,
            FontColorOverride = Paper,
        });
        row.AddChild(new Label
        {
            Name = "JournalRowPreview",
            Text = preview,
            ClipText = true,
            FontColorOverride = Paper,
        });

        var meta = Horizontal(4);
        meta.AddChild(new Label { Text = Clock(entry.Time), FontColorOverride = Muted });
        var sender = new Label
        {
            Name = "JournalRowSource",
            Text = SplitSender(entry.Sender).Name,
            ToolTip = entry.Sender,
            ClipText = true,
            HorizontalExpand = true,
            FontColorOverride = Muted,
        };
        meta.AddChild(sender);
        var unread = new Label
        {
            Text = Loc.GetString("blackm-announce-journal-new"),
            FontColorOverride = Unread,
            Visible = !_read.Contains(entry.Id),
        };
        meta.AddChild(unread);
        row.AddChild(meta);
        button.AddChild(row);
        button.OnPressed += _ => Select(entry);
        _rows.AddChild(button);
        _rowControls.Add(entry.Id, (button, unread));
    }

    private void Select(AnnouncementJournalEntry entry)
    {
        if (_read.Add(entry.Id))
        {
            _rowControls[entry.Id].Unread.Visible = false;
            EntryRead?.Invoke(entry.Id);
        }

        ShowEntry(entry);
    }

    private void ShowEntry(AnnouncementJournalEntry entry)
    {
        var newSelection = _selected != entry.Id;
        if (newSelection && _selected is { } previous && _rowControls.TryGetValue(previous, out var previousRow))
            previousRow.Button.Pressed = false;

        _selected = entry.Id;
        _rowControls[entry.Id].Button.Pressed = true;
        _empty.Visible = false;
        _details.Visible = true;
        _title.SetMessage(entry.Title, Paper);
        var author = SplitSender(entry.Sender);
        _source.Text = Loc.GetString("blackm-announce-journal-source", ("sender", author.Name));
        _source.ToolTip = entry.Sender;
        _sourceRole.Text = author.Role;
        _sourceRole.ToolTip = entry.Sender;
        _sourceRole.Visible = author.Role.Length != 0;
        _elapsed.SetMessage(Loc.GetString("blackm-announce-journal-time", ("time", Clock(entry.Time))), Muted);

        _status.Text = Loc.GetString(entry.Status switch
        {
            AnnouncementJournalEntryStatus.Active => "blackm-announce-journal-active",
            AnnouncementJournalEntryStatus.Completed => "blackm-announce-journal-completed",
            _ => "blackm-announce-journal-ordinary",
        });
        _status.FontColorOverride = entry.Status == AnnouncementJournalEntryStatus.Active ? Accent : Muted;

        if (newSelection || _displayedBody != entry.Text)
        {
            _displayedBody = entry.Text;
            _body.SetMessage(entry.Text, Paper);
            if (newSelection)
            {
                _detailScroll.VScrollTarget = 0;
                _detailScroll.VScroll = 0;
            }
        }
    }

    private static (string Name, string Role) SplitSender(string sender)
    {
        var lineBreak = sender.IndexOf('\n');
        return lineBreak < 0
            ? (sender.Trim(), string.Empty)
            : (sender[..lineBreak].Trim(), sender[(lineBreak + 1)..].Replace('\r', ' ').Replace('\n', ' ').Trim());
    }

    private static string Clock(TimeSpan elapsed)
    {
        elapsed = elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
        return $"{(int) elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
    }

    private static BoxContainer Vertical(int separation) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = separation,
        HorizontalExpand = true,
    };

    private static BoxContainer Horizontal(int separation) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Horizontal,
        SeparationOverride = separation,
        HorizontalExpand = true,
    };

    private static ScrollContainer Scroll(string name) => new()
    {
        Name = name,
        HScrollEnabled = false,
        HorizontalExpand = true,
        VerticalExpand = true,
        ScrollSpeedY = 36,
    };

    private static RichTextLabel TextBlock(string name) => new()
    {
        Name = name,
        HorizontalExpand = true,
        VerticalAlignment = VAlignment.Top,
    };

    private static PanelContainer Panel(Color background, Color border, Thickness thickness, int padding) => new()
    {
        HorizontalExpand = true,
        PanelOverride = PanelStyle(background, border, thickness, padding),
    };

    private static StyleBoxFlat PanelStyle(Color background, Color border, Thickness thickness, int padding) => new()
    {
        BackgroundColor = background,
        BorderColor = border,
        BorderThickness = thickness,
        ContentMarginLeftOverride = padding,
        ContentMarginRightOverride = padding,
        ContentMarginTopOverride = padding,
        ContentMarginBottomOverride = padding,
    };

    private static Color ButtonTint(BaseButton.DrawModeEnum mode) => mode switch
    {
        BaseButton.DrawModeEnum.Hover => ButtonHover,
        BaseButton.DrawModeEnum.Pressed => ButtonPressed,
        BaseButton.DrawModeEnum.Disabled => ButtonDisabled,
        _ => ButtonIdle,
    };

    private sealed class JournalFilterButton : Button
    {
        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            ModulateSelfOverride = ButtonTint(DrawMode);
        }
    }

    private sealed class JournalRowButton : ContainerButton
    {
        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            ModulateSelfOverride = ButtonTint(DrawMode);
        }
    }

    private enum JournalFilter
    {
        All,
        Active,
        Archive,
    }
}
