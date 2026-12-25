using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._BlackM.Radio;

internal sealed class DepartmentRadioToastPlacement : Control
{
    private const float Gutter = 10f;
    private readonly DepartmentRadioToastPanel _sample;
    private readonly PanelContainer _tools;
    private readonly Func<(float Right, float Width, float Bottom)> _defaultPlacement;
    private readonly Action<Vector2?> _finish;
    private (float Right, float Width, float Bottom) _lastDefaultPlacement;
    private Vector2 _position;
    private Vector2 _startPointer;
    private Vector2 _grab;
    private bool _dragging;
    private bool _moved;

    public LayoutContainer Viewport { get; }

    public DepartmentRadioToastPlacement(LayoutContainer viewport, Vector2 position,
        Func<(float Right, float Width, float Bottom)> defaultPlacement, Action<Vector2?> finish)
    {
        Name = "DepartmentRadioToastPlacement";
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Move;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        RectClipContent = true;

        Viewport = viewport;
        _position = position;
        _defaultPlacement = defaultPlacement;
        _finish = finish;

        _sample = DepartmentRadioToastSystem.CreatePreviewToast();
        _sample.Name = "DepartmentRadioToastPlacementSample";
        AddChild(_sample);

        var hint = new RichTextLabel { MouseFilter = MouseFilterMode.Ignore };
        hint.SetMessage(Loc.GetString("blackm-radio-toast-placement-hint"), Color.FromHex("#C8D5CE"));
        var save = MakeButton("DepartmentRadioToastPlacementSave", "blackm-radio-toast-placement-save");
        var cancel = MakeButton("DepartmentRadioToastPlacementCancel", "blackm-radio-toast-placement-cancel");
        var reset = MakeButton("DepartmentRadioToastPlacementReset", "blackm-radio-toast-placement-reset");
        save.OnPressed += _ => _finish(_position);
        cancel.OnPressed += _ => _finish(null);
        reset.OnPressed += _ =>
        {
            _position = DepartmentRadioToastSystem.AutomaticToastPosition;
            InvalidateArrange();
            UserInterfaceManager.DeferAction(() =>
            {
                if (IsInsideTree)
                    GrabKeyboardFocus();
            });
        };

        var buttons = new BoxContainer
        {
            SeparationOverride = 5,
            Children = { reset, cancel, save },
        };
        var inner = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children = { hint, buttons },
        };
        _tools = new PanelContainer
        {
            Name = "DepartmentRadioToastPlacementTools",
            MouseFilter = MouseFilterMode.Stop,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#17211EF2"),
                BorderColor = Color.FromHex("#5F7468"),
                BorderThickness = new Thickness(1f),
                ContentMarginLeftOverride = 8f,
                ContentMarginRightOverride = 8f,
                ContentMarginTopOverride = 6f,
                ContentMarginBottomOverride = 6f,
            },
            Children = { inner },
        };
        AddChild(_tools);
    }

    private static Button MakeButton(string name, string text)
        => new()
        {
            Name = name,
            Text = Loc.GetString(text),
            HorizontalExpand = true,
            ClipText = true,
            DefaultCursorShape = CursorShape.Hand,
        };

    internal void UpdateDefaultPlacement()
    {
        if (_position == DepartmentRadioToastSystem.AutomaticToastPosition && _lastDefaultPlacement != _defaultPlacement())
            InvalidateArrange();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
        => Vector2.Zero;

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var play = PlayArea();
        if (play.Width <= 0f || play.Height <= 0f)
            return finalSize;

        var legacy = _defaultPlacement();
        _lastDefaultPlacement = legacy;
        var automatic = _position == DepartmentRadioToastSystem.AutomaticToastPosition;
        var normalWidth = DepartmentRadioToastSystem.ResolveToastWidth(play.Size);
        var width = automatic && legacy.Width >= DepartmentRadioToastPanel.MinimumWidth
            ? legacy.Width
            : normalWidth;
        var size = MeasureSample(width);
        var anchor = automatic
            ? DepartmentRadioToastSystem.NormalizeToastOrigin(play.Size, size, new Vector2(legacy.Right - size.X, legacy.Bottom - size.Y))
            : _position;
        var samplePosition = play.TopLeft + DepartmentRadioToastSystem.ResolveToastOrigin(play.Size, size, anchor);
        var sampleRect = UIBox2.FromDimensions(samplePosition, size);
        _sample.Arrange(sampleRect);

        var toolsWidth = MathF.Max(1f, MathF.Min(345f, play.Width - 2f * Gutter));
        _tools.Measure(new Vector2(toolsWidth, float.PositiveInfinity));
        var toolsSize = new Vector2(toolsWidth, _tools.DesiredSize.Y);
        var toolsX = play.Left + (play.Width - toolsWidth) * 0.5f;
        var top = UIBox2.FromDimensions(new Vector2(toolsX, play.Top + Gutter), toolsSize);
        var bottom = UIBox2.FromDimensions(new Vector2(toolsX, MathF.Max(play.Top + Gutter, play.Bottom - toolsSize.Y - Gutter)),
            toolsSize);
        _tools.Arrange(sampleRect.Intersects(top) ? bottom : top);
        return finalSize;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.TextReleaseFocus ||
            args.Function == EngineKeyFunctions.CloseModals ||
            args.Function == EngineKeyFunctions.EscapeMenu)
        {
            args.Handle();
            _finish(null);
            return;
        }

        if (args.Function != EngineKeyFunctions.UIClick)
        {
            base.KeyBindDown(args);
            return;
        }

        args.Handle();
        if (!PlayArea().Contains(args.RelativePosition))
            return;

        _startPointer = args.RelativePosition;
        var sampleRect = UIBox2.FromDimensions(_sample.Position, _sample.Size);
        var hitSample = sampleRect.Contains(_startPointer) && _sample.Width > 0f && _sample.Height > 0f;
        _grab = hitSample ? (_startPointer - _sample.Position) / _sample.Size : new Vector2(0.5f);
        _dragging = true;
        _moved = !hitSample;
        UserInterfaceManager.ControlFocused = this;
        if (_moved)
            MoveSample(_startPointer);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_dragging && (_moved || Vector2.DistanceSquared(args.RelativePosition, _startPointer) > 1f))
        {
            _moved = true;
            MoveSample(args.RelativePosition);
        }
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (!_dragging || args.Function != EngineKeyFunctions.UIClick)
            return;

        if (_moved || Vector2.DistanceSquared(args.RelativePosition, _startPointer) > 1f)
            MoveSample(args.RelativePosition);

        _dragging = false;
        if (UserInterfaceManager.ControlFocused == this)
            UserInterfaceManager.ControlFocused = null;

        args.Handle();
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        _dragging = false;
    }

    private void MoveSample(Vector2 cursor)
    {
        var play = PlayArea();
        var size = MeasureSample(DepartmentRadioToastSystem.ResolveToastWidth(play.Size));
        if (size.X < DepartmentRadioToastPanel.MinimumWidth || size.Y <= 0f)
            return;

        var topLeft = cursor - _grab * size - play.TopLeft;
        _position = DepartmentRadioToastSystem.NormalizeToastOrigin(play.Size, size, topLeft);
        InvalidateArrange();
    }

    private Vector2 MeasureSample(float width)
    {
        _sample.Measure(new Vector2(MathF.Max(0f, width), float.PositiveInfinity));
        return _sample.DesiredSize;
    }

    private UIBox2 PlayArea() => UIBox2.FromDimensions(Viewport.GlobalPosition - GlobalPosition, Viewport.Size);
}