using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._BlackM.Cargo.Workshop;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Cargo.Workshop;

public sealed class CargoWorkshopMachineWindow : WorkshopWindow
{
    private readonly Label _power = new();
    private readonly Label _status = new() { HorizontalExpand = true, ClipText = true };
    private readonly Label _percent = new() { SetWidth = 56, Align = Label.AlignMode.Right };
    private readonly ProgressBar _progress = Progress();
    private readonly BoxContainer _details = VBox(10);
    private readonly BoxContainer _selector = VBox(5);
    private readonly WorkshopRows _stock;
    private readonly BoxContainer _recipeSection = VBox(6);
    private readonly BoxContainer _contractSection = VBox(6);
    private readonly BoxContainer _filterSection = VBox(6);
    private readonly BoxContainer _requirementsSection = VBox(6);
    private readonly BoxContainer _yieldSection = VBox(6);
    private readonly TextureRect _image = Preview();
    private readonly Label _name = DetailTitle();
    private readonly Label _kind = new() { HorizontalExpand = true, ClipText = true, StyleClasses = { StyleClass.LabelSubText } };
    private readonly WorkshopTextList _facts = new();
    private readonly Label _packingMode = new() { HorizontalExpand = true, ClipText = true, Visible = false };
    private readonly WorkshopRows _recipes;
    private readonly WorkshopRows _contracts;
    private readonly WorkshopRows _filters;
    private readonly WorkshopRows _requirements;
    private readonly WorkshopRows _yield;
    private readonly BoxContainer _inputSection = VBox(5);
    private readonly BoxContainer _outputSection = VBox(5);
    private readonly WorkshopRows _inputs;
    private readonly WorkshopRows _outputs;
    private readonly Label _inputCount = new() { ClipText = true, HorizontalExpand = true };
    private readonly Label _outputCount = new() { ClipText = true, HorizontalExpand = true };
    private readonly Button _run = Command("workshop-ui-enable");
    private readonly Button _cancel = Command("workshop-ui-cancel-job");
    private readonly Button _pack = Command("workshop-ui-pack");
    private readonly Button _ejectInput;
    private readonly Button _ejectOutput;
    private WorkshopMachineState? _state;
    private string? _selectedContract;
    private string _bufferView = "input";

