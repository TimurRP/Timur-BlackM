using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Fabricator;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Ui = Content.Client._BlackM.CrystalResearch.ZenResearchUi;

namespace Content.Client._BlackM.Fabricator;

public sealed partial class BlackMFabricatorWindow : FancyWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private IConfigurationManager _configuration = default!;

    public event Action<BlackMFabricatorAction, string?>? Request;

    private const string Resin = "BlackMResin";

    private enum Category : byte { Modules, Exchanges, Ammo, Weapons }
    private enum Availability : byte { Working, MissingItem, Incompatible, MissingResin, Ready }

    private sealed record RecipeTile(Category Category, ContainerButton Button, RichTextLabel State, TextureRect? RequiredInputIcon);

    private readonly GridContainer _grid = new()
    {
        Name = "RecipeGrid",
        Columns = 3,
        VSeparationOverride = 5,
        HSeparationOverride = 5,
        HorizontalExpand = true,
    };

    private readonly BlackMFabricatorTypography _typography;
    private readonly Label _amount;
    private readonly RichTextLabel _input;
    private readonly TextureRect _inputIcon = Ui.Image(22);
    private readonly RichTextLabel _title;
    private readonly RichTextLabel _status;
    private readonly Label _orderType;
    private readonly RichTextLabel _orderHint;
    private readonly RichTextLabel _inputStatus;
    private readonly RichTextLabel _flowResinText;
    private readonly TextureRect _flowInputIcon = Ui.Image(34);
    private readonly TextureRect _outputIcon = Ui.Image(53);
    private readonly Control _flowPlus;
    private readonly PanelContainer _flowInput;
    private readonly ScrollContainer _workspace;
    private readonly ScrollContainer _catalog;
    private readonly BoxContainer _supply;
    private readonly FabricatorMotion _motion;
    private Category? _paintedCategory;
    private string? _paintedRecipe;
    private Availability? _paintedAvailability;
    private readonly Button _insert;
    private readonly Button _returnResin;
    private readonly Button _returnItem;
    private readonly Button _build;
    private readonly Dictionary<BlackMFabricatorRecipePrototype, RecipeTile> _recipes = new();
    private readonly Dictionary<Category, Button> _tabs = new();
    private readonly Dictionary<Category, BlackMFabricatorRecipePrototype> _remembered = new();
    private BlackMFabricatorRecipePrototype? _selected;
    private BlackMFabricatorState _state = new(0, null, null);
    private Category _category;

    public BlackMFabricatorWindow()
    {
        IoCManager.InjectDependencies(this);
        _typography = new BlackMFabricatorTypography(IoCManager.Resolve<IResourceCache>());
        Title = Loc.GetString("blackm-fabricator-title");
        var windowTitle = FindControl<Label>("WindowTitle");
        windowTitle.FontOverride = _typography.Headline;
        windowTitle.FontColorOverride = BlackMFabricatorStyle.Text;
        _amount = LabelText("", "ResinAmount", emphasis: true);
        _input = TextLine("", "Equipment");
        _title = TextLine("", "RecipeTitle", emphasis: true);
        _status = TextLine("", "RecipeStatus", emphasis: true);
        _orderType = LabelText("", "OrderType", emphasis: true);
        _orderType.FontOverride = _typography.Headline;
        _orderHint = TextLine("", "OrderHint");
        _inputStatus = TextLine("", "FlowInputState", emphasis: true);
        _flowResinText = TextLine("", "FlowResinText", emphasis: true);
        _flowPlus = Symbol("+");
        _insert = new BlackMFabricatorButton(_typography.Emphasis) { Name = "Insert", MinHeight = 34 };
        _returnResin = new BlackMFabricatorButton(_typography.Body) { Name = "ReturnResin", MinHeight = 28 };
        _returnItem = new BlackMFabricatorButton(_typography.Body) { Name = "ReturnItem", MinHeight = 28 };
        _build = new BlackMFabricatorButton(_typography.Emphasis, true) { Name = "Fabricate", MinHeight = 37 };
        MinSize = new Vector2(520, 396);
        SetSize = new Vector2(664, 515);

        var body = Column(7, 8);
        body.VerticalExpand = true;
        ContentsContainer.AddChild(body);

        Wire(_insert, "blackm-fabricator-insert", BlackMFabricatorAction.Insert);
        _insert.ToolTip = Loc.GetString("blackm-fabricator-hint");
        Wire(_returnResin, "blackm-fabricator-return-resin", BlackMFabricatorAction.ReturnResin);
        Wire(_returnItem, "blackm-fabricator-return-item", BlackMFabricatorAction.ReturnItem);
        var resinSlot = Slot(Ui.Image(22, Resin), _amount, _returnResin, 126);
        resinSlot.HorizontalExpand = false;
        var slots = Row(6, resinSlot, Slot(_inputIcon, _input, _returnItem, 150));
        _insert.VerticalAlignment = VAlignment.Center;
        _supply = Row(6, slots, _insert);
        body.AddChild(_supply);

        var categories = new BoxContainer { SeparationOverride = 4, HorizontalExpand = true };
        AddTab(categories, Category.Modules, "blackm-fabricator-tab-modules");
        AddTab(categories, Category.Exchanges, "blackm-fabricator-tab-exchanges");
        AddTab(categories, Category.Ammo, "blackm-fabricator-tab-ammo");
        AddTab(categories, Category.Weapons, "blackm-fabricator-tab-weapons");
        var work = Column(6, 0);
        work.VerticalExpand = true;
        work.AddChild(categories);
        _workspace = new ScrollContainer
        {
            Name = "FabricatorWorkspace",
            HScrollEnabled = false,
            VScrollEnabled = false,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { work },
        };
        body.AddChild(_workspace);

        foreach (var recipe in _prototypes.EnumeratePrototypes<BlackMFabricatorRecipePrototype>()
                     .OrderBy(r => r.ResinCost)
                     .ThenBy(r => r.ID, StringComparer.Ordinal))
        {
            var category = recipe.EmptyFirearm ? Category.Weapons : recipe.ResolveInput(_state.CanonicalKovak) != null
                ? Category.Exchanges
                : _prototypes.Index(recipe.Output).HasComp<BlackMFabricatorUpgradeComponent>(_components)
                    ? Category.Modules
                    : Category.Ammo;
            AddRecipe(recipe, category);
        }

        _catalog = new ScrollContainer
        {
            Name = "RecipeList",
            HScrollEnabled = false,
            MinHeight = 60,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { _grid },
        };
        work.AddChild(_catalog);

        var order = Column(4, 6);
        order.Name = "OrderSummary";
        var direction = LabelText(Loc.GetString("blackm-fabricator-flow-direction"), "FlowDirection", false);
        direction.FontColorOverride = BlackMFabricatorStyle.Accent;
        order.AddChild(Row(9, _orderType, direction));
        var resin = Ingredient("FlowResin", Ui.Image(36, Resin), _flowResinText, 105);
        resin.HorizontalExpand = false;
        _flowInput = Ingredient("FlowInput", _flowInputIcon, _inputStatus, 110);
        var output = Ingredient("FlowOutput", _outputIcon, _title, 120, result: true);
        output.SizeFlagsStretchRatio = 1.45f;
        var animationAccent = new FabricatorMotionAccent { Name = "ResultAccent" };
        output.AddChild(animationAccent);
        _motion = new FabricatorMotion(_grid, output, _status, animationAccent);
        var arrow = Symbol("→", large: true);
        arrow.Name = "FlowArrow";
        var flow = Row(8, resin, _flowPlus, _flowInput, arrow, output);
        flow.Name = "MaterialFlow";
        order.AddChild(flow);
        order.AddChild(_orderHint);
        work.AddChild(Panel(order, BlackMFabricatorStyle.UtilityPanel));

        _build.OnPressed += _ =>
        {
            if (_selected != null && !_build.Disabled)
                Request?.Invoke(BlackMFabricatorAction.Fabricate, _selected.ID);
        };
        var footer = Row(9, _status, _build);
        footer.Name = "OrderResult";
        footer.MinHeight = 36;
        body.AddChild(footer);

        OnOpen += () =>
        {
            if (!ReducedMotion)
            {
                _motion.BeginCatalog();
                _motion.BeginResult();
            }

            var available = UserInterfaceManager.WindowRoot.Size - new Vector2(16);
            if (available.X <= 0 || available.Y <= 0)
                return;
            MinSize = Vector2.Min(MinSize, available);
            SetSize = Vector2.Min(SetSize, available);
        };

        ShowCategory(Category.Modules);
        Refresh(_state);
    }

    private bool ReducedMotion => _configuration.GetCVar(CCVars.ReducedMotion);

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_motion is { Running: true })
            _motion.Update(args.DeltaSeconds, ReducedMotion);
    }

    private void UpdateMotion(string recipe, Availability availability)
    {
        var categoryChanged = _paintedCategory != _category;
        var recipeChanged = _paintedRecipe != recipe;
        var availabilityChanged = _paintedAvailability != availability;

        _paintedCategory = _category;
        _paintedRecipe = recipe;
        _paintedAvailability = availability;
        if (!IsOpen || ReducedMotion)
            return;

        if (categoryChanged)
            _motion.BeginCatalog();
        if (recipeChanged || availabilityChanged && availability == Availability.Ready)
            _motion.BeginResult();
        if (availabilityChanged)
            _motion.BeginStatus();
    }

    protected override void Resized()
    {
        base.Resized();
        if (_grid == null || _supply == null || _workspace == null || _catalog == null)
            return;

        _grid.Columns = Size.X >= 639 ? 3 : Size.X >= 450 ? 2 : 1;
        _supply.Orientation = Size.X < 475 ? BoxContainer.LayoutOrientation.Vertical
            : BoxContainer.LayoutOrientation.Horizontal;
        var compact = Size.Y < 482;
        _workspace.VScrollEnabled = compact;
        _catalog.VScrollEnabled = !compact;
        _catalog.ReturnMeasure = compact;
        _catalog.MinHeight = compact ? 0 : 60;
    }

    private void AddRecipe(BlackMFabricatorRecipePrototype recipe, Category category)
    {
        var title = DisplayName(recipe);
        var name = recipe.Name is { } key && Loc.TryGetString(key.Id + ".short", out var compact) ? compact : title;
        var button = new BlackMFabricatorTile
        {
            Name = recipe.ID,
            ToggleMode = true,
            MinHeight = 79,
            HorizontalExpand = true,
            ToolTip = title,
        };

        var cost = LabelText(recipe.ResinCost.ToString(), "Cost", false, emphasis: true);
        cost.FontColorOverride = BlackMFabricatorStyle.Accent;
        var miniFormula = Row(3, Ui.Image(14, Resin), cost);
        TextureRect? requiredInputIcon = null;
        if (recipe.ResolveInput(_state.CanonicalKovak) is { } input)
        {
            miniFormula.AddChild(Symbol("+"));
            requiredInputIcon = Ui.Image(17, input.Id);
            requiredInputIcon.Name = "RecipeInputIcon";
            miniFormula.AddChild(requiredInputIcon);
        }
        miniFormula.AddChild(Symbol("→"));
        miniFormula.AddChild(Ui.Image(23, recipe.Output.Id));
        var state = TextLine("", "TileState");
        var contents = Column(3, 5);
        contents.AddChild(TextLine(name, emphasis: true));
        contents.AddChild(miniFormula);
        contents.AddChild(state);
        button.AddChild(contents);
        button.OnPressed += _ => Select(recipe);
        _recipes.Add(recipe, new RecipeTile(category, button, state, requiredInputIcon));
        _grid.AddChild(button);
    }

    private static PanelContainer Slot(TextureRect icon, Control label, Button eject, int minWidth)
    {
        var block = Column(3, 4);
        block.AddChild(Row(4, icon, label));
        block.AddChild(eject);
        var card = Panel(block, BlackMFabricatorStyle.UtilityPanel);
        card.MinWidth = minWidth;
        return card;
    }

    private static PanelContainer Ingredient(string id, TextureRect item, Control label, int minWidth, bool result = false)
    {
        var content = Column(3, 4);
        item.HorizontalAlignment = HAlignment.Center;
        label.HorizontalAlignment = HAlignment.Center;
        label.HorizontalExpand = false;
        content.AddChild(item);
        content.AddChild(label);
        var panel = Panel(content, result ? BlackMFabricatorStyle.ResultPanel : BlackMFabricatorStyle.MaterialPanel);
        panel.Name = id;
        panel.MinWidth = minWidth;
        panel.MinHeight = 82;
        return panel;
    }

    private static BoxContainer Column(int gap, int inset) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        SeparationOverride = gap,
        Margin = new Thickness(inset),
    };

    private static BoxContainer Row(int gap, params Control[] children)
    {
        var row = new BoxContainer { HorizontalExpand = true, SeparationOverride = gap };
        foreach (var child in children)
            row.AddChild(child);
        return row;
    }

    private static PanelContainer Panel(Control content, StyleBoxFlat surface) => new()
    {
        PanelOverride = surface,
        ModulateSelfOverride = Color.White,
        HorizontalExpand = true,
        Children = { content },
    };

    private Label LabelText(string value, string? name = null, bool expand = true, bool emphasis = false) => new()
    {
        Name = name,
        Text = value,
        HorizontalExpand = expand,
        VerticalAlignment = VAlignment.Center,
        FontOverride = emphasis ? _typography.Emphasis : _typography.Body,
        FontColorOverride = emphasis ? BlackMFabricatorStyle.Text : BlackMFabricatorStyle.Secondary,
    };

    private RichTextLabel TextLine(string value, string? name = null, bool emphasis = false)
    {
        var label = new RichTextLabel
        {
            Name = name,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            Stylesheet = emphasis ? _typography.EmphasisText : _typography.BodyText,
        };
        label.SetMessage(value, emphasis ? BlackMFabricatorStyle.Text : BlackMFabricatorStyle.Secondary);
        return label;
    }

    private Label Symbol(string value, bool large = false)
    {
        var symbol = LabelText(value, null, false, emphasis: true);
        symbol.FontOverride = large ? _typography.Arrow : _typography.Emphasis;
        symbol.FontColorOverride = BlackMFabricatorStyle.Accent;
        return symbol;
    }

    private void Wire(Button button, string key, BlackMFabricatorAction action)
    {
        button.Text = Loc.GetString(key);
        button.OnPressed += _ => Request?.Invoke(action, null);
    }

    private void AddTab(BoxContainer tabs, Category category, string key)
    {
        var button = new BlackMFabricatorButton(_typography.Emphasis)
        {
            Name = category.ToString(),
            Text = Loc.GetString(key),
            HorizontalExpand = true,
            MinHeight = 29,
            ToggleMode = true,
        };
        button.OnPressed += _ => ShowCategory(category);
        _tabs.Add(category, button);
        tabs.AddChild(button);
    }

    private void ShowCategory(Category category)
    {
        _category = category;
        _selected = _remembered.GetValueOrDefault(category) ??
            _recipes.Keys.FirstOrDefault(recipe => _recipes[recipe].Category == category &&
                _state.Input is { } input && recipe.Accepts(input, _state.CanonicalKovak)) ??
            _recipes.Keys.FirstOrDefault(recipe => _recipes[recipe].Category == category);
        ShowRecipe();
    }

    private void Select(BlackMFabricatorRecipePrototype recipe)
    {
        _category = _recipes[recipe].Category;
        _selected = recipe;
        _remembered[_category] = recipe;
        ShowRecipe();
    }

    private string DisplayName(BlackMFabricatorRecipePrototype recipe) =>
        recipe.Name is { } name ? Loc.GetString(name) : _prototypes.Index(recipe.Output).Name;

    public void Refresh(BlackMFabricatorState state)
    {
        var modeChanged = state.CanonicalKovak != _state.CanonicalKovak;
        var changed = state.Input != _state.Input;
        _state = state;
        if (modeChanged)
            RefreshRequiredInputIcons();
        _amount.Text = Loc.GetString("blackm-fabricator-count", ("amount", state.Resin));
        var loaded = state.Input is { } id ? _prototypes.Index<EntityPrototype>(id).Name : Loc.GetString("blackm-fabricator-empty");
        _input.SetMessage(loaded, BlackMFabricatorStyle.Secondary);
        _input.ToolTip = loaded;
        _inputIcon.Texture = state.Input == null ? null : Ui.Icon(state.Input);
        var busy = state.Recipe != null;
        _insert.Disabled = busy;
        _returnResin.Disabled = state.Resin <= 0 || busy;
        _returnItem.Disabled = state.Input == null || busy;

        if (state.Recipe is { } active && _prototypes.TryIndex<BlackMFabricatorRecipePrototype>(active, out var pending) &&
            _recipes.ContainsKey(pending))
        {
            Select(pending);
            return;
        }

        if (changed && state.Input is { } inserted && _selected?.Accepts(inserted, _state.CanonicalKovak) != true)
        {
            var matching = _recipes.Keys.Where(r => r.Accepts(inserted, _state.CanonicalKovak)).OrderBy(r => _recipes[r].Category != _category)
                .ThenBy(r => _recipes[r].Category).FirstOrDefault();
            if (matching != null)
            {
                Select(matching);
                return;
            }
        }

        ShowRecipe();
    }

    private void RefreshRequiredInputIcons()
    {
        foreach (var (recipe, tile) in _recipes)
        {
            if (tile.RequiredInputIcon == null || recipe.ResolveInput(_state.CanonicalKovak) is not { } input)
                continue;

            tile.RequiredInputIcon.Texture = Ui.Icon(input.Id);
            tile.Button.ToolTip = _state.CanonicalKovak && recipe.ResolveInput(false) != input
                ? DisplayName(recipe) + "\n" + _prototypes.Index(input).Name
                : DisplayName(recipe);
        }
    }

    private void ShowRecipe()
    {
        var busy = _state.Recipe != null;
        foreach (var (category, tab) in _tabs)
        {
            tab.Pressed = category == _category;
            tab.Disabled = busy;
        }

        foreach (var (entry, tile) in _recipes)
        {
            var match = entry.CanCraftWith(_state.Input, _state.CanonicalKovak);
            var shortage = Math.Max(0, entry.ResinCost - _state.Resin);
            tile.Button.Visible = tile.Category == _category;
            tile.Button.Pressed = entry == _selected;
            tile.Button.Disabled = busy;
            var state = !match
                ? Loc.GetString(entry.ResolveInput(_state.CanonicalKovak) != null ? "blackm-fabricator-tile-item" : "blackm-fabricator-tile-incompatible")
                : shortage > 0 ? Loc.GetString("blackm-fabricator-tile-short", ("amount", shortage))
                : Loc.GetString("blackm-fabricator-ready");
            tile.State.SetMessage(state, match && shortage == 0 ? BlackMFabricatorStyle.Ready : BlackMFabricatorStyle.Secondary);
        }

        if (_selected is not { } recipe)
        {
            _build.Disabled = true;
            return;
        }

        var output = _prototypes.Index(recipe.Output);
        var name = DisplayName(recipe);
        _outputIcon.Texture = Ui.Icon(output.ID);
        _title.SetMessage(name, BlackMFabricatorStyle.Text);
        _orderType.Text = Loc.GetString(_category switch
        {
            Category.Weapons => "blackm-fabricator-tab-weapons",
            Category.Exchanges => "blackm-fabricator-flow-exchange",
            Category.Ammo => "blackm-fabricator-flow-ammo",
            _ => "blackm-fabricator-flow-module",
        });

        _orderType.Text += " · " + Loc.GetString("blackm-fabricator-build-time", ("seconds", recipe.BuildSeconds));
        var accepted = recipe.CanCraftWith(_state.Input, _state.CanonicalKovak);
        var affordable = _state.Resin >= recipe.ResinCost;
        _flowResinText.SetMessage(Loc.GetString("blackm-fabricator-flow-resin", ("amount", recipe.ResinCost)),
            affordable ? BlackMFabricatorStyle.Accent : BlackMFabricatorStyle.Warning);
        var requiredInput = recipe.ResolveInput(_state.CanonicalKovak);
        var requiresEquipment = requiredInput != null;
        _flowInput.Visible = _flowPlus.Visible = requiresEquipment;
        if (requiredInput is { } input)
        {
            var equipment = _prototypes.Index(input).Name;
            _flowInputIcon.Texture = Ui.Icon(input.Id);
            _flowInput.ToolTip = equipment;
            _inputStatus.SetMessage(equipment, accepted ? BlackMFabricatorStyle.Text : BlackMFabricatorStyle.Warning);
            _inputStatus.ToolTip = equipment;
        }

        var hint = recipe.EmptyFirearm ? Loc.GetString("blackm-fabricator-empty-firearm")
            : !requiresEquipment ? output.Description : Loc.GetString("blackm-fabricator-confirm");
        _orderHint.SetMessage(hint, BlackMFabricatorStyle.Secondary);
        _orderHint.ToolTip = !requiresEquipment && recipe.Compatible.Count != 0
            ? hint + "\n" + Loc.GetString("blackm-fabricator-target", ("items",
                string.Join(", ", recipe.Compatible.Select(id => _prototypes.Index(id).Name))))
            : hint;
        _orderHint.Visible = !string.IsNullOrWhiteSpace(hint);
        _build.Disabled = busy || !accepted || !affordable;
        _build.Text = busy ? Loc.GetString("blackm-fabricator-progress")
            : Loc.GetString(!requiresEquipment ? "blackm-fabricator-craft" : "blackm-fabricator-exchange",
                ("amount", recipe.ResinCost));
        var availability = busy ? Availability.Working
            : !accepted && requiresEquipment ? Availability.MissingItem
            : !accepted ? Availability.Incompatible
            : !affordable ? Availability.MissingResin
            : Availability.Ready;
        var status = availability switch
        {
            Availability.Working => Loc.GetString("blackm-fabricator-reserved"),
            Availability.MissingItem => Loc.GetString("blackm-fabricator-need-item"),
            Availability.Incompatible => Loc.GetString("blackm-fabricator-unsupported"),
            Availability.MissingResin => Loc.GetString("blackm-fabricator-missing", ("amount", recipe.ResinCost - _state.Resin)),
            _ => Loc.GetString("blackm-fabricator-ready"),
        };
        _status.SetMessage(status, busy ? BlackMFabricatorStyle.Accent :
            accepted && affordable ? BlackMFabricatorStyle.Ready : BlackMFabricatorStyle.Warning);
        UpdateMotion(recipe.ID, availability);
    }
}
