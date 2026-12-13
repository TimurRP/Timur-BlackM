using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Underground;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Underground;

public sealed class UndergroundConsoleWindow : FancyWindow
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    public event Action? StartRequested;
    public event Action<UndergroundMission>? MissionSelected;
    public event Action? ClaimRequested;

    private readonly Dictionary<UndergroundMission, (ContractButton Button, Texture Icon)> _contracts = new();
    private readonly Label _status = new() { StyleClasses = { StyleClass.LabelKeyText }, HorizontalExpand = true };
    private readonly Label _time = new() { StyleClasses = { StyleClass.LabelSubText } };
    private readonly Label _name = new() { StyleClasses = { StyleClass.LabelHeading }, ClipText = true };
    private readonly Label _type = new() { StyleClasses = { StyleClass.LabelWeak } };
    private readonly Label _progress = new() { StyleClasses = { StyleClass.LabelKeyText } };
    private readonly RichTextLabel _description = new();
    private readonly RichTextLabel _instructions = new();
    private readonly RichTextLabel _reward = new();
    private readonly TextureRect _target = Icon(null, 64);
    private readonly BoxContainer _amsReward = Column(4);
    private readonly RichTextLabel _noReward = new() { Name = "AmsNoReward" };
    private readonly TextureRect _componentIcon = Icon(null, 32);
    private readonly TextureRect _partIcon = Icon(null, 32);
    private readonly Label _component = StepTitle();
    private readonly Label _part = StepTitle();
    private readonly RichTextLabel _materials = new() { Name = "AmsMaterials" };
    private UndergroundMission? _selected;
    private readonly Button _start = new() { Name = "StartButton", Disabled = true, HorizontalExpand = true, MinHeight = 34 };
    private readonly Button _claim = new() { Name = "ClaimButton", Disabled = true, HorizontalExpand = true, MinHeight = 34 };
    private readonly ScrollContainer _details;
    private readonly Label _offline = new()
    {
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center,
        StyleClasses = { StyleClass.LabelWeak },
    };

    public UndergroundConsoleWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("underground-console-title");
        MinSize = new Vector2(620, 370);
        SetSize = new Vector2(760, 530);

        var root = Column(8);
        root.Margin = new Thickness(10, 8, 10, 10);
        ContentsContainer.AddChild(root);
        root.AddChild(new BoxContainer { SeparationOverride = 10, Children = { _status, _time } });

        var list = Column(5);
        list.Name = "Contracts";
        var group = new ButtonGroup(isNoneSetAllowed: false);
        var sprites = _entities.System<SpriteSystem>();
        var document = sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("_BlackM/Interface/Misc/underground_contracts.rsi"), "document"));
        var headcrab = sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("_BlackM/Mobs/headcrab.rsi"), "idle"));
        var houndeye = sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("_BlackM/Mobs/houndeye.rsi"), "walking"));
        foreach (var mission in Enum.GetValues<UndergroundMission>())
        {
            var icon = UndergroundMissions.IsItem(mission)
                ? sprites.GetPrototypeIcon(_prototypes.Index<EntityPrototype>(UndergroundMissions.ItemPrototype(mission))).Default
                : UndergroundMissions.IsHoundeye(mission) ? houndeye : headcrab;
            var title = Loc.GetString(NameKey(mission));
            var shortTitle = mission switch
            {
                UndergroundMission.LostMultitool => Loc.GetString("underground-terminal-card-tool"),
                UndergroundMission.LostPulseRifle => Loc.GetString("underground-terminal-card-rifle"),
                _ => title,
            };

            var labels = Column(2);
            labels.AddChild(new Label { Text = shortTitle, ClipText = true, StyleClasses = { StyleClass.LabelKeyText } });
            var duration = UndergroundMissions.DurationSeconds(mission);
            labels.AddChild(new Label
            {
                Text = Loc.GetString("underground-terminal-card-info",
                    ("type", Loc.GetString(TypeKey(mission))), ("time", FormatTime(duration))),
                StyleClasses = { StyleClass.LabelSubText },
                ClipText = true,
            });
            if (AmsRecipe(mission) is { } recipe)
            {
                labels.AddChild(new Label
                {
                    Text = Loc.GetString($"underground-terminal-ams-card-{recipe.Part.Id}"),
                    StyleClasses = { StyleClass.LabelKeyText },
                    ClipText = true,
                });
            }

            var contract = Icon(document, 32);
            contract.Name = "ContractDocument";
            var entry = WithIcon(contract, labels);
            entry.Margin = new Thickness(9, 4);
            var button = new ContractButton
            {
                Name = $"Contract{mission}",
                Group = group,
                Disabled = true,
                ToolTip = title,
                MinHeight = 56,
                Children = { entry },
            };
            button.OnPressed += _ => MissionSelected?.Invoke(mission);
            _contracts.Add(mission, (button, icon));
            list.AddChild(button);
        }

        var page = Column(8);
        page.Margin = new Thickness(12, 10);
        var header = Column(3);
        header.AddChild(_name);
        header.AddChild(_type);
        header.AddChild(_progress);
        page.AddChild(WithIcon(_target, header));
        page.AddChild(Divider());
        page.AddChild(_description);
        page.AddChild(_instructions);

        _componentIcon.Name = "AmsComponentIcon";
        _partIcon.Name = "AmsPartIcon";
        _amsReward.Name = "AmsReward";
        var pickup = Column(2);
        pickup.AddChild(_component);
        var location = new RichTextLabel();
        location.SetMessage(Loc.GetString("underground-terminal-ams-pickup"));
        pickup.AddChild(location);
        _amsReward.AddChild(Row(_componentIcon, pickup));
        var assembly = Column(2);
        assembly.AddChild(_part);
        assembly.AddChild(_materials);
        _amsReward.AddChild(Row(_partIcon, assembly));
        page.AddChild(_amsReward);
        _noReward.SetMessage(Loc.GetString("underground-terminal-ams-none"));
        page.AddChild(_noReward);
        page.AddChild(Divider());

        var rows = Column(4);
        rows.AddChild(Row(Icon(sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("Objects/Economy/cash.rsi"), "cash_1000")), 32), _reward));
        var loot = new RichTextLabel();
        loot.SetMessage(Loc.GetString("underground-mission-loot"));
        rows.AddChild(Row(Icon(sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("Objects/Specific/Chemistry/vial.rsi"), "vial")), 32), loot));
        page.AddChild(rows);
        page.AddChild(new BoxContainer
        {
            SeparationOverride = 8,
            Children =
            {
                new Label { Text = Loc.GetString("underground-terminal-threats"), StyleClasses = { StyleClass.LabelWeak }, VerticalAlignment = VAlignment.Center },
                Threat(headcrab, "underground-mission-threat-headcrab"),
                Threat(houndeye, "underground-mission-threat-houndeye"),
                Threat(sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("_BlackM/Mobs/vortigaunt.rsi"), "walking")),
                    "underground-mission-threat-vortigaunt"),
            },
        });

        page.AddChild(Divider());
        page.AddChild(new Label
        {
            Text = Loc.GetString("underground-terminal-ams-other"),
            StyleClasses = { StyleClass.LabelKeyText },
        });
        var sources = new RichTextLabel();
        sources.SetMessage(Loc.GetString("underground-terminal-ams-sources"));
        page.AddChild(sources);

        _offline.Text = Loc.GetString("underground-terminal-phase-offline");
        _details = new ScrollContainer { HScrollEnabled = false, Visible = false, Children = { page } };
        root.AddChild(new BoxContainer
        {
            SeparationOverride = 10,
            VerticalExpand = true,
            Children =
            {
                new ScrollContainer { HScrollEnabled = false, SetWidth = 255, Children = { list } },
                new PanelContainer
                {
                    StyleClasses = { StyleClass.PanelDark },
                    HorizontalExpand = true,
                    Children = { _details, _offline },
                },
            },
        });

        _start.Text = Loc.GetString("underground-console-start");
        _claim.Text = Loc.GetString("underground-mission-claim");
        _start.OnPressed += _ => StartRequested?.Invoke();
        _claim.OnPressed += _ => ClaimRequested?.Invoke();
        root.AddChild(new BoxContainer { SeparationOverride = 10, Children = { _start, _claim } });
        var warning = new RichTextLabel();
        warning.SetMessage(Loc.GetString("underground-console-warning"));
        root.AddChild(warning);
    }

    public void UpdateState(UndergroundConsoleState state)
    {
        var online = state.Phase != UndergroundConsolePhase.Offline;
        _status.Text = Loc.GetString(GetStatusKey(state.Phase));
        _time.Visible = online;
        _time.Text = state.Phase is UndergroundConsolePhase.Exploring or UndergroundConsolePhase.Boarding
            ? Loc.GetString("underground-console-time", ("time", FormatTime(state.RemainingSeconds)))
            : Loc.GetString("underground-terminal-duration", ("time", FormatTime(state.DurationSeconds)));

        _start.Text = Loc.GetString(state.Phase == UndergroundConsolePhase.Ready ? "underground-console-depart" : "underground-console-start");
        _start.Disabled = !state.CanStart || state.CanClaim;
        _claim.Disabled = !state.CanClaim;
        _offline.Visible = !online;
        _details.Visible = online;

        foreach (var entry in _contracts.Values)
            entry.Button.Disabled = !state.CanSelect;

        if (!online)
            return;

        _progress.Text = Loc.GetString("underground-mission-progress", ("current", state.Progress), ("goal", UndergroundMissions.Goal(state.Mission)));
        _reward.SetMessage(Loc.GetString(state.CanClaim ? "underground-terminal-amount" : "underground-mission-reward",
            ("amount", UndergroundMissions.RewardAmount(state.Mission))));

        var selected = _contracts[state.Mission];
        selected.Button.Pressed = true;
        if (_selected == state.Mission)
            return;

        _selected = state.Mission;
        _details.SetScrollValue(Vector2.Zero);
        _target.Texture = selected.Icon;
        _name.Text = _name.ToolTip = Loc.GetString(NameKey(state.Mission));
        _type.Text = Loc.GetString(TypeKey(state.Mission));
        _description.SetMessage(Loc.GetString(DescriptionKey(state.Mission)));
        _instructions.SetMessage(Loc.GetString(UndergroundMissions.IsItem(state.Mission) ? "underground-terminal-item-instructions"
            : UndergroundMissions.IsSample(state.Mission) ? "underground-terminal-sample-instructions" : "underground-terminal-hunt-instructions"));
        ShowAmsReward(state.Mission);
    }

    private static (EntProtoId Component, EntProtoId Part)? AmsRecipe(UndergroundMission mission)
    {
        if (UndergroundMissions.AmsReward(mission) is not { } component)
            return null;

        return component.Id switch
        {
            "AmsCoilComponent" => (component, "AmsPartCoil"),
            "AmsLensComponent" => (component, "AmsPartLens"),
            _ => null,
        };
    }

    private void ShowAmsReward(UndergroundMission mission)
    {
        var reward = AmsRecipe(mission);
        _amsReward.Visible = reward != null;
        _noReward.Visible = reward == null;
        if (reward is not { } route)
            return;

        var sprites = _entities.System<SpriteSystem>();
        var component = _prototypes.Index(route.Component);
        var part = _prototypes.Index(route.Part);
        _componentIcon.Texture = sprites.GetPrototypeIcon(component).Default;
        _partIcon.Texture = sprites.GetPrototypeIcon(part).Default;
        _component.Text = _component.ToolTip = Loc.GetString("underground-terminal-ams-component", ("name", component.Name));
        _part.Text = _part.ToolTip = Loc.GetString("underground-terminal-ams-result", ("name", part.Name));

        if (!_prototypes.TryIndex<LatheRecipePrototype>(route.Part.Id, out var recipe))
        {
            _materials.SetMessage(Loc.GetString("ams-fabricator-no-recipe"));
            return;
        }

        var storage = _entities.System<SharedMaterialStorageSystem>();
        var supplies = new List<string>();
        foreach (var (id, amount) in recipe.Materials)
        {
            if (id.Id == route.Component.Id)
                continue;

            var material = _prototypes.Index(id);
            var count = (double) amount / Math.Max(1, storage.GetSheetVolume(material));
            supplies.Add(Loc.GetString("underground-terminal-ams-material",
                ("material", Loc.GetString(material.Name)), ("count", count)));
        }

        _materials.SetMessage(Loc.GetString("underground-terminal-ams-build", ("materials", string.Join(", ", supplies))));
    }

    private static Label StepTitle() => new() { StyleClasses = { StyleClass.LabelKeyText }, ClipText = true };

    private static string FormatTime(int seconds)
    {
        seconds = Math.Max(0, seconds);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
    };

    private static Separator Divider() => new() { StyleClasses = { StyleClass.LowDivider } };

    private static TextureRect Icon(Texture? icon, int size) => new()
    {
        Texture = icon,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        SetSize = new Vector2(size),
        VerticalAlignment = VAlignment.Center,
    };

    private static TextureRect Threat(Texture icon, string tooltip)
    {
        var texture = Icon(icon, 32);
        texture.ToolTip = Loc.GetString(tooltip);
        texture.MouseFilter = MouseFilterMode.Pass;
        return texture;
    }

    private static BoxContainer WithIcon(TextureRect icon, Control text)
    {
        text.HorizontalExpand = true;
        text.VerticalAlignment = VAlignment.Center;
        return new BoxContainer { SeparationOverride = 10, Children = { icon, text } };
    }

    private static PanelContainer Row(TextureRect icon, Control text)
    {
        var row = WithIcon(icon, text);
        row.Margin = new Thickness(8, 3);
        return new PanelContainer { StyleClasses = { StyleClass.PanelDark }, Children = { row } };
    }

    private sealed class ContractButton : ContainerButton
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
            StyleBoxOverride = Pressed ? Selected : DrawMode == DrawModeEnum.Hover ? Hover : Normal;
        }
    }

    private static string TypeKey(UndergroundMission mission) => UndergroundMissions.IsItem(mission) ? "underground-terminal-type-item" : UndergroundMissions.IsSample(mission) ? "underground-terminal-type-sample" : "underground-terminal-type-hunt";

    internal static string NameKey(UndergroundMission mission) => mission switch
    {
        UndergroundMission.FastHeadcrabHunt => "underground-mission-fast-hunt",
        UndergroundMission.FastHeadcrabSample => "underground-mission-fast-sample",
        UndergroundMission.LostResearchDisk => "underground-mission-lost-disk",
        UndergroundMission.LostMultitool => "underground-mission-lost-multitool",
        UndergroundMission.LostScannerFrame => "underground-mission-lost-scanner",
        UndergroundMission.LostPulseRifle => "underground-mission-lost-rifle",
        UndergroundMission.HoundeyeHunt => "underground-mission-houndeye-hunt",
        UndergroundMission.HeadcrabSample => "underground-mission-headcrab-sample",
        UndergroundMission.HoundeyeSample => "underground-mission-houndeye-sample",
        _ => "underground-mission-headcrab-hunt",
    };
    internal static string DescriptionKey(UndergroundMission mission) => mission switch
    {
        UndergroundMission.FastHeadcrabHunt => "underground-mission-fast-hunt-desc",
        UndergroundMission.FastHeadcrabSample => "underground-mission-fast-sample-desc",
        UndergroundMission.LostResearchDisk => "underground-mission-lost-disk-desc",
        UndergroundMission.LostMultitool => "underground-mission-lost-multitool-desc",
        UndergroundMission.LostScannerFrame => "underground-mission-lost-scanner-desc",
        UndergroundMission.LostPulseRifle => "underground-mission-lost-rifle-desc",
        UndergroundMission.HoundeyeHunt => "underground-mission-houndeye-hunt-desc",
        UndergroundMission.HeadcrabSample => "underground-mission-headcrab-sample-desc",
        UndergroundMission.HoundeyeSample => "underground-mission-houndeye-sample-desc",
        _ => "underground-mission-headcrab-hunt-desc",
    };
    internal static string GetStatusKey(UndergroundConsolePhase phase) => phase switch
    {
        UndergroundConsolePhase.Idle => "underground-terminal-phase-idle",
        UndergroundConsolePhase.Boarding => "underground-terminal-phase-boarding",
        UndergroundConsolePhase.Generating => "underground-terminal-phase-generating",
        UndergroundConsolePhase.Ready => "underground-terminal-phase-ready",
        UndergroundConsolePhase.Outbound => "underground-terminal-phase-outbound",
        UndergroundConsolePhase.Exploring => "underground-terminal-phase-exploring",
        UndergroundConsolePhase.Returning => "underground-terminal-phase-returning",
        UndergroundConsolePhase.Cleanup => "underground-terminal-phase-cleanup",
        UndergroundConsolePhase.Faulted => "underground-terminal-phase-faulted",
        _ => "underground-terminal-phase-offline",
    };
}
