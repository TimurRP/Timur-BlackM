using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.CrystalResearch;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.CrystalResearch;

public sealed class ZenResearchConsoleWindow : FancyWindow
{
    public event Action<string, bool>? Purchase;
    private readonly Label _breakthroughs = ZenResearchUi.Label();
    private readonly Label _points = ZenResearchUi.Label();
    private readonly RichTextLabel _status = ZenResearchUi.Text();
    private readonly BoxContainer _orders = ZenResearchUi.Column(8);
    private readonly BoxContainer _catalog;
    private readonly ScrollContainer _orderScroll;
    private readonly BoxContainer _list = ZenResearchUi.Column(5);
    private readonly Dictionary<string, ContainerButton> _buttons = new();
    private readonly ScrollContainer _detailScroll;
    private readonly ScrollContainer _listScroll;
    private readonly Label _name = ZenResearchUi.Label(style: StyleClass.LabelHeading);
    private readonly RichTextLabel _subtitle = ZenResearchUi.Text();
    private readonly Label _taskHeading = ZenResearchUi.Label(Loc.GetString("zen-lab-task-heading"));
    private readonly Label _journalHeading = ZenResearchUi.Label(Loc.GetString("zen-crystal-ui-journal"));
    private readonly RichTextLabel _description = ZenResearchUi.Text();
    private readonly RichTextLabel _task = ZenResearchUi.Text();
    private readonly RichTextLabel _numbers = ZenResearchUi.Text();
    private readonly PanelContainer _numbersRow;
    private readonly PanelContainer _taskRow;
    private readonly TextureRect _preview = ZenResearchUi.Image(64);
    private readonly Button _confirm = new() { HorizontalExpand = true, MinHeight = 32, Disabled = true, Visible = false };
    private enum View { Samples, Perks, Supplies, Orders }
    private readonly Dictionary<View, Button> _modes = new();
    private View _view;
    private string? _selectedSample;
    private string _shownJournal = "";
    private int? _shownSample;
    private readonly OptionButton _category = new() { HorizontalExpand = true };
    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private ZenResearchConsoleState _state = new();
    private string? _selectedPerk;
    private string? _selectedSupply;
    private bool Perks => _view == View.Perks;
    private bool Samples => _view == View.Samples;
    private int _categoryId = -1;
    private string? _previewId;

    public ZenResearchConsoleWindow()
    {
        Title = Loc.GetString("zen-research-ui-title");
        MinSize = new Vector2(700, 460);
        SetSize = new Vector2(800, 560);
        var root = ZenResearchUi.Body();
        var summary = ZenResearchUi.Column(5);
        var balances = new BoxContainer { SeparationOverride = 16 };
        balances.AddChild(_breakthroughs);
        balances.AddChild(_points);
        summary.AddChild(balances);
        summary.AddChild(_status);
        root.AddChild(ZenResearchUi.Row(ZenResearchUi.WithIcon(ZenResearchUi.Image(32, "ComputerZenResearchConsole"), summary)));
        var modes = new BoxContainer { SeparationOverride = 4 };
        foreach (var view in Enum.GetValues<View>())
        {
            var button = new Button
            {
                Text = Loc.GetString("zen-lab-tab-" + view.ToString().ToLowerInvariant()),
                ToggleMode = true, HorizontalExpand = true, MinHeight = 32, Pressed = view == View.Samples,
            };
            button.OnPressed += _ => SelectMode(view);
            _modes.Add(view, button);
            modes.AddChild(button);
        }
        root.AddChild(modes);

        var left = ZenResearchUi.Column(5);
        _search.PlaceHolder = Loc.GetString("zen-lab-ui-search");
        _search.OnTextChanged += _ => RefreshFilter();
        _category.AddItem(Loc.GetString("zen-lab-category-all"), -1);
        foreach (var category in Enum.GetValues<ZenResearchSupplyCategory>())
            _category.AddItem(Loc.GetString("zen-lab-category-" + category.ToString().ToLowerInvariant()),
                (int) category);
        _category.SelectId(-1);
        _category.Visible = false;
        _category.OnItemSelected += args =>
        {
            _categoryId = args.Id;
            _category.SelectId(args.Id);
            RefreshFilter();
        };
        left.AddChild(_search);
        left.AddChild(_category);
        _listScroll = ZenResearchUi.Scroll(_list);
        left.AddChild(_listScroll);
        var detail = ZenResearchUi.Page();
        var header = ZenResearchUi.Column(3);
        header.AddChild(_name);
        header.AddChild(_subtitle);
        detail.AddChild(ZenResearchUi.WithIcon(_preview, header));
        detail.AddChild(ZenResearchUi.Divider());
        detail.AddChild(_taskHeading);
        _taskRow = ZenResearchUi.Row(_task);
        detail.AddChild(_taskRow);
        detail.AddChild(_journalHeading);
        detail.AddChild(_description);
        _numbersRow = ZenResearchUi.Row(_numbers);
        detail.AddChild(_numbersRow);
        var right = ZenResearchUi.Column();
        _detailScroll = ZenResearchUi.Scroll(detail);
        right.AddChild(_detailScroll);
        _confirm.OnPressed += _ =>
        {
            var id = Perks ? _selectedPerk : _selectedSupply;
            if (id != null && _confirm.Visible && !_confirm.Disabled && _buttons.ContainsKey(id))
                Purchase?.Invoke(id, Perks);
        };
        right.AddChild(_confirm);
        _catalog = ZenResearchUi.Columns(left, right, 258);
        root.AddChild(_catalog);
        _orderScroll = ZenResearchUi.Scroll(_orders);
        _orderScroll.Visible = false;
        root.AddChild(_orderScroll);
        ContentsContainer.AddChild(root);
        UpdateState(_state);
    }

