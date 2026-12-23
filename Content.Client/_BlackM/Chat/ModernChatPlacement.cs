using System.Numerics;
using Content.Client._BlackM.Hud;
using Content.Client._BlackM.NeedsHud;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Chat;

internal sealed class ModernChatPlacement : IDisposable
{
    private readonly ChatBox _vanilla;
    private readonly Control _overlay;
    private readonly LayoutContainer _viewport;
    private readonly HotbarGui? _hotbar;
    private readonly InventoryGui? _inventory;
    private readonly GhostGui? _ghost;
    private readonly VitalsHud? _vitals;
    private readonly bool _originalVisibility;
    private readonly AlertsUI? _alerts;
    private readonly float _originalAlertsTop;
    private readonly float _originalChatBottom;
    private readonly SeparatedHudSplit? _split;
    private readonly GameTopMenuBar? _menu;
    private readonly Control? _menuParent;
    private readonly int _menuIndex;
    private readonly bool _menuWrap;
    private Vector2 _lastSize = new(-1f);
    private float _lastInset = -1f;
    private bool _disposed;

    public ModernChatPlacement(InGameScreen screen, ChatBox vanilla, Control overlay)
    {
        _vanilla = vanilla;
        _overlay = overlay;
        _viewport = screen.GetWidget<MainViewport>()?.Parent as LayoutContainer ?? screen;
        _hotbar = screen.GetWidget<HotbarGui>();
        _inventory = screen.GetWidget<InventoryGui>();
        _ghost = screen.GetWidget<GhostGui>();
        _vitals = screen.GetWidget<VitalsHud>();
        _originalVisibility = vanilla.Visible;

        if (screen is SeparatedChatGameScreen && _viewport.Parent is SeparatedHudSplit split &&
            screen.GetWidget<GameTopMenuBar>() is { Parent: { } menuParent } menu)
        {
            var topLeft = screen.FindControl<BoxContainer>("TopLeftContainer");
            _split = split;
            _menu = menu;
            _menuParent = menuParent;
            _menuIndex = menu.GetPositionInParent();
            _menuWrap = menu.WrapInSidebar;
            menu.Orphan();
            menu.WrapInSidebar = false;
            topLeft.AddChild(menu);
            menu.SetPositionFirst();
            split.SetViewportOnly(true);
        }
        else if (screen is DefaultGameScreen)
        {
            _alerts = screen.GetWidget<AlertsUI>();
            _originalAlertsTop = _alerts?.GetValue<float>(LayoutContainer.MarginTopProperty) ?? 10f;
            _originalChatBottom = vanilla.GetValue<float>(LayoutContainer.MarginBottomProperty);
        }

        vanilla.Visible = false;
        _viewport.AddChild(overlay);
        LayoutContainer.SetAnchorPreset(overlay, LayoutContainer.LayoutPreset.CenterBottom);
        LayoutContainer.SetGrowHorizontal(overlay, LayoutContainer.GrowDirection.Constrain);
        LayoutContainer.SetGrowVertical(overlay, LayoutContainer.GrowDirection.Constrain);
        overlay.RectClipContent = true;
        Update();
    }

    public void Update()
    {
        if (_disposed || _viewport.Disposed || _overlay.Disposed || _viewport.Width <= 0f || _viewport.Height <= 0f)
            return;

        if (_alerts is { Disposed: false } alerts && alerts.GetValue<float>(LayoutContainer.MarginTopProperty) != 10f)
            LayoutContainer.SetMarginTop(alerts, 10f);

        var width = Math.Clamp(_viewport.Width - 20f, 0f, 700f);
        var origin = _viewport.GlobalPosition;
        var left = origin.X + (_viewport.Width - width) * 0.5f;
        var right = left + width;
        var bottom = origin.Y + _viewport.Height - 8f;

        void ClearHud(Control? control)
        {
            if (control is not { VisibleInTree: true, Width: > 0f, Height: > 0f } || control.Disposed)
                return;

            var pos = control.GlobalPosition;
            if (pos.X < right && pos.X + control.Width > left && pos.Y + control.Height > origin.Y)
                bottom = MathF.Min(bottom, pos.Y - 6f);
        }

        if (_hotbar is { VisibleInTree: true } bar)
        {
            ClearHud(bar.HandContainer.Parent);
            if (bar.SingleStorageContainer.ChildCount > 0)
                ClearHud(bar.SingleStorageContainer);
            if (bar.LeftStorageContainer.ChildCount > 0)
                ClearHud(bar.LeftStorageContainer);
            if (bar.RightStorageContainer.ChildCount > 0)
                ClearHud(bar.RightStorageContainer);
        }

        if (_inventory is { VisibleInTree: true } inventory)
        {
            ClearHud(inventory.InventoryButton);
            ClearHud(inventory.InventoryHotbar);
        }

        ClearHud(_ghost);

        if (_vitals is { VisibleInTree: true, ShelfTopPixels: { } shelf } && _viewport.UIScale > 0f)
            bottom = MathF.Min(bottom, origin.Y + (shelf - _viewport.GlobalPixelPosition.Y) / _viewport.UIScale - 6f);

        var bottomY = Math.Clamp(bottom - origin.Y, 0f, _viewport.Height);
        var inset = _viewport.Height - bottomY;
        var size = new Vector2(width, Math.Clamp(bottomY - 8f, 0f, 250f));
        if (size == _lastSize && inset == _lastInset)
            return;

        _lastSize = size;
        _lastInset = inset;
        _overlay.MaxSize = size;
        LayoutContainer.SetMarginLeft(_overlay, -size.X * 0.5f);
        LayoutContainer.SetMarginRight(_overlay, size.X * 0.5f);
        LayoutContainer.SetMarginTop(_overlay, -inset - size.Y);
        LayoutContainer.SetMarginBottom(_overlay, -inset);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (!_overlay.Disposed)
            _overlay.Orphan();
        if (_menu is { Disposed: false } menu && _menuParent is { Disposed: false } menuParent)
        {
            menu.Orphan();
            menu.WrapInSidebar = _menuWrap;
            menuParent.AddChild(menu);
            menu.SetPositionInParent(Math.Min(_menuIndex, menuParent.ChildCount - 1));
        }
        if (_split is { Disposed: false } split)
            split.SetViewportOnly(false);
        if (!_vanilla.Disposed)
        {
            _vanilla.Visible = _originalVisibility;
            if (_alerts is { Disposed: false } alerts)
            {
                var bottom = _vanilla.GetValue<float>(LayoutContainer.MarginBottomProperty);
                LayoutContainer.SetMarginTop(alerts, bottom == _originalChatBottom ? _originalAlertsTop : bottom);
            }
        }
    }
}