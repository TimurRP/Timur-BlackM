using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Cargo.Delivery;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Cargo.Delivery;

public sealed class CargoDeliveryTerminalWindow : FancyWindow
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    private readonly SpriteSystem _sprites;

    public event Action<NetEntity>? OnSend;
    public event Action? OnPrintCrate;
    public event Action<NetEntity>? OnRecall;

    private readonly BoxContainer _points = Column(5);
    private readonly BoxContainer _contents = Column(4);
    private readonly BoxContainer _fleet = Column(4);
    private readonly TextureRect _destination = Icon(64);
    private readonly TextureRect _crate = Icon(32);
    private readonly Label _department = Caption(StyleClass.LabelHeading);
    private readonly RichTextLabel _location = new();
    private readonly RichTextLabel _route = new();
    private readonly RichTextLabel _padStatus = new() { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
    private readonly Label _balance = Caption(StyleClass.LabelWeak);
    private readonly Label _free = Caption(StyleClass.LabelWeak);
    private readonly Button _send = new()
    {
        Name = "Send",
        Text = Loc.GetString("cargo-delivery-terminal-send"),
        MinHeight = 34,
        HorizontalExpand = true,
        Disabled = true,
    };
    private readonly Button _print = new()
    {
        Name = "PrintCrate",
        MinHeight = 34,
        HorizontalExpand = true,
        Disabled = true,
        Text = Loc.GetString("cargo-delivery-ui-print"),
    };

    private CargoDeliveryTerminalState? _state;
    private NetEntity? _selected;

    public CargoDeliveryTerminalWindow()
    {
        IoCManager.InjectDependencies(this);
        _sprites = _entities.System<SpriteSystem>();
        Title = Loc.GetString("cargo-delivery-terminal-title");
        MinSize = new Vector2(670, 475);
        SetSize = new Vector2(745, 550);

        _points.Name = "Points";
        _contents.Name = "Contents";
        _fleet.Name = "Fleet";
        var root = Column(8);
        root.Margin = new Thickness(10, 8, 10, 10);
        var delivery = new BoxContainer { VerticalExpand = true, SizeFlagsStretchRatio = 3, SeparationOverride = 10 };
        root.AddChild(delivery);
        var selector = Column(5);
        selector.SetWidth = 245;
        selector.AddChild(Heading("cargo-delivery-ui-points"));
        selector.AddChild(Scroll(_points));
        delivery.AddChild(selector);

        var page = Column(10);
        page.Margin = new Thickness(12, 10);
        var header = Column(3);
        header.HorizontalExpand = true;
        header.VerticalAlignment = VAlignment.Center;
        header.AddChild(_department);
        header.AddChild(_location);
        header.AddChild(_route);
        var preview = Column(8);
        preview.AddChild(new BoxContainer { SeparationOverride = 10, Children = { _destination, header } });
        preview.AddChild(Divider());
        preview.AddChild(new BoxContainer { SeparationOverride = 10, Children = { _crate, _padStatus } });
        preview.AddChild(Heading("cargo-delivery-ui-contents"));
        preview.AddChild(_contents);
        page.AddChild(Scroll(preview));
        page.AddChild(Divider());
        page.AddChild(_balance);
        page.AddChild(new BoxContainer { SeparationOverride = 8, Children = { _print, _send } });
        delivery.AddChild(new PanelContainer { StyleClasses = { StyleClass.PanelDark }, HorizontalExpand = true, Children = { page } });

        root.AddChild(Divider());
        root.AddChild(new BoxContainer
        {
            SeparationOverride = 10,
            Children = { Heading("cargo-delivery-ui-fleet"), _free },
        });
        var fleetScroll = Scroll(_fleet);
        fleetScroll.MinHeight = 70;
        root.AddChild(fleetScroll);
        ContentsContainer.AddChild(root);

        _send.OnPressed += _ =>
        {
            if (!_send.Disabled && _selected is { } point)
                OnSend?.Invoke(point);
        };
        _print.OnPressed += _ =>
        {
            if (!_print.Disabled)
                OnPrintCrate?.Invoke();
        };
    }

    public void UpdateState(CargoDeliveryTerminalState state)
    {
        _state = state;
        if (_selected is { } selected && !state.Points.Exists(p => p.Point == selected && p.Available))
            _selected = null;

        UpdatePoints(state);
        UpdateRoute();
        UpdateCrate(state);
        UpdateFleet(state);
    }

    private void UpdatePoints(CargoDeliveryTerminalState state)
    {
        if (state.Points.Count == 0)
        {
            _points.RemoveAllChildren();
            _points.AddChild(Message(Loc.GetString("cargo-delivery-ui-no-points")));
            return;
        }

        var rebuild = _points.ChildCount != state.Points.Count;
        for (var i = 0; !rebuild && i < state.Points.Count; i++)
            rebuild = _points.GetChild(i) is not PointButton existing || existing.Point != state.Points[i].Point;

        if (rebuild)
        {
            _points.RemoveAllChildren();
            var group = new ButtonGroup(isNoneSetAllowed: true);
            foreach (var point in state.Points)
            {
                var card = new PointButton(point.Point) { Group = group };
                card.OnPressed += _ =>
                {
                    _selected = card.Point;
                    card.Pressed = true;
                    UpdateRoute();
                };
                _points.AddChild(card);
            }
        }

        for (var i = 0; i < state.Points.Count; i++)
        {
            var point = state.Points[i];
            var card = (PointButton) _points.GetChild(i);
            card.Update(point, GetIcon(point.ProtoId), Status(point), point.Point == _selected);
        }
    }

    private void UpdateRoute()
    {
        if (_state == null)
            return;

        var point = _selected is { } selected ? _state.Points.Find(p => p.Point == selected) : null;
        _department.Text = _department.ToolTip = point?.DepartmentName ?? Loc.GetString("cargo-delivery-ui-points");
        _destination.Texture = GetIcon(point?.ProtoId ?? "CargoDeliveryPad");
        _location.SetMessage(point == null ? Loc.GetString("cargo-delivery-ui-route-select") : Status(point));
        _route.Visible = point != null;
        if (point != null)
            _route.SetMessage(FormattedMessage.FromMarkupPermissive(point.Location));

        var reason = point == null ? Loc.GetString("cargo-delivery-ui-route-select") :
            !point.Available || point.CooldownSeconds > 0 ? Status(point) :
            _state.PadStatus != CargoDeliveryPadStatus.Ready ? Loc.GetString(PadStatusKey(_state.PadStatus)) :
            _state.IdleDrones == 0 ? Loc.GetString("cargo-delivery-error-no-drones") : null;
        _send.Disabled = reason != null;
        _send.ToolTip = reason;
    }

    private void UpdateCrate(CargoDeliveryTerminalState state)
    {
        _crate.Texture = GetIcon(state.CrateProto ?? "CrateCargoDelivery");
        _crate.Modulate = state.CrateProto == null ? Color.White.WithAlpha(0.5f) : Color.White;
        _padStatus.SetMessage(Loc.GetString(PadStatusKey(state.PadStatus)));
        _contents.RemoveAllChildren();
        if (state.Contents.Count == 0)
            _contents.AddChild(Message(Loc.GetString("cargo-delivery-ui-contents-empty")));

        foreach (var item in state.Contents)
        {
            var icon = Icon(32);
            icon.Texture = GetIcon(item.ProtoId);
            var name = Message(item.Name);
            name.HorizontalExpand = true;
            _contents.AddChild(Row(icon, name, new Label
            {
                Text = $"×{item.Count}",
                StyleClasses = { StyleClass.LabelKeyText },
                VerticalAlignment = VAlignment.Center,
            }));
        }

        _balance.Text = _balance.ToolTip = Loc.GetString("cargo-delivery-ui-balance",
            ("balance", state.Balance), ("price", state.CratePrice));
        _print.Text = state.CratePrintCooldown > 0
            ? Loc.GetString("cargo-delivery-terminal-print-cooldown", ("seconds", state.CratePrintCooldown))
            : Loc.GetString("cargo-delivery-ui-print");
        _print.ToolTip = state.PadStatus != CargoDeliveryPadStatus.NoCrate
            ? Loc.GetString(PadStatusKey(state.PadStatus))
            : state.Balance < state.CratePrice ? Loc.GetString("cargo-delivery-error-no-money") :
                Loc.GetString("cargo-delivery-terminal-print", ("price", state.CratePrice));
        _print.Disabled = state.PadStatus != CargoDeliveryPadStatus.NoCrate ||
            state.CratePrintCooldown > 0 || state.Balance < state.CratePrice;
    }

    private void UpdateFleet(CargoDeliveryTerminalState state)
    {
        _free.Text = Loc.GetString("cargo-delivery-ui-free", ("count", state.IdleDrones), ("total", state.Drones.Count));
        _fleet.RemoveAllChildren();
        if (state.Drones.Count == 0)
            _fleet.AddChild(Message(Loc.GetString("cargo-delivery-terminal-no-drones")));

        foreach (var drone in state.Drones)
        {
            Control icon;
            if (_entities.TryGetEntity(drone.Drone, out var uid) && _entities.EntityExists(uid))
            {
                var view = new SpriteView { SetSize = new Vector2(32), Stretch = SpriteView.StretchMode.Fill, OverrideDirection = Direction.South, VerticalAlignment = VAlignment.Center };
                view.SetEntity(uid);
                icon = view;
            }
            else
            {
                var fallback = Icon(32);
                fallback.Texture = GetIcon(drone.ProtoId);
                icon = fallback;
            }

            var labels = Column(2);
            labels.HorizontalExpand = true;
            labels.AddChild(new Label { Text = drone.Name, ClipText = true, ToolTip = drone.Name, StyleClasses = { StyleClass.LabelKeyText } });
            labels.AddChild(Message(DroneStatus(drone)));
            var integrity = new ProgressBar
            {
                MaxValue = 100,
                Value = drone.Integrity,
                SetSize = new Vector2(80, 10),
                VerticalAlignment = VAlignment.Center,
                ToolTip = Loc.GetString("cargo-delivery-ui-integrity", ("value", drone.Integrity)),
                ForegroundStyleBoxOverride = new StyleBoxFlat(Color.FromHex(drone.Integrity <= 25 ? "#F19389" : "#CACAD0")),
            };
            var recall = new Button
            {
                Text = Loc.GetString("cargo-delivery-terminal-recall"),
                VerticalAlignment = VAlignment.Center,
                Visible = drone.Own && drone.State is CargoDeliveryDroneState.ToPad or CargoDeliveryDroneState.Loading or CargoDeliveryDroneState.Delivering,
            };
            recall.OnPressed += _ => OnRecall?.Invoke(drone.Drone);
            _fleet.AddChild(Row(icon, labels, integrity, recall));
        }
    }

    private static string Status(CargoDeliveryPointEntry point)
    {
        var status = !point.Available ? Loc.GetString("cargo-delivery-ui-point-unavailable") :
            point.CooldownSeconds > 0 ? Loc.GetString("cargo-delivery-ui-point-cooldown", ("seconds", point.CooldownSeconds)) :
            Loc.GetString("cargo-delivery-ui-point-ready", ("distance", point.Distance));
        return point.Incoming > 0
            ? status + " · " + Loc.GetString("cargo-delivery-ui-point-incoming", ("count", point.Incoming))
            : status;
    }

    private static string DroneStatus(CargoDeliveryDroneEntry drone)
    {
        var status = drone.State switch
        {
            CargoDeliveryDroneState.Idle => Loc.GetString("cargo-delivery-drone-state-idle"),
            CargoDeliveryDroneState.ToPad => Loc.GetString("cargo-delivery-drone-state-to-pad", ("point", drone.Destination)),
            CargoDeliveryDroneState.Loading => Loc.GetString("cargo-delivery-drone-state-loading", ("point", drone.Destination)),
            CargoDeliveryDroneState.Delivering => Loc.GetString("cargo-delivery-drone-state-delivering", ("point", drone.Destination)),
            CargoDeliveryDroneState.Downed => Loc.GetString("cargo-delivery-drone-state-downed", ("seconds", drone.Seconds)),
            CargoDeliveryDroneState.Returning => Loc.GetString("cargo-delivery-drone-state-returning"),
            _ => string.Empty,
        };
        return drone.Distance >= 0 && drone.State is CargoDeliveryDroneState.ToPad or CargoDeliveryDroneState.Delivering or CargoDeliveryDroneState.Returning
            ? Loc.GetString("cargo-delivery-ui-distance", ("status", status), ("distance", drone.Distance))
            : status;
    }

    private static string PadStatusKey(CargoDeliveryPadStatus status) => status switch
    {
        CargoDeliveryPadStatus.NoPad => "cargo-delivery-pad-status-no-pad",
        CargoDeliveryPadStatus.NoCrate => "cargo-delivery-pad-status-no-crate",
        CargoDeliveryPadStatus.CrateOpen => "cargo-delivery-pad-status-open",
        CargoDeliveryPadStatus.CrateEmpty => "cargo-delivery-pad-status-empty",
        CargoDeliveryPadStatus.CrateHasMob => "cargo-delivery-pad-status-mob",
        CargoDeliveryPadStatus.CrateHasForbidden => "cargo-delivery-pad-status-forbidden",
        CargoDeliveryPadStatus.CrateReserved => "cargo-delivery-pad-status-reserved",
        _ => "cargo-delivery-pad-status-ready",
    };

    private Texture? GetIcon(string protoId) => _prototypes.TryIndex<EntityPrototype>(protoId, out var proto)
        ? _sprites.GetPrototypeIcon(proto).Default : null;

    private static TextureRect Icon(int size) => new()
    {
        SetSize = new Vector2(size),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Center,
    };

    private static Label Caption(string style) => new()
    {
        StyleClasses = { style },
        ClipText = true,
        MouseFilter = MouseFilterMode.Pass,
    };

    private static Label Heading(string key) => new()
    {
        Text = Loc.GetString(key),
        StyleClasses = { StyleClass.LabelKeyText },
    };

    private static RichTextLabel Message(string text)
    {
        var label = new RichTextLabel { VerticalAlignment = VAlignment.Center };
        label.SetMessage(text);
        return label;
    }

    private static Separator Divider() => new() { StyleClasses = { StyleClass.LowDivider } };
    private static ScrollContainer Scroll(Control child) => new() { VerticalExpand = true, HScrollEnabled = false, Children = { child } };
    private static BoxContainer Column(int gap) => new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };

    private static PanelContainer Row(params Control[] contents)
    {
        var row = new BoxContainer { Margin = new Thickness(8, 3), SeparationOverride = 10 };
        foreach (var control in contents)
            row.AddChild(control);
        return new PanelContainer { StyleClasses = { StyleClass.PanelDark }, Children = { row } };
    }

    private sealed class PointButton : ContainerButton
    {
        private static readonly StyleBoxFlat Normal = new(Color.FromHex("#232328"));
        private static readonly StyleBoxFlat Hover = new(Color.FromHex("#303036"));
        private static readonly StyleBoxFlat Selected = new(Color.FromHex("#3A3A42"))
        {
            BorderColor = Color.FromHex("#CACAD0"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 0,
        };

        private readonly TextureRect _icon = CargoDeliveryTerminalWindow.Icon(32);
        private readonly Label _title = Caption(StyleClass.LabelKeyText);
        private readonly Label _summary = Caption(StyleClass.LabelSubText);
        public readonly NetEntity Point;

        public PointButton(NetEntity point)
        {
            Point = point;
            MinHeight = 56;
            var labels = Column(2);
            labels.HorizontalExpand = true;
            labels.VerticalAlignment = VAlignment.Center;
            labels.AddChild(_title);
            labels.AddChild(_summary);
            AddChild(new BoxContainer { Margin = new Thickness(9, 4), SeparationOverride = 10, Children = { _icon, labels } });
        }

        public void Update(CargoDeliveryPointEntry point, Texture? icon, string status, bool selected)
        {
            _icon.Texture = icon;
            _title.Text = point.DepartmentName;
            _summary.Text = status;
            ToolTip = $"{point.Name}\n{status}";
            Pressed = selected;
            Disabled = !point.Available;
            Modulate = Disabled ? Color.White.WithAlpha(.55f) : Color.White;
        }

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
