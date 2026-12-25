using System.Numerics;
using Content.Client._BlackM.NeedsHud;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._BlackM.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioToastSystem
{
    internal static readonly Vector2 AutomaticToastPosition = new(-1f);

    private DepartmentRadioToastPlacement? _placement;
    private EntityUid? _placementViewer;

    internal bool CanEditToastPosition => GetPlacementContext() != null;

    internal bool BeginToastPositionEdit()
    {
        if (GetPlacementContext() is not { } context)
            return false;

        CloseToastPositionEdit();
        var position = new Vector2(
            _config.GetCVar(BlackMCVars.RadioToastPositionX),
            _config.GetCVar(BlackMCVars.RadioToastPositionY));
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || position.X < 0f || position.Y < 0f)
            position = AutomaticToastPosition;
        else
            position = Vector2.Clamp(position, Vector2.Zero, Vector2.One);

        var placement = new DepartmentRadioToastPlacement(context.Parent, position,
            () => GetDefaultToastPlacement(context.Screen, context.Parent, context.Hotbar, context.Slots),
            FinishToastPositionEdit);
        _placement = placement;
        _placementViewer = context.Viewer;
        context.Screen.AddChild(placement);
        LayoutContainer.SetAnchorPreset(placement, LayoutContainer.LayoutPreset.Wide);
        context.Parent.OnResized += placement.InvalidateArrange;
        _ui.DeferAction(() =>
        {
            if (_placement == placement && placement.IsInsideTree)
            {
                placement.GrabKeyboardFocus();
                _ui.UpdateHovered();
            }
        });
        return true;
    }

    private void UpdateToastPositionEdit()
    {
        if (_placement is not { } placement)
            return;

        if (GetPlacementContext() is not { } context || _placementViewer != context.Viewer ||
            placement.Parent != context.Screen || placement.Viewport != context.Parent)
        {
            CloseToastPositionEdit();
            return;
        }

        placement.UpdateDefaultPlacement();
    }

    private void FinishToastPositionEdit(Vector2? position)
    {
        if (position is { } result &&
            (_config.GetCVar(BlackMCVars.RadioToastPositionX) != result.X ||
             _config.GetCVar(BlackMCVars.RadioToastPositionY) != result.Y))
        {
            _config.SetCVar(BlackMCVars.RadioToastPositionX, result.X);
            _config.SetCVar(BlackMCVars.RadioToastPositionY, result.Y);
            _config.SaveToFile();
        }

        CloseToastPositionEdit();
    }

    private void CloseToastPositionEdit()
    {
        if (_placement is not { } placement)
            return;

        _placement = null;
        _placementViewer = null;
        placement.Viewport.OnResized -= placement.InvalidateArrange;
        _ui.ReleaseKeyboardFocus(placement);
        if (_ui.ControlFocused == placement)
            _ui.ControlFocused = null;

        placement.Orphan();
        _ui.UpdateHovered();
    }

    private PlacementContext? GetPlacementContext()
    {
        var screen = _ui.ActiveScreen;
        if (_states.CurrentState is not GameplayStateBase || _players.LocalEntity is not { } viewer ||
            screen?.GetWidget<MainViewport>()?.Parent is not LayoutContainer { Width: > 0f, Height: > 0f } parent ||
            screen.GetWidget<HotbarGui>() is not { VisibleInTree: true } hotbar ||
            hotbar.HandContainer.Parent is not { Width: > 0f, Height: > 0f } slots ||
            ResolveToastWidth(parent.Size) < DepartmentRadioToastPanel.MinimumWidth)
            return null;

        return new PlacementContext(screen, parent, hotbar, slots, viewer);
    }

    private static (float Right, float Width, float Bottom) GetDefaultToastPlacement(
        UIScreen screen, LayoutContainer parent, HotbarGui hotbar, Control slots)
    {
        var origin = parent.GlobalPosition;
        var right = Math.Clamp(slots.GlobalPosition.X + slots.Width - origin.X, Edge, MathF.Max(Edge, parent.Width - Edge));
        var width = MathF.Min(DepartmentRadioToastPanel.PreferredWidth, MathF.Min(parent.Width * 0.65f, right - Edge));
        var bottom = slots.GlobalPosition.Y - origin.Y;
        if (hotbar.SingleStorageContainer.ChildCount > 0 || hotbar.LeftStorageContainer.ChildCount > 0 ||
            hotbar.RightStorageContainer.ChildCount > 0)
            bottom = MathF.Min(bottom, hotbar.GlobalPosition.Y - origin.Y);

        if (screen.GetWidget<VitalsHud>()?.ShelfTopPixels is {} shelf)
            bottom = MathF.Min(bottom, (shelf - parent.GlobalPixelPosition.Y) / parent.UIScale);

        if (screen is InGameScreen game && game.ChatBox.ModernPresentation?.VisibleChatContent is
            { Width: > 0f, Height: > 0f } chat)
        {
            var chatPosition = chat.GlobalPosition - origin;
            if (right > chatPosition.X - Edge && right - width < chatPosition.X + chat.Width + Edge)
                bottom = MathF.Min(bottom, chatPosition.Y);
        }

        return (right, width, Math.Clamp(bottom - Edge, 0f, MathF.Max(0f, parent.Height - Edge)));
    }

    private readonly record struct PlacementContext(UIScreen Screen, LayoutContainer Parent, HotbarGui Hotbar,
        Control Slots, EntityUid Viewer);
}