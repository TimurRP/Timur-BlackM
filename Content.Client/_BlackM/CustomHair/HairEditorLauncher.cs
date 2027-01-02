using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.Stylesheets;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.CustomHair;

public sealed class HairEditorLauncher : BoxContainer
{
    private readonly ContainerButton _open = new()
    {
        Name = "OpenHairEditor",
        MinHeight = 48,
        HorizontalExpand = true,
        StyleClasses = { ContainerButton.StyleClassButton, StyleNano.StyleClassHairEditorButton },
    };
    private readonly Label _caption = new()
    {
        Text = Loc.GetString("custom-hair-open"),
        VerticalAlignment = VAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
        StyleClasses = { LobbyTypography.HeadingClass },
    };
    private readonly Button _normal = new() { Name = "UseStockHair" };
    private IEntityManager? _entities;
    private CustomHairClientSystem? _network;
    private Func<HumanoidCharacterProfile?>? _profile;
    private Func<int?>? _slot;
    private Action<HairStyleInfo?>? _select;
    private HumanoidCharacterProfile? _shown;
    private int? _shownSlot;
    private CustomHairWindow? _window;

    public HairEditorLauncher()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 5;
        var content = new BoxContainer
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
            SeparationOverride = 6,
        };
        var shine = new SponsorShine();
        var icon = new SponsorGlowIcon(shine, _open)
        {
            TexturePath = "/Textures/_BlackM/Interface/Icons/lobby-boosty.svg.png",
            SetSize = new Vector2(34, 44),
            CanShrink = true,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        };
        content.AddChild(icon);
        content.AddChild(_caption);
        _open.AddChild(shine);
        _open.AddChild(content);
        _normal.AddStyleClass(StyleNano.StyleClassButtonTerminalBlackM);
        _normal.Text = Loc.GetString("custom-hair-use-standard");
        _open.OnPressed += _ => Open();
        _normal.OnPressed += _ =>
        {
            if (_profile?.Invoke()?.CustomHairStyleId != null)
                _select?.Invoke(null);
        };
        AddChild(_open);
        AddChild(_normal);
    }

    public void Configure(IEntityManager entities, Func<HumanoidCharacterProfile?> profile, Func<int?> slot, Action<HairStyleInfo?> select)
    {
        _entities = entities;
        _profile = profile;
        _slot = slot;
        _select = select;
        if (IsInsideTree)
            Connect();
        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        Connect();
        Refresh();
    }

    protected override void ExitedTree()
    {
        _window?.Dismiss();
        if (_network != null)
        {
            _network.StylesChanged -= Refresh;
            _network.ModeratedStyleRemoved -= Removed;
            _network.AccessChanged -= Refresh;
            _network = null;
        }
        _shown = null;
        _shownSlot = null;
        base.ExitedTree();
    }

    private void Connect()
    {
        if (_network != null || _entities == null)
            return;
        _network = _entities.System<CustomHairClientSystem>();
        _network.StylesChanged += Refresh;
        _network.ModeratedStyleRemoved += Removed;
        _network.AccessChanged += Refresh;
        _network.RefreshStyles();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var profile = _profile?.Invoke();
        var slot = _slot?.Invoke();
        if (slot != _shownSlot || profile?.Species != "Human" || !VisibleInTree)
            _window?.Dismiss();
        if (!ReferenceEquals(profile, _shown) || slot != _shownSlot)
            Refresh();
    }

    private void Refresh()
    {
        _shown = _profile?.Invoke();
        _shownSlot = _slot?.Invoke();
        var human = _shown?.Species == "Human" && _shownSlot.HasValue;
        var allowed = _network?.CanDraw == true;
        var hasLibrary = _network != null && _network.Styles.Count > 0;
        _open.Visible = human;
        _open.Disabled = !human || (!allowed && !hasLibrary);
        _caption.FontColorOverride = _open.Disabled ? LobbyPalette.Muted : LobbyPalette.Text;
        _open.ToolTip = allowed ? null : Loc.GetString(hasLibrary ? "custom-hair-owned-library" : "custom-hair-requires-access");
        _normal.Visible = human && _shown?.CustomHairStyleId != null;
    }

    private void Removed(Guid id)
    {
        if (_profile?.Invoke()?.CustomHairStyleId == id)
            _select?.Invoke(null);
    }

    private void Open()
    {
        if (_open.Disabled || _network == null || _profile?.Invoke() is not { } profile ||
            profile.Species != "Human" || _slot?.Invoke() is not {} slot)
            return;
        if (_window is { IsOpen: true })
        {
            _window.MoveToFront();
            return;
        }

        var window = new CustomHairWindow();
        _window = window;
        window.Configure(profile, style =>
        {
            if (_slot?.Invoke() == slot && _profile?.Invoke()?.Species == "Human")
                _select?.Invoke(style);
        });
        window.OnClose += () =>
        {
            if (_window == window)
                _window = null;
        };
        window.OpenCentered();
    }
}