    public CargoWorkshopMachineWindow()
    {
        Title = Loc.GetString("workshop-ui-machine-title");
        SetSize = new Vector2(770, 530);
        _stock = new WorkshopRows(this);
        _recipes = new WorkshopRows(this);
        _contracts = new WorkshopRows(this);
        _filters = new WorkshopRows(this);
        _requirements = new WorkshopRows(this);
        _yield = new WorkshopRows(this);
        _inputs = new WorkshopRows(this);
        _outputs = new WorkshopRows(this);
        _ejectInput = EjectButton("workshop-ui-eject-input");
        _ejectOutput = EjectButton("workshop-ui-eject-output");
        Root.AddChild(new BoxContainer { SeparationOverride = 8, Children = { _status, _power, _percent } });
        Root.AddChild(_progress);

        AddSection(_selector, _recipeSection, "workshop-ui-recipes", _recipes);
        AddSection(_selector, _contractSection, "workshop-ui-active-orders", _contracts);
        AddSection(_selector, _filterSection, "workshop-ui-filter", _filters);
        _selector.AddChild(_stock);
        var rail = Scroll(_selector);
        rail.HorizontalExpand = false;
        rail.SetWidth = 260;

        _details.AddChild(DetailHeader(_image, _name, _kind));
        _details.AddChild(Rule());
        _details.AddChild(_facts);
        _details.AddChild(_packingMode);
        _details.AddChild(_pack);
        AddSection(_details, _requirementsSection, "workshop-ui-requirements", _requirements);
        AddSection(_details, _yieldSection, "workshop-ui-yield", _yield);
        AddInventory(_inputSection, _inputCount, _ejectInput, _inputs);
        AddInventory(_outputSection, _outputCount, _ejectOutput, _outputs);
        Root.AddChild(new BoxContainer
        {
            VerticalExpand = true,
            SeparationOverride = 10,
            Children = { rail, DetailPage(_details) },
        });
        Root.AddChild(new BoxContainer { SeparationOverride = 8, Children = { _run, _cancel } });
        _stock.Selected += id =>
        {
            _bufferView = id;
            RefreshSelection();
        };
        _recipes.Selected += id =>
        {
            if (_state is { Powered: true, Working: false } && _state.Recipes.Any(r => r.Id == id))
                Send(WorkshopCommand.SelectRecipe, id);
        };
        _contracts.Selected += key =>
        {
            _selectedContract = key;
            RefreshSelection();
        };
        _filters.Selected += id =>
        {
            if (_state is { Kind: WorkshopMachineKind.Sorter, Powered: true } && (id.Length == 0 || _state.Commodities.Any(c => c.Id == id)))
                Send(WorkshopCommand.SetFilter, id);
        };
        _run.OnPressed += _ =>
        {
            if (_state != null)
                Send(WorkshopCommand.Toggle);
        };
        _cancel.OnPressed += _ => Send(WorkshopCommand.CancelJob);
        _ejectInput.OnPressed += _ => Send(WorkshopCommand.EjectInput);
        _ejectOutput.OnPressed += _ => Send(WorkshopCommand.EjectOutput);
        _inputs.Selected += id => Send(WorkshopCommand.EjectInput, id);
        _outputs.Selected += id => Send(WorkshopCommand.EjectOutput, id);
        _pack.OnPressed += _ =>
        {
            if (SelectedContract() is { } contract)
                Send(WorkshopCommand.Pack, contract.Number.ToString(CultureInfo.InvariantCulture));
        };
        _pack.Visible = false;
    }

    private static void AddSection(BoxContainer parent, BoxContainer section, string key, WorkshopRows rows)
    {
        section.AddChild(Caption(key));
        section.AddChild(rows);
        parent.AddChild(section);
    }

    private void AddInventory(BoxContainer section, Label count, Button eject, WorkshopRows rows)
    {
        section.AddChild(Rule());
        section.AddChild(new BoxContainer { SeparationOverride = 8, Children = { count, eject } });
        section.AddChild(rows);
        _details.AddChild(section);
    }