    private void SelectMode(View view)
    {
        if (view != _view)
            _search.Text = string.Empty;
        _view = view;
        foreach (var (mode, button) in _modes)
            button.Pressed = view == mode;
        _category.Visible = view == View.Supplies;
        _catalog.Visible = view != View.Orders;
        _orderScroll.Visible = view == View.Orders;
        if (view == View.Orders)
        {
            _confirm.Visible = false;
            UpdateOrders();
        }
        else
            RefreshFilter();
    }

    private void RefreshFilter()
    {
        _listScroll.VScroll = 0;
        _detailScroll.VScroll = 0;
        RebuildList();
    }

    public void UpdateState(ZenResearchConsoleState state)
    {
        var changed = _view switch
        {
            View.Perks => !_state.Perks.SequenceEqual(state.Perks),
            View.Supplies => !_state.Supplies.SequenceEqual(state.Supplies),
            View.Orders => !_state.Deliveries.SequenceEqual(state.Deliveries),
            _ => !_state.Samples.Select(s => (s.Number, s.Name, s.Stage))
                .SequenceEqual(state.Samples.Select(s => (s.Number, s.Name, s.Stage))),
        };
        _state = state;
        _breakthroughs.Text = Loc.GetString("zen-lab-ui-breakthroughs", ("amount", state.Breakthroughs));
        _points.Text = Loc.GetString("zen-lab-ui-points", ("amount", state.Points));
        _status.SetMessage(!state.Powered ? Loc.GetString("zen-crystal-ui-no-power") :
            !state.Connected ? Loc.GetString("zen-crystal-no-server") : Loc.GetString("zen-research-ui-connected"),
            state.Powered && state.Connected ? ZenResearchUi.Muted : ZenResearchUi.Warning);
        if (_view == View.Orders)
        {
            if (changed)
                UpdateOrders();
            return;
        }
        if (changed || _list.ChildCount == 0)
            RebuildList();
        else
            UpdateDetails();
    }

