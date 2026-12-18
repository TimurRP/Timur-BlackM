using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Access;
using Content.Shared._BlackM.HireTerminal;
using Content.Shared.Roles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Access;

public sealed partial class BadgePrinterWindow : FancyWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public event Action<List<string>>? OnPrintPressed;
    public event Action? OnEjectPressed;
    public event Action? OnEjectPassportPressed;
    public event Action? OnReprintPassportPressed;

    private readonly Label _card = Status();
    private readonly Label _permit = Status();
    private readonly Label _passport = Status();
    private readonly Label _job = Status();
    private readonly Label _selection = Status();
    private readonly Label _count = new() { StyleClasses = { StyleClass.LabelKeyText } };
    private readonly LineEdit _search = new() { Name = "Search", PlaceHolder = Loc.GetString("badge-printer-search") };
    private readonly BoxContainer _list = Column(5);
    private readonly BoxContainer _details = Column(10);
    private readonly Button _print = Command("badge-printer-print-button");
    private readonly Button _clear = Command("badge-printer-clear-selection");
    private readonly Button _eject = Command("badge-printer-eject");
    private readonly Button _ejectPassport = Command("badge-printer-eject");
    private readonly Button _reprint = Command("badge-printer-reprint-passport-button");
    private readonly List<Entry> _entries = new();
    private readonly SpriteSystem _sprites;
    private BadgePrinterBuiState? _state;
    private string? _focused;

    public BadgePrinterWindow()
    {
        IoCManager.InjectDependencies(this);
        _sprites = _entities.System<SpriteSystem>();
        Title = Loc.GetString("badge-printer-window-title");
        MinSize = new Vector2(660, 395);
        SetSize = new Vector2(730, 490);

        var root = Column(8);
        root.Margin = new Thickness(10, 8, 10, 10);

        _job.Name = "PassportJob";
        _job.AddStyleClass(StyleClass.LabelKeyText);
        _passport.AddStyleClass(StyleClass.LabelSubText);
        var document = Column(0);
        document.HorizontalExpand = true;
        document.AddChild(_job);
        document.AddChild(_passport);
        _reprint.Visible = _ejectPassport.Visible = false;
        root.AddChild(new BoxContainer
        {
            SeparationOverride = 8,
            Children = { document, _reprint, _ejectPassport },
        });

        var left = Column(5);
        left.SetWidth = 270;
        left.AddChild(_search);
        left.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { _list },
        });

        var right = Column(8);
        right.HorizontalExpand = true;
        _details.Margin = new Thickness(12, 10);
        right.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { _details },
        });
        right.AddChild(Divider());
        var card = Column(0);
        card.HorizontalExpand = true;
        _permit.AddStyleClass(StyleClass.LabelSubText);
        card.AddChild(_card);
        card.AddChild(_permit);
        _eject.Visible = false;
        right.AddChild(new BoxContainer { SeparationOverride = 8, Children = { card, _eject } });

        root.AddChild(new BoxContainer
        {
            SeparationOverride = 10,
            VerticalExpand = true,
            Children = { left, right },
        });
        root.AddChild(Divider());
        _print.Name = "PrintButton";
        _print.MinWidth = 112;
        root.AddChild(new BoxContainer { SeparationOverride = 8, Children = { _count, _selection, _clear, _print } });
        ContentsContainer.AddChild(root);

        _search.OnTextChanged += _ => Filter();
        _eject.OnPressed += _ => OnEjectPressed?.Invoke();
        _ejectPassport.OnPressed += _ => OnEjectPassportPressed?.Invoke();
        _reprint.OnPressed += _ => OnReprintPassportPressed?.Invoke();
        _clear.OnPressed += _ =>
        {
            foreach (var entry in _entries)
                entry.Check.Pressed = false;
            RefreshSelection();
        };
        _print.OnPressed += _ =>
        {
            if (!_print.Disabled)
                OnPrintPressed?.Invoke(Selected().Select(e => e.Option.ProtoId).ToList());
        };
    }

    public void UpdateState(BadgePrinterBuiState state)
    {
        var selected = Selected().Select(e => e.Option.ProtoId).ToHashSet();
        if (_state is { HasCard: true } && !state.HasCard || _state is { HasPermit: true } && !state.HasPermit)
            selected.Clear();
        _state = state;
        SetStatus(_card, Loc.GetString(state.HasCard ? "badge-printer-card-inserted" : "badge-printer-no-card"));
        SetStatus(_permit, Loc.GetString(state.HasPermit ? "badge-printer-permit-inserted" : "badge-printer-no-permit"));
        SetStatus(_passport, state.HasPassport
            ? Loc.GetString("badge-printer-passport-inserted", ("name", state.PassportOwnerName ?? string.Empty))
            : Loc.GetString("badge-printer-no-passport"));
        var job = string.IsNullOrWhiteSpace(state.PassportJobTitle) ? Loc.GetString("badge-printer-unknown-job") : state.PassportJobTitle;
        _job.Visible = state.HasPassport;
        SetStatus(_job, string.IsNullOrWhiteSpace(state.PassportAdditionalJob)
            ? Loc.GetString("badge-printer-job", ("job", job))
            : Loc.GetString("badge-printer-jobs", ("job", job), ("extra", state.PassportAdditionalJob)));
        _eject.Visible = state.HasCard;
        _ejectPassport.Visible = _reprint.Visible = state.HasPassport;
        _eject.Disabled = !state.HasCard;
        _ejectPassport.Disabled = _reprint.Disabled = !state.HasPassport;

        _list.RemoveAllChildren();
        _entries.Clear();
        var group = new ButtonGroup(isNoneSetAllowed: false);
        var hiredRoles = _prototypes.EnumeratePrototypes<AdditionalPositionPrototype>().ToArray();
        foreach (var option in state.Options)
        {
            var entry = BuildEntry(option, hiredRoles.Where(p => p.Badge.Id == option.ProtoId), group);
            entry.Check.Pressed = option.Remaining != 0 && selected.Contains(option.ProtoId);
            _entries.Add(entry);
            _list.AddChild(entry.Row);
        }
        Filter();
        RefreshSelection();
    }

    private Entry BuildEntry(BadgePrinterOptionData option, IEnumerable<AdditionalPositionPrototype> hires, ButtonGroup group)
    {
        var jobId = option.ProtoId switch
        {
            "BadgeSecurity" => "SecurityOfficer",
            "BadgeWarden" => "Warden",
            "BadgeEngineer" => "StationEngineer",
            "BadgeSupply" => "CargoTechnician",
            "BadgeScience" => "Scientist",
            "BadgeService" => "ServiceWorker",
            "BadgeMedical" => "MedicalDoctor",
            _ => null,
        };

        var roles = new List<string>();
        var icon = Icon(option.IconRsi, option.IconState);
        if (jobId != null && _prototypes.TryIndex<JobPrototype>(jobId, out var job))
        {
            roles.Add(Capitalize(job.LocalizedName));
            if (_prototypes.TryIndex(job.Icon, out var jobIcon))
                icon = _sprites.Frame0(jobIcon.Icon);
        }
        if (option.ProtoId == "BadgeSecurity" && _prototypes.TryIndex(new ProtoId<JobPrototype>("SecurityCadet"), out var cadet))
            roles.Add(Capitalize(cadet.LocalizedName));
        if (option.ProtoId == "BadgeWarden")
            roles.Add(Loc.GetString("badge-printer-iso-operator"));
        foreach (var hire in hires)
        {
            var name = Loc.GetString(hire.Name);
            if (!roles.Contains(name, StringComparer.OrdinalIgnoreCase))
                roles.Add(name);
        }

        var caption = roles.Count == 0 ? Loc.GetString("badge-printer-extra-access") : option.Department;
        var labels = Column(2);
        var title = Status();
        title.Name = $"BadgeRole_{option.ProtoId}";
        title.AddStyleClass(StyleClass.LabelKeyText);
        var subtitle = Status();
        subtitle.AddStyleClass(StyleClass.LabelSubText);
        SetStatus(subtitle, caption);
        labels.AddChild(title);
        labels.AddChild(subtitle);
        var preview = WithIcon(icon, 32, labels, KeyTint(option.ProtoId));
        preview.Margin = new Thickness(9, 4);
        var card = new RoleButton
        {
            Group = group,
            MinHeight = 56,
            HorizontalExpand = true,
            ToolTip = string.Join(", ", roles.Append(option.Department)),
            Children = { preview },
        };

        var check = new CheckBox
        {
            Name = $"BadgeCheck_{option.ProtoId}",
            MinWidth = 26,
            VerticalAlignment = VAlignment.Center,
            ToolTip = Capitalize(option.Name),
        };
        check.TextureRect.AddStyleClass(MonotoneCheckBox.StyleClassMonotoneCheckBox);
        var row = new BoxContainer { SeparationOverride = 5, Children = { card, check } };
        var entry = new Entry(option, roles, title, card, check, row);
        card.OnPressed += _ => FocusEntry(entry);
        check.OnToggled += _ =>
        {
            FocusEntry(entry);
            RefreshSelection();
        };
        return entry;
    }

    private void Filter()
    {
        var query = _search.Text.Trim();
        foreach (var entry in _entries)
        {
            var match = query.Length == 0 ? null : entry.Roles.FirstOrDefault(role =>
                role.Contains(query, StringComparison.OrdinalIgnoreCase));
            entry.Row.Visible = match != null || entry.Option.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.Option.Department.Contains(query, StringComparison.OrdinalIgnoreCase);
            var job = match ?? entry.Roles.FirstOrDefault(role =>
                role.Equals(_state?.PassportJobTitle, StringComparison.OrdinalIgnoreCase)
                || role.Equals(_state?.PassportAdditionalJob, StringComparison.OrdinalIgnoreCase));
            SetStatus(entry.Title, job ?? entry.Roles.FirstOrDefault() ?? entry.Option.Department);
        }

        var active = _entries.FirstOrDefault(e => e.Row.Visible && e.Option.ProtoId == _focused)
                     ?? _entries.FirstOrDefault(e => e.Row.Visible);
        if (active != null)
            FocusEntry(active);
        else
        {
            _details.RemoveAllChildren();
            _details.AddChild(TextBlock(Loc.GetString(_entries.Count == 0 ? "badge-printer-empty" : "badge-printer-no-match")));
        }
    }

    private void FocusEntry(Entry entry)
    {
        var option = entry.Option;
        _focused = option.ProtoId;
        entry.Card.Pressed = true;
        _details.RemoveAllChildren();
        var header = Column(3);
        var name = Capitalize(option.Name);
        header.AddChild(new Label { Text = name, ClipText = true, ToolTip = name, StyleClasses = { StyleClass.LabelHeading } });
        header.AddChild(TextBlock(option.Department));
        _details.AddChild(WithIcon(Icon(option.IconRsi, option.IconState), 64, header, KeyTint(option.ProtoId)));
        _details.AddChild(Divider());
        if (entry.Roles.Count > 0)
        {
            _details.AddChild(new Label { Text = Loc.GetString("badge-printer-roles"), StyleClasses = { StyleClass.LabelKeyText } });
            _details.AddChild(TextBlock(string.Join(", ", entry.Roles)));
        }
        else
            _details.AddChild(TextBlock(Loc.GetString("badge-printer-extra-access")));

        if (_prototypes.TryIndex<EntityPrototype>(option.ProtoId, out var proto)
            && proto.TryGetComponent<BadgeComponent>(out var badge, _entities.ComponentFactory))
        {
            var access = badge.AccessTags.Select(id => _prototypes.Index(id).GetAccessLevelName()).OrderBy(x => x);
            _details.AddChild(new Label { Text = Loc.GetString("badge-printer-access-areas"), StyleClasses = { StyleClass.LabelKeyText } });
            _details.AddChild(TextBlock(string.Join(", ", access)));
        }
        else if (!string.IsNullOrWhiteSpace(option.Description))
            _details.AddChild(TextBlock(option.Description));

        if (!string.IsNullOrWhiteSpace(option.Warning))
        {
            var warning = TextBlock(option.Warning);
            warning.Modulate = Color.FromHex("#F19389");
            _details.AddChild(warning);
        }
        if (option.Remaining is { } remaining)
            _details.AddChild(TextBlock(Loc.GetString("badge-printer-remaining", ("count", remaining))));
    }

    private IEnumerable<Entry> Selected() => _entries.Where(e => e.Check.Pressed && e.Option.Remaining != 0);

    private void RefreshSelection()
    {
        if (_state is not { } state)
            return;

        var names = Selected().Select(e => Capitalize(e.Option.Name)).ToList();
        var count = names.Count;
        var full = state.PrintLimit is { } limit && count >= limit;
        foreach (var entry in _entries)
            entry.Check.Disabled = entry.Option.Remaining == 0 || full && !entry.Check.Pressed;

        _count.Text = state.PrintLimit is { } max
            ? Loc.GetString("badge-printer-capacity", ("count", count), ("max", max))
            : Loc.GetString("badge-printer-selected", ("count", count));
        _clear.Disabled = count == 0;
        var blocker = !state.HasCard ? _card.Text : !state.HasPermit ? _permit.Text :
            state.PrintLimit is { } capacity && (capacity == 0 || count > capacity)
                ? Loc.GetString("badge-printer-not-enough-space") : null;
        _print.Disabled = blocker != null || count == 0;
        _print.ToolTip = blocker ?? (count == 0 ? Loc.GetString("badge-printer-no-selection") : null);
        SetStatus(_selection, count == 0 ? Loc.GetString("badge-printer-check-hint") : string.Join(", ", names));
    }

    private Texture Icon(string path, string state) =>
        _sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath(path), state));

    private static string Capitalize(string name) => Loc.GetString("badge-printer-key-name", ("name", name));
    private static Label Status() => new()
    {
        ClipText = true,
        HorizontalExpand = true,
        MouseFilter = MouseFilterMode.Pass,
        VerticalAlignment = VAlignment.Center,
    };

    private static void SetStatus(Label label, string text) => label.Text = label.ToolTip = text;

    private static RichTextLabel TextBlock(string text)
    {
        var label = new RichTextLabel();
        label.SetMessage(text);
        return label;
    }

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
    };

    private static Separator Divider() => new() { StyleClasses = { StyleClass.LowDivider } };

    private static Color KeyTint(string id) => id == "BadgeMaintenance" ? Color.FromHex("#95E8FF") : Color.White;

    private static BoxContainer WithIcon(Texture texture, int size, Control text, Color tint)
    {
        text.VerticalAlignment = VAlignment.Center;
        text.HorizontalExpand = true;
        var icon = new TextureRect
        {
            Texture = texture,
            Modulate = tint,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(size),
            VerticalAlignment = VAlignment.Center,
        };
        return new BoxContainer { HorizontalExpand = true, SeparationOverride = 10, Children = { icon, text } };
    }

    private static Button Command(string key) => new MonotoneButton
    {
        Text = Loc.GetString(key),
        Disabled = true,
        MinHeight = 32,
        VerticalAlignment = VAlignment.Center,
    };

    private sealed record Entry(BadgePrinterOptionData Option, List<string> Roles, Label Title, RoleButton Card, CheckBox Check, BoxContainer Row);

    private sealed class RoleButton : ContainerButton
    {
        private static readonly StyleBoxFlat Normal = new(Color.FromHex("#232328"));
        private static readonly StyleBoxFlat Hover = new(Color.FromHex("#303036"));
        private static readonly StyleBoxFlat Selected = new(Color.FromHex("#3A3A42"))
        {
            BorderColor = Color.FromHex("#CACAD0"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 0,
        };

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