    public void UpdateState(WorkshopMachineState state)
    {
        _state = state;
        Title = state.Name;
        _kind.Text = state.Kind == 0 ? "" : Loc.GetString("workshop-ui-kind-" + state.Kind.ToString().ToLowerInvariant());
        _power.Text = Loc.GetString(state.Powered ? "workshop-ui-powered" : "workshop-ui-no-power");
        _power.FontColorOverride = state.Powered ? Accent : Warning;
        _status.Text = state.Status;
        _status.ToolTip = state.Status;
        _status.FontColorOverride = !state.Powered ? Warning : state.Working ? Accent : TextMain;
        _progress.Value = Math.Clamp(state.Progress, 0, 1);
        _percent.Text = Loc.GetString("workshop-ui-progress", ("percent", (int) (_progress.Value * 100)));
        _stock.Visible = state.Kind == WorkshopMachineKind.Buffer;
        _recipeSection.Visible = state.Kind is not (WorkshopMachineKind.Packer or WorkshopMachineKind.Sorter or WorkshopMachineKind.Buffer);
        _contractSection.Visible = state.Kind == WorkshopMachineKind.Packer;
        _filterSection.Visible = state.Kind == WorkshopMachineKind.Sorter;
        _pack.Visible = _contractSection.Visible;
        _packingMode.Visible = _contractSection.Visible;
        _packingMode.Text = Loc.GetString(state.Enabled ? "workshop-ui-packer-auto-on" : "workshop-ui-packer-auto-off");
        _packingMode.FontColorOverride = state.Enabled ? Accent : Muted;
        _packingMode.ToolTip = Loc.GetString("workshop-ui-packer-toggle-tooltip", ("batch", CargoWorkshopLimits.AutomaticShipmentBatch));
        _recipes.Update(state.Recipes.Select(r => new WorkshopRowData(r.Id, r.Name,
            Loc.GetString("workshop-ui-process-summary", ("machine", r.Machine), ("seconds", r.Seconds)),
            r.Outputs.FirstOrDefault()?.ProtoId ?? "", state.Powered && !state.Working)), state.RecipeId);
        _filters.Update(new[] { new WorkshopRowData("", Loc.GetString("workshop-ui-no-filter"), Enabled: state.Powered) }.Concat(
            state.Commodities.Select(c => new WorkshopRowData(c.Id, c.Name, Proto: c.ProtoId, Enabled: state.Powered))), state.FilterId);
        _inputCount.Text = Loc.GetString("workshop-ui-input-capacity", ("count", state.Inputs.Count), ("capacity", state.InputCapacity));
        _outputCount.Text = Loc.GetString("workshop-ui-output-capacity", ("count", state.Outputs.Count), ("capacity", state.OutputCapacity));
        _inputs.Update(state.Inputs.Select(item => InventoryRow(item, state.Powered)));
        _outputs.Update(state.Outputs.Select(item => InventoryRow(item, state.Powered)));
        _ejectInput.Disabled = !state.Powered || !state.Inputs.Any(item => !item.Reserved);
        _ejectOutput.Disabled = !state.Powered || state.Outputs.Count == 0;
        _run.ToggleMode = true;
        _run.Pressed = state.Enabled;
        _run.Text = Loc.GetString(state.Enabled ? "workshop-ui-enabled" : "workshop-ui-enable");
        _run.ToolTip = state.Kind == WorkshopMachineKind.Packer
            ? Loc.GetString("workshop-ui-packer-toggle-tooltip", ("batch", CargoWorkshopLimits.AutomaticShipmentBatch))
            : Loc.GetString("workshop-ui-toggle");
        _pack.ToolTip = Loc.GetString("workshop-ui-pack-manual-tooltip");
        _run.Disabled = !state.Powered;
        _cancel.Disabled = !state.Powered || !state.Working;
        RefreshSelection();
    }

    private static WorkshopRowData InventoryRow(WorkshopItemEntry item, bool powered) => new(
        item.BatchId, item.Name,
        item.Consignment > 0
            ? Loc.GetString("workshop-ui-consignment-amount", ("amount", item.Amount), ("number", item.Consignment))
            : Loc.GetString("workshop-ui-amount", ("amount", item.Amount)), item.ProtoId, powered && !item.Reserved);

    private WorkshopContractEntry? SelectedContract() => _state?.Contracts.Find(c => c.Active && ContractKey(c) == _selectedContract);

