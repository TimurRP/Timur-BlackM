using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._BlackM.Cargo.Workshop;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Cargo.Workshop;

public sealed class CargoWorkshopTerminalWindow : WorkshopWindow
{
    private readonly Label _balance = new() { StyleClasses = { StyleClass.LabelKeyText } };
    private readonly Label _refresh = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { StyleClass.LabelWeak } };
    private readonly BoxContainer _catalog = new() { SeparationOverride = 10, VerticalExpand = true };
    private readonly BoxContainer _overview = new() { SeparationOverride = 10, VerticalExpand = true };
    private readonly TextureRect _image = Preview();
    private readonly Label _name = DetailTitle();
    private readonly RichTextLabel _subtitle = new() { HorizontalExpand = true };
    private readonly WorkshopTextList _facts = new();
    private readonly WorkshopRows _entries;
    private readonly WorkshopRows _orders;
    private readonly WorkshopRows _machines;
    private readonly WorkshopTextList _deliveries = new();
    private readonly Button _accept = Command("workshop-ui-accept");
    private readonly Button _cancel = Command("workshop-ui-cancel-contract");
    private readonly Button _purchase = Command("workshop-ui-purchase");
    private readonly BoxContainer _purchaseControls = VBox(6);
    private readonly SpinBox _quantity = new() { SetWidth = 112 };
    private readonly RichTextLabel _purchaseTotal = new() { HorizontalExpand = true };
    private int _purchaseMaximum;
    private readonly LineEdit _search = new() { HorizontalExpand = true, PlaceHolder = Loc.GetString("workshop-ui-search") };
    private readonly Button[] _tabs = new Button[4];
    private WorkshopTerminalState? _state;
    private string? _selectedContract;
    private string? _selectedSupply;
    private string? _selectedRecipe;
    private readonly List<CargoWorkshopRecipePrototype> _recipeCatalog;
    private int _view;

    public CargoWorkshopTerminalWindow()
    {
        Title = Loc.GetString("workshop-ui-terminal-title");
        SetSize = new Vector2(780, 500);
        _recipeCatalog = Prototypes.EnumeratePrototypes<CargoWorkshopRecipePrototype>()
            .OrderBy(recipe => Loc.GetString(recipe.Name), StringComparer.CurrentCultureIgnoreCase).ToList();
        _entries = new WorkshopRows(this);
        _orders = new WorkshopRows(this);
        _machines = new WorkshopRows(this);
        var tabs = new BoxContainer { SeparationOverride = 4 };
        var keys = new[] { "contracts", "supplies", "workshop", "overview" };
        for (var i = 0; i < _tabs.Length; i++)
        {
            var view = i;
            var tab = new Button { Text = Loc.GetString("workshop-ui-" + keys[i]), ToggleMode = true, HorizontalExpand = true };
            tab.OnPressed += _ => ShowView(view);
            tabs.AddChild(tab);
            _tabs[i] = tab;
        }
        Root.AddChild(tabs);

        var catalogList = VBox(5);
        catalogList.SetWidth = 260;
        catalogList.HorizontalExpand = false;
        catalogList.AddChild(_search);
        catalogList.AddChild(Scroll(_entries));
        _catalog.AddChild(catalogList);
        var details = VBox(10);
        details.AddChild(DetailHeader(_image, _name, _subtitle));
        details.AddChild(Rule());
        details.AddChild(_facts);
        details.AddChild(_accept);
        details.AddChild(_cancel);
        var quantityRow = new BoxContainer { SeparationOverride = 8 };
        quantityRow.AddChild(Caption("workshop-ui-quantity"));
        quantityRow.AddChild(_quantity);
        _purchaseControls.AddChild(Rule());
        _purchaseControls.AddChild(quantityRow);
        _purchaseControls.AddChild(_purchaseTotal);
        _purchaseControls.AddChild(_purchase);
        details.AddChild(_purchaseControls);
        _quantity.InitDefaultButtons();
        _quantity.IsValid = amount => amount >= 0 && amount <= Math.Max(1, _purchaseMaximum);
        _quantity.Value = 1;
        _quantity.ToolTip = Loc.GetString("workshop-ui-quantity-tooltip");
        _quantity.LineEditControl.IsValid = text => text.Length == 0 || int.TryParse(text, out var amount) && amount >= 0;
        _quantity.ValueChanged += _ => RefreshPurchase();
        _quantity.LineEditControl.OnTextChanged += _ => RefreshPurchase();
        _catalog.AddChild(DetailPage(details));
        Root.AddChild(_catalog);

        var orders = VBox(5);
        orders.SetWidth = 260;
        orders.HorizontalExpand = false;
        orders.AddChild(Caption("workshop-ui-active-orders"));
        orders.AddChild(Scroll(_orders));
        _overview.AddChild(orders);
        var summary = VBox(10);
        summary.AddChild(Caption("workshop-ui-deliveries"));
        summary.AddChild(_deliveries);
        summary.AddChild(Rule());
        summary.AddChild(Caption("workshop-ui-machines"));
        summary.AddChild(_machines);
        _overview.AddChild(DetailPage(summary));
        Root.AddChild(_overview);
        Root.AddChild(Rule());
        Root.AddChild(new BoxContainer { SeparationOverride = 10, Children = { _refresh, _balance } });
        _entries.Selected += key =>
        {
            if (_view == 0)
                _selectedContract = key;
            else if (_view == 1)
                _selectedSupply = key;
            else
                _selectedRecipe = key;
            RefreshCatalog();
        };
        _orders.Selected += key =>
        {
            _selectedContract = key;
            _search.Text = "";
            ShowView(0);
        };
        _search.OnTextChanged += _ => RefreshCatalog();
        _accept.OnPressed += _ =>
        {
            if (SelectedContract() is { CanAccept: true, Active: false } contract)
                Send(WorkshopCommand.AcceptContract, contract.Id);
        };
        _cancel.OnPressed += _ =>
        {
            if (SelectedContract() is { Active: true } contract)
                Send(WorkshopCommand.CancelContract, contract.Number.ToString(CultureInfo.InvariantCulture));
        };
        _purchase.OnPressed += _ =>
        {
            RefreshPurchase();
            if (!_purchase.Disabled && _selectedSupply != null)
                Send(WorkshopCommand.Purchase, _selectedSupply, int.Parse(_quantity.LineEditControl.Text, CultureInfo.InvariantCulture));
        };
        ShowView(0);
    }

    public void UpdateState(WorkshopTerminalState state)
    {
        _state = state;
        _balance.Text = Loc.GetString("workshop-ui-balance", ("amount", state.Balance));
        _refresh.Text = Loc.GetString("workshop-ui-refresh", ("seconds", state.RefreshSeconds));
        _orders.Update(state.Contracts.Where(c => c.Active).Select(c => new WorkshopRowData(
            ContractKey(c), c.Name, ContractSummary(c), c.ProductProtoId)), _selectedContract);
        _deliveries.Update(state.Deliveries);
        _machines.Update(state.Machines.Select(m => new WorkshopRowData(m.Entity.ToString(), m.Name,
            Loc.GetString("workshop-ui-machine-summary", ("status", m.Status), ("progress", (int) (Math.Clamp(m.Progress, 0, 1) * 100)),
                ("input", m.InputCount), ("output", m.OutputCount)) + (m.Recipe.Length > 0 ? "\n" + m.Recipe : ""), Enabled: false)));
        RefreshCatalog();
    }

    private void ShowView(int view)
    {
        _view = view;
        for (var i = 0; i < _tabs.Length; i++)
            _tabs[i].Pressed = i == view;
        _catalog.Visible = view != 3;
        _overview.Visible = view == 3;
        RefreshCatalog();
    }

    private WorkshopContractEntry? SelectedContract() => _state?.Contracts.Find(c => ContractKey(c) == _selectedContract);

    private bool Matches(string name) => name.Contains(_search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private void RefreshCatalog()
    {
        if (_state == null || _view == 3)
            return;
        _accept.Visible = _view == 0;
        _cancel.Visible = _view == 0;
        _purchase.Visible = _view == 1;
        _purchaseControls.Visible = _view == 1;
        _accept.Disabled = _cancel.Disabled = _purchase.Disabled = true;
        if (_view == 2)
        {
            var recipes = _recipeCatalog.FindAll(r => Matches(Loc.GetString(r.Name)));
            var recipe = recipes.Find(r => r.ID == _selectedRecipe) ?? recipes.FirstOrDefault();
            _selectedRecipe = recipe?.ID;
            _entries.Update(recipes.Select(r => new WorkshopRowData(
                r.ID, Loc.GetString(r.Name), MachineName(r.Machine),
                r.Outputs.Count > 0 ? Prototypes.Index(r.Outputs.First().Key).Entity.Id : "")), _selectedRecipe);
            if (recipe == null)
            {
                ClearSelection();
                return;
            }
            SetHeader(recipe.Outputs.Count > 0 ? Prototypes.Index(recipe.Outputs.First().Key).Entity.Id : "",
                Loc.GetString(recipe.Name), MachineName(recipe.Machine));
            var facts = new List<string>
            {
                Loc.GetString("workshop-ui-seconds", ("seconds", recipe.Duration.TotalSeconds)),
                Loc.GetString("workshop-ui-recipe-inputs"),
            };
            foreach (var (id, amount) in recipe.Inputs)
                facts.Add(CommodityAmount(id.Id, amount));
            facts.Add(Loc.GetString("workshop-ui-yield"));
            foreach (var (id, amount) in recipe.Outputs)
                facts.Add(CommodityAmount(id.Id, amount));
            if (recipe.OwnedOnly)
                facts.Add(Loc.GetString("workshop-ui-owned-only"));
            _facts.Update(facts);
            return;
        }
        if (_view == 0)
        {
            var contracts = _state.Contracts.FindAll(c => Matches(c.Name));
            var contract = contracts.Find(c => ContractKey(c) == _selectedContract) ?? contracts.FirstOrDefault();
            _selectedContract = contract == null ? null : ContractKey(contract);
            _entries.Update(contracts.Select(c => new WorkshopRowData(
                ContractKey(c), c.Name, c.Active ? ContractSummary(c) : Loc.GetString("workshop-ui-offer-summary",
                    ("quantity", c.Requested), ("price", c.UnitPrice)), c.ProductProtoId)), _selectedContract);
            _orders.Update(_state.Contracts.Where(c => c.Active).Select(c => new WorkshopRowData(
                ContractKey(c), c.Name, ContractSummary(c), c.ProductProtoId)), _selectedContract);
            if (contract == null)
            {
                ClearSelection();
                return;
            }
            SetHeader(contract.ProductProtoId, contract.Name,
                Loc.GetString("workshop-ui-required-product", ("name", contract.ProductName), ("amount", contract.Requested)));
            var facts = new List<string>
            {
                Loc.GetString("workshop-ui-contract-price", ("unit", contract.UnitPrice), ("total", (long) contract.UnitPrice * contract.Requested)),
                Loc.GetString(contract.Consigned ? "workshop-ui-consigned" : "workshop-ui-owned"),
            };
            if (contract.Active)
                facts.Add(ContractSummary(contract));
            if (Prototypes.TryIndex<CargoWorkshopContractPrototype>(contract.Id, out var prototype) && prototype.Supplied.Count > 0)
            {
                facts.Add(Loc.GetString("workshop-ui-supplied"));
                foreach (var (id, amount) in prototype.Supplied)
                {
                    var commodity = Prototypes.Index(id);
                    var name = Prototypes.Index(commodity.Entity).Name;
                    facts.Add(Loc.GetString("workshop-ui-item-amount", ("name", name), ("amount", amount)));
                }
            }
            _facts.Update(facts);
            _accept.Visible = !contract.Active;
            _cancel.Visible = contract.Active;
            _accept.Disabled = contract.Active || !contract.CanAccept;
            _cancel.Disabled = !contract.Active;
        }
        else
        {
            var supplies = _state.Supplies.FindAll(s => Matches(s.Name));
            var supply = supplies.Find(s => s.Id == _selectedSupply) ?? supplies.FirstOrDefault();
            _selectedSupply = supply?.Id;
            _entries.Update(supplies.Select(s => new WorkshopRowData(s.Id, s.Name,
                Loc.GetString("workshop-ui-stock-price", ("stock", s.Stock), ("price", s.Price)), s.ProtoId)), _selectedSupply);
            if (supply == null)
            {
                RefreshPurchase();
                ClearSelection();
                return;
            }
            SetHeader(supply.ProtoId, supply.Name,
                Loc.GetString("workshop-ui-stock-price", ("stock", supply.Stock), ("price", supply.Price)));
            var facts = new List<string>();
            _facts.Visible = supply.Yield.Count > 0;
            if (supply.Yield.Count > 0)
            {
                facts.Add(Loc.GetString("workshop-ui-yield"));
                facts.AddRange(supply.Yield.Select(item => Loc.GetString("workshop-ui-item-amount", ("name", item.Name), ("amount", item.Amount))));
            }
            _facts.Update(facts);
            RefreshPurchase();
        }
    }

    private void RefreshPurchase()
    {
        var supply = _state?.Supplies.Find(s => s.Id == _selectedSupply);
        var maximum = supply?.MaximumOrder ?? 0;
        if (_purchaseMaximum != maximum)
        {
            _purchaseMaximum = maximum;
            if (!_quantity.LineEditControl.HasKeyboardFocus())
                _quantity.OverrideValue(Math.Clamp(_quantity.Value, 1, Math.Max(1, maximum)));
        }
        _quantity.SetButtonDisabled(supply == null || supply.Stock <= 0);
        _quantity.LineEditDisabled = supply == null;
        var valid = int.TryParse(_quantity.LineEditControl.Text, out var draft) && draft >= 1 && draft <= maximum;
        _purchase.Disabled = !valid || supply == null || draft > supply.Stock ||
                             (long) supply.Price * draft > Math.Max(0, _state!.Balance);
        Message(_purchaseTotal, valid && supply != null
            ? Loc.GetString("workshop-ui-purchase-total", ("amount", (long) supply.Price * draft))
            : Loc.GetString("workshop-ui-purchase-total-unavailable"));
    }

    private void SetHeader(string prototype, string title, string subtitle)
    {
        _image.Texture = Icon(prototype);
        _image.Visible = _image.Texture != null;
        _name.Text = _name.ToolTip = title;
        Message(_subtitle, subtitle);
        _facts.Visible = true;
    }

    private void ClearSelection()
    {
        SetHeader("", Loc.GetString("workshop-ui-no-selection"), "");
        _accept.Visible = _cancel.Visible = _purchaseControls.Visible = _facts.Visible = false;
    }

    private static string MachineName(WorkshopMachineKind kind) => Loc.GetString("workshop-ui-kind-" + kind.ToString().ToLowerInvariant());

    private string CommodityAmount(string id, int amount)
    {
        var commodity = Prototypes.Index<CargoWorkshopCommodityPrototype>(id);
        return Loc.GetString("workshop-ui-item-amount", ("name", Prototypes.Index(commodity.Entity).Name), ("amount", amount));
    }
}