    private void UpdateOrders()
    {
        _orders.DisposeAllChildren();
        if (_state.Deliveries.Count == 0)
            _orders.AddChild(ZenResearchUi.Row(ZenResearchUi.Text(Loc.GetString("zen-lab-ui-no-deliveries"))));
        foreach (var order in _state.Deliveries.OrderBy(d => d.Delivered).ThenByDescending(d => d.Number))
        {
            var row = ZenResearchUi.Column(4);
            var title = Loc.GetString("zen-lab-order-heading", ("number", order.Number), ("name", order.Name));
            var label = ZenResearchUi.Label(title);
            label.ToolTip = title;
            row.AddChild(label);
            var status = ZenResearchUi.Text(order.Delivered
                ? Loc.GetString("zen-lab-order-delivered")
                : order.Seconds <= 0 ? Loc.GetString("zen-lab-order-waiting")
                : Loc.GetString("zen-lab-order-enroute", ("seconds", order.Seconds)));
            row.AddChild(status);
            var product = _state.Supplies.FirstOrDefault(item => item.Name == order.Name)?.Product;
            _orders.AddChild(ZenResearchUi.Row(ZenResearchUi.WithIcon(ZenResearchUi.Image(32, product ?? "ZenCrystalLaboratoryKit"), row)));
        }
    }