    private void RefreshSelection()
    {
        if (_state == null)
            return;
        var state = _state;
        _inputSection.Visible = state.Kind != WorkshopMachineKind.Buffer || _bufferView == "input";
        _outputSection.Visible = state.Kind != WorkshopMachineKind.Buffer || _bufferView == "output";
        _requirementsSection.Visible = _yieldSection.Visible = false;
        _pack.Disabled = true;
        if (state.Kind == WorkshopMachineKind.Packer)
        {
            if (SelectedContract() == null)
                _selectedContract = state.Contracts.FirstOrDefault(c => c.Active) is { } first ? ContractKey(first) : null;
            _contracts.Update(state.Contracts.Where(c => c.Active).Select(c => new WorkshopRowData(
                ContractKey(c), c.Name, ContractSummary(c), c.ProductProtoId)), _selectedContract);
            var contract = SelectedContract();
            var stored = contract == null ? 0 : state.Inputs.Where(item => item.ProtoId == contract.ProductProtoId &&
                item.Consignment == (contract.Consigned ? contract.Number : 0)).Sum(item => item.Amount);
            SetHeader(contract?.ProductProtoId ?? "CargoWorkshopPackingStation",
                contract?.ProductName ?? Loc.GetString("workshop-ui-no-contract"));
            _facts.Update(contract == null ? Array.Empty<string>() : new[]
            {
                contract.Name, ContractSummary(contract),
                Loc.GetString("workshop-ui-required-product", ("name", contract.ProductName), ("amount", Math.Max(0, contract.Requested - contract.Delivered - contract.Reserved))),
                Loc.GetString("workshop-ui-pack-stored", ("amount", stored)),
                Loc.GetString("workshop-ui-packer-batch", ("batch", CargoWorkshopLimits.AutomaticShipmentBatch)),
                Loc.GetString(contract.Consigned ? "workshop-ui-consigned" : "workshop-ui-owned"),
            });
            _pack.Disabled = !state.Powered || state.Working || stored <= 0 || contract == null ||
                state.Outputs.Count >= state.OutputCapacity || contract.Requested <= contract.Delivered + contract.Reserved;
            return;
        }
        if (state.Kind == WorkshopMachineKind.Sorter)
        {
            var filter = state.Commodities.Find(c => c.Id == state.FilterId);
            SetHeader(filter?.ProtoId ?? "CargoWorkshopSorter", filter?.Name ?? Loc.GetString("workshop-ui-no-filter"));
            _facts.Update(new[] { Loc.GetString("workshop-ui-routing") });
            return;
        }
        if (state.Kind == WorkshopMachineKind.Buffer)
        {
            _stock.Update(new[]
            {
                new WorkshopRowData("input", _inputCount.Text ?? "", Proto: state.Inputs.FirstOrDefault()?.ProtoId ?? "CargoWorkshopBuffer"),
                new WorkshopRowData("output", _outputCount.Text ?? "", Proto: state.Outputs.FirstOrDefault()?.ProtoId ?? "CargoWorkshopBuffer"),
            }, _bufferView);
            var item = (_bufferView == "input" ? state.Inputs : state.Outputs).FirstOrDefault();
            SetHeader(item?.ProtoId ?? "CargoWorkshopBuffer", item?.Name ?? Loc.GetString("workshop-ui-empty"));
            _facts.Visible = false;
            return;
        }
        var recipe = state.Recipes.Find(r => r.Id == state.RecipeId);
        SetHeader(recipe?.Outputs.FirstOrDefault()?.ProtoId ?? "", recipe?.Name ?? Loc.GetString("workshop-ui-no-recipe"));
        _facts.Update(recipe == null ? Array.Empty<string>() : new[]
        {
            Loc.GetString("workshop-ui-seconds", ("seconds", recipe.Seconds)),
            Loc.GetString(recipe.Available ? "workshop-ui-recipe-ready" : "workshop-ui-recipe-unavailable"),
        });
        _requirementsSection.Visible = _yieldSection.Visible = recipe != null;
        if (recipe == null)
            return;
        _requirements.Update(recipe.Inputs.Select((item, index) => new WorkshopRowData(index.ToString(CultureInfo.InvariantCulture), item.Name,
            Loc.GetString("workshop-ui-required-stored", ("required", item.Required), ("stored", item.Amount)), item.ProtoId, false, item.Amount < item.Required)));
        _yield.Update(recipe.Outputs.Select((item, index) => new WorkshopRowData(index.ToString(CultureInfo.InvariantCulture), item.Name,
            Loc.GetString("workshop-ui-amount", ("amount", item.Amount)), item.ProtoId, false)));
    }

    private void SetHeader(string prototype, string title)
    {
        _image.Texture = Icon(prototype);
        _image.Visible = _image.Texture != null;
        _name.Text = _name.ToolTip = title;
        _facts.Visible = true;
    }
}
