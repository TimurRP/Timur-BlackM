using Content.Shared._BlackM.CustomHair;
using Robust.Shared.Maths;

namespace Content.Client._BlackM.CustomHair;

public enum HairDrawingTool : byte
{
    Pencil,
    Eraser,
    Fill,
    Eyedropper,
}

public sealed class HairDraft
{
    private const int Size = HairPixelCodec.Size;
    private const int FrameSize = Size * Size;
    private const int HistoryLimit = 64;
    private readonly List<Snapshot> _undo = new();
    private readonly List<Snapshot> _redo = new();
    private readonly byte[] _pixels = new byte[FrameSize * HairPixelCodec.Directions];
    private readonly List<Color> _palette = new() { Color.Transparent, Color.FromHex("#854A37") };
    private Snapshot? _gesture;
    private bool _gestureDirty;
    private int _previousX = -1;
    private int _previousY = -1;
    private int _activeDirection;
    private int _selectedIndex = 1;
    private HairDrawingTool _tool;

    private sealed record Snapshot(byte[] Pixels, Color[] Palette, int Selection);

    public event Action? Changed;
    public int ContentVersion { get; private set; }
    public int PaletteCount => _palette.Count - 1;
    public bool CanUndo => _undo.Count != 0 || _gestureDirty;
    public bool CanRedo => _redo.Count != 0 && !_gestureDirty;

    public int ActiveDirection
    {
        get => _activeDirection;
        set
        {
            if ((uint)value >= HairPixelCodec.Directions || value == _activeDirection)
                return;
            EndStroke();
            _activeDirection = value;
            Changed?.Invoke();
        }
    }

    public HairDrawingTool Tool
    {
        get => _tool;
        set
        {
            if (value == _tool)
                return;
            EndStroke();
            _tool = value;
            Changed?.Invoke();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if ((uint)value >= (uint)_palette.Count || value == _selectedIndex)
                return;
            EndStroke();
            _selectedIndex = value;
            Changed?.Invoke();
        }
    }

    public byte GetPixel(int direction, int x, int y)
    {
        return (uint)direction < HairPixelCodec.Directions && InFrame(x, y)
            ? _pixels[direction * FrameSize + y * Size + x]
            : (byte)0;
    }

    public Color GetColor(int index)
    {
        return (uint)index < (uint)_palette.Count ? _palette[index] : Color.Transparent;
    }

    public bool AddColor(Color color)
    {
        EndStroke();
        color = Opaque(color);
        var existing = _palette.IndexOf(color);
        if (existing > 0)
        {
            SelectedIndex = existing;
            return true;
        }
        if (PaletteCount >= HairPixelCodec.MaxColors)
            return false;

        Checkpoint(Capture());
        _palette.Add(color);
        _selectedIndex = PaletteCount;
        ContentChanged();
        return true;
    }

    public bool SetColor(int index, Color color)
    {
        if (index < 1 || index >= _palette.Count)
            return false;
        EndStroke();
        color = Opaque(color);
        if (_palette[index] == color)
            return false;
        Checkpoint(Capture());
        _palette[index] = color;
        ContentChanged();
        return true;
    }

    public void BeginStroke(int x, int y)
    {
        EndStroke();
        if (!InFrame(x, y))
            return;
        if (Tool == HairDrawingTool.Eyedropper)
        {
            SelectedIndex = GetPixel(ActiveDirection, x, y);
            return;
        }

        _gesture = Capture();
        if (Tool == HairDrawingTool.Fill)
        {
            if (Flood(x, y, (byte)SelectedIndex))
                MarkGestureChanged();
            EndStroke();
            return;
        }

        ContinueStroke(x, y);
    }

    public void ContinueStroke(int x, int y)
    {
        if (_gesture == null)
            return;
        if (!InFrame(x, y))
        {
            BreakStroke();
            return;
        }

        var x0 = _previousX < 0 ? x : _previousX;
        var y0 = _previousY < 0 ? y : _previousY;
        _previousX = x;
        _previousY = y;
        var dx = Math.Abs(x - x0);
        var dy = -Math.Abs(y - y0);
        var sx = x0 < x ? 1 : -1;
        var sy = y0 < y ? 1 : -1;
        var error = dx + dy;
        var value = Tool == HairDrawingTool.Eraser ? (byte)0 : (byte)SelectedIndex;
        var changed = false;
        while (true)
        {
            var pos = ActiveDirection * FrameSize + y0 * Size + x0;
            if (_pixels[pos] != value)
            {
                _pixels[pos] = value;
                changed = true;
            }
            if (x0 == x && y0 == y)
                break;
            var twice = 2 * error;
            if (twice >= dy)
            {
                error += dy;
                x0 += sx;
            }
            if (twice <= dx)
            {
                error += dx;
                y0 += sy;
            }
        }
        if (changed)
            MarkGestureChanged();
    }

