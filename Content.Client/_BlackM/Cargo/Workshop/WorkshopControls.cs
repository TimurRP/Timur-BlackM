using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Cargo.Workshop;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Cargo.Workshop;

public abstract class WorkshopWindow : FancyWindow
{
    [Dependency] private readonly IResourceCache _resources = default!;
    [Dependency] protected readonly IPrototypeManager Prototypes = default!;
    [Dependency] private readonly IEntityManager _entities = default!;

    private static readonly Color Border = Color.FromHex("#3E3E44");
    internal static readonly Color Accent = Color.FromHex("#E2E2E6");
    internal static readonly Color TextMain = Color.FromHex("#D6D6DA");
    internal static readonly Color Muted = Color.FromHex("#A8A8B0");
    internal static readonly Color Warning = Color.FromHex("#F19389");
    protected readonly BoxContainer Root = VBox(10);
    private readonly Dictionary<string, Texture?> _icons = new();
    public event Action<WorkshopRequestMessage>? Request;

    protected WorkshopWindow()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(620, 380);
        Root.Margin = new Thickness(10, 8, 10, 10);
        ContentsContainer.AddChild(Root);
        OnOpen += () =>
        {
            var available = UserInterfaceManager.WindowRoot.Size - new Vector2(24, 24);
            if (available.X <= 0 || available.Y <= 0)
                return;
            MinSize = Vector2.Min(MinSize, available);
            SetSize = Vector2.Min(SetSize, available);
        };
    }

    protected static BoxContainer DetailHeader(TextureRect image, Label title, Control? subtitle = null)
    {
        var labels = VBox(3);
        labels.VerticalAlignment = VAlignment.Center;
        labels.AddChild(title);
        if (subtitle != null)
            labels.AddChild(subtitle);
        return new BoxContainer { SeparationOverride = 10, Children = { image, labels } };
    }

    protected static Label DetailTitle() => new()
    {
        HorizontalExpand = true, ClipText = true,
        StyleClasses = { StyleClass.LabelHeading },
        MouseFilter = MouseFilterMode.Pass,
    };

    protected static TabContainer DetailPage(BoxContainer content)
    {
        content.Margin = new Thickness(12, 10);
        return new TabContainer
        {
            TabsVisible = false,
            HorizontalExpand = true,
            Children = { Scroll(content) },
        };
    }

    protected void Send(WorkshopCommand command, string id = "", int amount = 1) => Request?.Invoke(new WorkshopRequestMessage(command, id, amount));

    internal Texture? Icon(string proto)
    {
        if (string.IsNullOrEmpty(proto))
            return null;
        if (_icons.TryGetValue(proto, out var cached))
            return cached;
        var icon = Prototypes.TryIndex<EntityPrototype>(proto, out var entity)
            ? _entities.System<SpriteSystem>().GetPrototypeIcon(entity).Default : null;
        _icons[proto] = icon;
        return icon;
    }

    internal static BoxContainer VBox(int separation = 6) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = separation,
        HorizontalExpand = true,
    };

    internal static Label Caption(string key) => new()
    {
        Text = Loc.GetString(key), StyleClasses = { StyleClass.LabelKeyText }, ClipText = true,
        HorizontalExpand = true,
    };

    internal static Separator Rule() => new() { StyleClasses = { StyleClass.LowDivider } };

    internal static ScrollContainer Scroll(Control content) => new()
    {
        HScrollEnabled = false,
        VerticalExpand = true,
        HorizontalExpand = true,
        Children = { content },
    };

    internal static TextureRect Preview() => new()
    {
        SetSize = new Vector2(64), CanShrink = true,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Center, MouseFilter = MouseFilterMode.Ignore,
    };

    internal static Button Command(string key) => new()
    {
        Text = Loc.GetString(key), ToolTip = Loc.GetString(key), MinHeight = 32,
        HorizontalExpand = true, Disabled = true,
    };

    protected Button EjectButton(string key)
    {
        var button = new Button { ToolTip = Loc.GetString(key), SetSize = new Vector2(34, 30), Disabled = true };
        button.AddChild(new TextureRect
        {
            Texture = _resources.GetResource<TextureResource>("/Textures/Interface/VerbIcons/eject.svg.192dpi.png").Texture,
            SetSize = new Vector2(18, 18), CanShrink = true, Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore, ModulateSelfOverride = Accent,
        });
        return button;
    }

    internal static ProgressBar Progress() => new()
    {
        MinValue = 0, MaxValue = 1, SetHeight = 8, HorizontalExpand = true,
        BackgroundStyleBoxOverride = new StyleBoxFlat(Border),
        ForegroundStyleBoxOverride = new StyleBoxFlat(Accent),
    };

    internal static string ContractKey(WorkshopContractEntry entry) => entry.Active
        ? "active:" + entry.Number : "offer:" + entry.Id;

    internal static string ContractSummary(WorkshopContractEntry entry) => Loc.GetString("workshop-ui-contract-progress",
        ("number", entry.Number), ("delivered", entry.Delivered), ("requested", entry.Requested), ("reserved", entry.Reserved));

    internal static void Message(RichTextLabel label, string text) => label.SetMessage(FormattedMessage.FromUnformatted(text), TextMain);
}