    private void RebuildList()
    {
        _list.DisposeAllChildren();
        _buttons.Clear();
        var filter = _search.Text.Trim();
        if (Samples)
        {
            foreach (var sample in _state.Samples.Where(s => s.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)))
                AddEntry(sample.Number.ToString(),
                    Loc.GetString("zen-lab-sample-heading", ("number", sample.Number), ("name", sample.Name)), sample.Stage, "ZenCrystalSample");
        }
        else if (Perks)
        {
            foreach (var perk in _state.Perks.Where(p =>
                         p.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)))
                AddEntry(perk.Id,
                    perk.Name,
                    Loc.GetString("zen-lab-ui-level", ("level", perk.Level), ("maximum", perk.Maximum)), "ZenResearchConsoleCircuitboard");
        }
        else
        {
            foreach (var supply in _state.Supplies.Where(s =>
                         (_categoryId == -1 || (int) s.Category == _categoryId) &&
                         s.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)))
                AddEntry(supply.Id,
                    supply.Name,
                    Loc.GetString("zen-lab-ui-supply-summary", ("cost", supply.Cost), ("stock", supply.Stock)), supply.Product);
        }

        var selected = Samples ? _selectedSample : Perks ? _selectedPerk : _selectedSupply;
        if (selected == null || !_buttons.ContainsKey(selected))
        {
            selected = _buttons.Keys.FirstOrDefault();
            if (Samples)
                _selectedSample = selected;
            else if (Perks)
                _selectedPerk = selected;
            else
                _selectedSupply = selected;
        }

        foreach (var (id, button) in _buttons)
            button.Pressed = id == selected;
        if (_buttons.Count == 0)
            _list.AddChild(ZenResearchUi.Text(Loc.GetString("zen-lab-ui-empty-list")));
        UpdateDetails();
    }

    private void AddEntry(string id, string name, string caption, string icon)
    {
        var button = new ZenResearchUi.EntryButton
        {
            ToggleMode = true,
            HorizontalExpand = true,
            MinHeight = 56,
            ToolTip = name + "\n" + caption,
        };
        var text = ZenResearchUi.Column(2);
        text.AddChild(ZenResearchUi.Label(name));
        text.AddChild(ZenResearchUi.Label(caption, StyleClass.LabelSubText));
        var content = ZenResearchUi.WithIcon(ZenResearchUi.Image(32, icon), text);
        content.Margin = new Thickness(9, 4);
        button.AddChild(content);
        button.OnPressed += _ =>
        {
            if (Samples)
                _selectedSample = id;
            else if (Perks)
                _selectedPerk = id;
            else
                _selectedSupply = id;
            foreach (var (key, entry) in _buttons)
                entry.Pressed = key == id;
            _detailScroll.VScroll = 0;
            UpdateDetails();
        };
        _buttons[id] = button;
        _list.AddChild(button);
    }

    private void ShowHeader(string title, string subtitle, string icon)
    {
        _name.Visible = true;
        _name.Text = _name.ToolTip = title;
        _subtitle.SetMessage(subtitle);
        if (_previewId == icon)
            return;
        _previewId = icon;
        _preview.Texture = ZenResearchUi.Icon(icon);
        _preview.Visible = _preview.Texture != null;
    }

    private void UpdateDetails()
    {
        var ready = _state.Powered && _state.Connected;
        _confirm.Visible = _view is View.Perks or View.Supplies;
        _description.Visible = Samples || Perks;
        _numbersRow.Visible = !Samples;
        _taskRow.Visible = _taskHeading.Visible = _journalHeading.Visible = Samples;
        if (Samples && _state.Samples.FirstOrDefault(s => s.Number.ToString() == _selectedSample) is { } sample)
        {
            _taskRow.Visible = _taskHeading.Visible = !string.IsNullOrWhiteSpace(sample.Task);
            _task.SetMessage(FormattedMessage.FromMarkupPermissive(sample.Task), ZenResearchUi.Ink);
            ShowHeader(Loc.GetString("zen-lab-sample-heading", ("number", sample.Number), ("name", sample.Name)),
                sample.Stage, "ZenCrystalSample");
            if (_shownSample != sample.Number || _shownJournal != sample.Journal)
            {
                _shownSample = sample.Number;
                _shownJournal = sample.Journal;
                if (string.IsNullOrWhiteSpace(sample.Journal))
                    _description.SetMessage(Loc.GetString("zen-lab-ui-empty-journal"), ZenResearchUi.Muted);
                else
                    _description.SetMessage(FormattedMessage.FromMarkupPermissive(sample.Journal), ZenResearchUi.Ink);
            }
        }
        else if (Perks && _state.Perks.FirstOrDefault(p => p.Id == _selectedPerk) is { } perk)
        {
            _shownSample = null;
            _description.SetMessage(perk.Description);
            var maximum = perk.Level >= perk.Maximum;
            var level = Loc.GetString("zen-lab-ui-level", ("level", perk.Level), ("maximum", perk.Maximum));
            ShowHeader(perk.Name, level, "ZenResearchConsoleCircuitboard");
            _numbersRow.Visible = !maximum;
            _numbers.SetMessage(Loc.GetString("zen-lab-ui-perk-cost", ("cost", perk.Cost)));
            _confirm.Text = maximum ? Loc.GetString("zen-lab-ui-max-level")
                : ready && _state.Breakthroughs < perk.Cost ? Loc.GetString("zen-lab-ui-need-breakthroughs")
                : Loc.GetString("zen-research-ui-unlock", ("cost", perk.Cost));
            _confirm.Disabled = !ready || maximum || _state.Breakthroughs < perk.Cost;
        }
        else if (_view == View.Supplies && _state.Supplies.FirstOrDefault(s => s.Id == _selectedSupply) is { } supply)
        {
            _shownSample = null;
            ShowHeader(supply.Name, Loc.GetString("zen-lab-category-" + supply.Category.ToString().ToLowerInvariant()), supply.Product);
            _description.SetMessage(string.Empty);
            _numbers.SetMessage(Loc.GetString("zen-lab-ui-supply-detail",
                ("cost", supply.Cost),
                ("stock", supply.Stock),
                ("seconds", supply.Seconds)));
            var full = _state.Deliveries.Count(d => !d.Delivered) >= ZenResearchConsoleComponent.MaximumPendingOrders;
            _confirm.Text = supply.Stock <= 0 ? Loc.GetString("zen-lab-ui-out-of-stock")
                : full ? Loc.GetString("zen-lab-ui-orders-full")
                : ready && _state.Points < supply.Cost ? Loc.GetString("zen-lab-ui-need-points")
                : Loc.GetString("zen-research-ui-order", ("cost", supply.Cost));
            _confirm.Disabled = !ready || supply.Stock <= 0 || _state.Points < supply.Cost || full;
        }
        else
        {
            _shownSample = null;
            _taskRow.Visible = _taskHeading.Visible = _journalHeading.Visible = false;
            _name.Visible = false;
            _previewId = null;
            _subtitle.SetMessage(Loc.GetString(Samples && _state.Samples.Count == 0
                ? "zen-lab-ui-no-samples" : "zen-lab-ui-change-filter"), ZenResearchUi.Muted);
            _description.SetMessage(string.Empty);
            _numbersRow.Visible = _confirm.Visible = _preview.Visible = false;
            _confirm.Disabled = true;
        }
    }
}
