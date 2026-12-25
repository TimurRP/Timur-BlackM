using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Input;

namespace Content.Client._BlackM.CustomHair;

public sealed partial class HairCanvas : Control
{
    [Dependency] private IResourceCache _resources = default!;
    private const int Side = HairPixelCodec.Size;
    private HairDraft? _draft;
    private RSI.State? _head;
    private RSI.State? _eyes;
    private Color _skin;
    private Color _eyeColor;
    private int _zoom;
    private Vector2i? _cursor;
    private bool _drawing;
    private bool _panning;
    private Vector2 _lastPan;
    private Vector2 _pan;
    private bool _editing = true;

    public event Action? StrokeFinished;
    public event Action<int>? ZoomChanged;
    public bool ShowGrid { get; set; } = true;
    public int EffectiveZoom => Math.Max(1, (int) MathF.Round(Board().Step / UIScale));
    public int Zoom
    {
        get => _zoom;
        set
        {
            var next = value <= 0 ? 0 : Math.Clamp(value, 3, 22);
            if (_zoom == next)
                return;
            FinishStroke();
            _zoom = next;
            _pan = Vector2.Zero;
            ZoomChanged?.Invoke(next);
        }
    }
    public bool EditingEnabled
    {
        get => _editing;
        set
        {
            if (!value)
                FinishStroke();
            _editing = value;
        }
    }

    public HairCanvas()
    {
        IoCManager.InjectDependencies(this);
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        DefaultCursorShape = CursorShape.Crosshair;
    }

    public void Bind(HairDraft draft, HumanoidCharacterProfile profile)
    {
        FinishStroke();
        _draft = draft;
        _skin = profile.Appearance.SkinColor;
        _eyeColor = profile.Appearance.EyeColor;
        _head = _resources.GetResource<RSIResource>("/Textures/Mobs/Species/Human/parts.rsi").RSI[
            profile.Sex == Sex.Female ? "head_f" : "head_m"];
        _eyes = _resources.GetResource<RSIResource>("/Textures/Mobs/Customization/eyes.rsi").RSI["eyes"];
        _cursor = null;
    }