internal sealed record WorkshopRowData(string Key, string Name, string Detail = "", string Proto = "", bool Enabled = true, bool Warning = false);

internal sealed class WorkshopRows : BoxContainer
{
    private readonly WorkshopWindow _window;
    private readonly List<Row> _rows = new();
    private readonly Label _empty = new() { Text = Loc.GetString("workshop-ui-empty"), FontColorOverride = WorkshopWindow.Muted };
    public event Action<string>? Selected;

    public WorkshopRows(WorkshopWindow window)
    {
        _window = window;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 5;
        AddChild(_empty);
    }

    public void Update(IEnumerable<WorkshopRowData> entries, string? selected = null)
    {
        var data = entries.ToList();
        while (_rows.Count > data.Count)
        {
            _rows[^1].Button.Dispose();
            _rows.RemoveAt(_rows.Count - 1);
        }
        while (_rows.Count < data.Count)
        {
            var row = new Row();
            row.Button.OnPressed += _ => Selected?.Invoke(row.Key);
            AddChild(row.Button);
            _rows.Add(row);
        }
        _empty.Visible = data.Count == 0;
        for (var i = 0; i < data.Count; i++)
        {
            var entry = data[i];
            var row = _rows[i];
            row.Key = entry.Key;
            row.Name.Text = entry.Name;
            var split = entry.Detail.IndexOf('\n');
            row.Detail.Text = Selected != null && split >= 0 ? entry.Detail.Substring(0, split) : entry.Detail;
            row.Detail.Visible = entry.Detail.Length > 0;
            row.Button.ToolTip = entry.Name + (entry.Detail.Length > 0 ? "\n" + entry.Detail : "");
            row.Button.Disabled = !entry.Enabled;
            row.Button.Pressed = entry.Key == selected;
            row.Icon.Texture = _window.Icon(entry.Proto);
            row.Icon.Visible = row.Icon.Texture != null;
            row.Detail.FontColorOverride = entry.Warning ? WorkshopWindow.Warning : null;
        }
    }

    private sealed class CardButton : ContainerButton
    {
        private static readonly StyleBoxFlat Normal = new(Color.FromHex("#232328"));
        private static readonly StyleBoxFlat Hover = new(Color.FromHex("#303036"));
        private static readonly StyleBoxFlat SelectedCard = new(Color.FromHex("#3A3A42"))
        {
            BorderColor = Color.FromHex("#CACAD0"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 0,
        };

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            StyleBoxOverride = Pressed ? SelectedCard : DrawMode switch
            {
                DrawModeEnum.Pressed => SelectedCard,
                DrawModeEnum.Hover => Hover,
                _ => Normal,
            };
        }
    }

    private sealed class Row
    {
        public string Key = "";
        public readonly CardButton Button = new() { MinHeight = 56, HorizontalExpand = true };
        public readonly Label Name = new() { HorizontalExpand = true, ClipText = true, StyleClasses = { StyleClass.LabelKeyText } };
        public readonly Label Detail = new() { HorizontalExpand = true, ClipText = true, StyleClasses = { StyleClass.LabelSubText } };
        public readonly TextureRect Icon = new()
        {
            SetSize = new Vector2(32), CanShrink = true, VerticalAlignment = VAlignment.Center,
            Stretch = TextureRect.StretchMode.KeepAspectCentered, MouseFilter = MouseFilterMode.Ignore,
        };

        public Row()
        {
            var box = new BoxContainer { SeparationOverride = 10, Margin = new Thickness(9, 4) };
            var text = WorkshopWindow.VBox(2);
            text.VerticalAlignment = VAlignment.Center;
            text.AddChild(Name);
            text.AddChild(Detail);
            box.AddChild(Icon);
            box.AddChild(text);
            Button.AddChild(box);
        }
    }
}

internal sealed class WorkshopTextList : BoxContainer
{
    private readonly List<RichTextLabel> _lines = new();
    private readonly List<string> _previous = new();

    public WorkshopTextList()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 8;
    }

    public void Update(IEnumerable<string> entries)
    {
        var data = entries.ToList();
        if (data.Count == 0)
            data.Add(Loc.GetString("workshop-ui-empty"));
        if (_previous.SequenceEqual(data))
            return;
        _previous.Clear();
        _previous.AddRange(data);
        while (_lines.Count > data.Count)
        {
            _lines[^1].Dispose();
            _lines.RemoveAt(_lines.Count - 1);
        }
        while (_lines.Count < data.Count)
        {
            var line = new RichTextLabel { HorizontalExpand = true };
            AddChild(line);
            _lines.Add(line);
        }
        for (var i = 0; i < data.Count; i++)
            WorkshopWindow.Message(_lines[i], data[i]);
    }
}