    public void BreakStroke()
    {
        _previousX = _previousY = -1;
    }

    public void EndStroke()
    {
        var before = _gesture;
        var dirty = _gestureDirty;
        _gesture = null;
        _gestureDirty = false;
        BreakStroke();
        if (dirty && before != null)
        {
            Checkpoint(before);
            Changed?.Invoke();
        }
    }

    public bool CopyDirection(int source, int destination, bool mirror)
    {
        if ((uint)source >= HairPixelCodec.Directions || (uint)destination >= HairPixelCodec.Directions ||
            source == destination && !mirror)
            return false;

        EndStroke();
        var frame = new byte[FrameSize];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
            frame[y * Size + x] = GetPixel(source, mirror ? Size - 1 - x : x, y);
        var target = _pixels.AsSpan(destination * FrameSize, FrameSize);
        if (target.SequenceEqual(frame))
            return false;

        Checkpoint(Capture());
        frame.AsSpan().CopyTo(target);
        ContentChanged();
        return true;
    }

    public void Undo()
    {
        EndStroke();
        RestoreLast(_undo, _redo);
    }

    public void Redo()
    {
        EndStroke();
        RestoreLast(_redo, _undo);
    }

    public bool TryToPayload(out byte[] bytes)
    {
        var rgb = new byte[PaletteCount * 3];
        for (var i = 0; i < PaletteCount; i++)
        {
            var color = _palette[i + 1];
            rgb[i * 3] = color.RByte;
            rgb[i * 3 + 1] = color.GByte;
            rgb[i * 3 + 2] = color.BByte;
        }
        return HairPixelCodec.TryCanonicalize(HairPixelCodec.Encode(rgb, _pixels), out bytes);
    }

    public byte[] ToPayload()
    {
        if (!TryToPayload(out var result))
            throw new ArgumentException("The drawing contains no visible hair pixels.");
        return result;
    }

    public static HairDraft FromPayload(byte[] bytes)
    {
        if (!HairPixelCodec.TryCanonicalize(bytes, out var canonical))
            throw new ArgumentException("Invalid hair drawing.", nameof(bytes));
        var draft = new HairDraft();
        draft._palette.RemoveAt(1);
        for (var i = 0; i < canonical[1]; i++)
        {
            var offset = 2 + i * 3;
            draft._palette.Add(new Color(canonical[offset], canonical[offset + 1], canonical[offset + 2]));
        }
        for (var i = 0; i < draft._pixels.Length; i++)
            draft._pixels[i] = (byte)HairPixelCodec.IndexAt(canonical, i / FrameSize, i % Size, i / Size % Size);
        return draft;
    }

    private bool Flood(int x, int y, byte next)
    {
        var old = GetPixel(ActiveDirection, x, y);
        if (old == next)
            return false;

        var offset = ActiveDirection * FrameSize;
        var queue = new Queue<int>();
        Visit(x, y);
        while (queue.TryDequeue(out var p))
        {
            var px = p % Size;
            var py = p / Size;
            Visit(px - 1, py);
            Visit(px + 1, py);
            Visit(px, py - 1);
            Visit(px, py + 1);
        }
        return true;

        void Visit(int px, int py)
        {
            if (!InFrame(px, py))
                return;
            var p = py * Size + px;
            if (_pixels[offset + p] != old)
                return;
            _pixels[offset + p] = next;
            queue.Enqueue(p);
        }
    }

    private void MarkGestureChanged()
    {
        _gestureDirty = true;
        ContentChanged();
    }

    private void ContentChanged()
    {
        ContentVersion++;
        Changed?.Invoke();
    }

    private Snapshot Capture() => new((byte[])_pixels.Clone(), _palette.ToArray(), SelectedIndex);

    private void Checkpoint(Snapshot before)
    {
        if (_undo.Count == HistoryLimit)
            _undo.RemoveAt(0);
        _undo.Add(before);
        _redo.Clear();
    }

    private void RestoreLast(List<Snapshot> from, List<Snapshot> to)
    {
        if (from.Count == 0)
            return;
        var state = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(Capture());
        state.Pixels.CopyTo(_pixels, 0);
        _palette.Clear();
        _palette.AddRange(state.Palette);
        _selectedIndex = state.Selection;
        ContentChanged();
    }

    private static Color Opaque(Color color) => new(color.RByte, color.GByte, color.BByte);
    private static bool InFrame(int x, int y) => (uint)x < Size && (uint)y < Size;
}