    private (Vector2 Origin, int Step) Board()
    {
        var available = (Vector2) PixelSize;
        var fit = Math.Max(1, (int) (Math.Min(available.X, available.Y) / Side));
        var step = _zoom == 0 ? fit : Math.Max(1, (int) MathF.Round(_zoom * UIScale));
        var extent = Side * step;
        var x = MathF.Floor((available.X - extent) / 2);
        var y = extent <= available.Y ? MathF.Floor((available.Y - extent) / 2) :
            MathF.Floor(Math.Clamp(available.Y / 2 - step * 10, available.Y - extent, 0));
        if (extent > available.X)
            x = MathF.Round(Math.Clamp(x + _pan.X * UIScale, available.X - extent, 0));
        if (extent > available.Y)
            y = MathF.Round(Math.Clamp(y + _pan.Y * UIScale, available.Y - extent, 0));
        return (new Vector2(x, y), step);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, (Vector2) PixelSize), LobbyPalette.Background);
        if (_draft == null || _head == null)
            return;
        var dir = _draft.ActiveDirection;
        var (origin, step) = Board();
        var board = UIBox2.FromDimensions(origin, new Vector2(Side * step));
        handle.DrawRect(board, LobbyPalette.HairPaper);
        for (var y = 0; y < Side; y++)
        {
            for (var x = (y + 1) & 1; x < Side; x += 2)
                handle.DrawRect(Cell(origin, step, x, y), LobbyPalette.HairAlternating);
        }
        handle.DrawTextureRect(_head.GetFrame((RsiDirection) dir, 0), board, _skin);
        if (_eyes != null)
            handle.DrawTextureRect(_eyes.GetFrame((RsiDirection) dir, 0), board, _eyeColor);

        for (var y = 0; y < Side; y++)
        {
            var x = 0;
            while (x < Side)
            {
                var first = x;
                var index = _draft.GetPixel(dir, x++, y);
                if (index == 0)
                    continue;
                while (x < Side && _draft.GetPixel(dir, x, y) == index)
                    x++;
                handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(first, y) * step,
                    new Vector2((x - first) * step, step)), _draft.GetColor(index));
            }
        }
        if (ShowGrid && step >= 5)
        {
            for (var i = 1; i < Side; i++)
            {
                var pos = step * i;
                handle.DrawLine(origin + new Vector2(pos, 0), origin + new Vector2(pos, Side * step), LobbyPalette.Grid);
                handle.DrawLine(origin + new Vector2(0, pos), origin + new Vector2(Side * step, pos), LobbyPalette.Grid);
            }
        }
        handle.DrawRect(board, LobbyPalette.Grid, false);
        if (_cursor is { } cursor)
            handle.DrawRect(Cell(origin, step, cursor.X, cursor.Y), _editing ? LobbyPalette.Focus : LobbyPalette.Danger, false);
    }

    private static UIBox2 Cell(Vector2 origin, int step, int x, int y) =>
        UIBox2.FromDimensions(origin + new Vector2(x, y) * step, new Vector2(step));

    private Vector2i? Hit(Vector2 position)
    {
        var (origin, step) = Board();
        var point = (position * UIScale - origin) / step;
        if (point.X < 0 || point.Y < 0 || point.X >= Side || point.Y >= Side ||
            position.X < 0 || position.Y < 0 || position.X >= Size.X || position.Y >= Size.Y)
            return null;
        return new Vector2i((int) point.X, (int) point.Y);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (_draft == null)
            return;
        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            FinishStroke();
            _panning = true;
            _lastPan = args.RelativePosition;
        }
        else if (args.Function == EngineKeyFunctions.UIClick)
        {
            _cursor = Hit(args.RelativePosition);
            if (_cursor is { } cell)
                StartStroke(cell);
        }
        else if (HasKeyboardFocus() && (args.Function == EngineKeyFunctions.TextSubmit ||
                                        args.Function == EngineKeyFunctions.TextNewline))
        {
            StartStroke(_cursor ?? new Vector2i(15, 5));
            FinishStroke();
        }
        else if (HasKeyboardFocus())
        {
            var delta = args.Function == EngineKeyFunctions.TextCursorLeft ? new Vector2i(-1, 0) :
                args.Function == EngineKeyFunctions.TextCursorRight ? new Vector2i(1, 0) :
                args.Function == EngineKeyFunctions.TextCursorUp ? new Vector2i(0, -1) :
                args.Function == EngineKeyFunctions.TextCursorDown ? new Vector2i(0, 1) : Vector2i.Zero;
            if (delta == Vector2i.Zero)
                return;
            var cell = (_cursor ?? new Vector2i(15, 5)) + delta;
            _cursor = new Vector2i(Math.Clamp(cell.X, 0, Side - 1), Math.Clamp(cell.Y, 0, Side - 1));
        }
        else
            return;
        args.Handle();
    }

    private void StartStroke(Vector2i cell)
    {
        if (!_editing || _draft == null)
            return;
        FinishStroke();
        _drawing = true;
        _draft.BeginStroke(cell.X, cell.Y);
    }

    private void MoveStroke(Vector2 position)
    {
        _cursor = Hit(position);
        if (!_drawing || _draft == null)
            return;
        if (_cursor is { } cell)
            _draft.ContinueStroke(cell.X, cell.Y);
        else
            _draft.BreakStroke();
    }

    private void FinishStroke()
    {
        if (!_drawing)
            return;
        _drawing = false;
        _draft?.EndStroke();
        StrokeFinished?.Invoke();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_panning)
        {
            var old = Board().Origin;
            var delta = args.RelativePosition - _lastPan;
            _lastPan = args.RelativePosition;
            _pan = Vector2.Zero;
            var basis = Board().Origin;
            _pan = (old - basis) / UIScale + delta;
            _pan = (Board().Origin - basis) / UIScale;
            return;
        }
        MoveStroke(args.RelativePosition);
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        if (args.Delta.Y == 0)
            return;
        var current = _zoom != 0 ? _zoom : (int) MathF.Round(Board().Step / UIScale);
        Zoom = current + (args.Delta.Y > 0 ? 2 : -2);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIRightClick && _panning)
        {
            _panning = false;
            args.Handle();
            return;
        }
        if (!_drawing || args.Function != EngineKeyFunctions.UIClick)
            return;
        MoveStroke(args.RelativePosition);
        FinishStroke();
        args.Handle();
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _cursor = null;
        if (_drawing)
            _draft?.BreakStroke();
    }

    protected override void ControlFocusExited()
    {
        _panning = false;
        FinishStroke();
        base.ControlFocusExited();
    }

    protected override void ExitedTree()
    {
        FinishStroke();
        base.ExitedTree();
    }
}
