using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Rules;

internal sealed partial class BlackMRulesSignatureSheet : BoxContainer
{
    private readonly PaperEntrance _entrance;
    private readonly SignatureInk _ink;

    private bool _submitDown;
    private bool _locked;

    public bool HasMark => _ink.HasInk;
    public event Action? MarkChanged;
    public event Action? OnKeyboardConfirm;

    public BlackMRulesSignatureSheet(IResourceCache resources, BlackMRulesTypography typography, bool reduceMotion)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 7;
        CanKeyboardFocus = true;
        MouseFilter = MouseFilterMode.Pass;

        var instruction = new Label
        {
            Text = Loc.GetString("blackm-rules-sign-instruction"),
            FontOverride = typography.Interface,
            FontColorOverride = Color.FromHex("#E0DBD3"),
            Align = Label.AlignMode.Center,
            ClipText = true,
        };
        AddChild(instruction);

        _ink = new SignatureInk();
        _entrance = new PaperEntrance(new PaperArtwork(resources, _ink), reduceMotion)
        {
            VerticalExpand = true,
            HorizontalExpand = true,
        };
        AddChild(_entrance);

        var keyboard = new Label
        {
            Text = Loc.GetString("blackm-rules-sign-keyboard"),
            FontOverride = typography.Interface,
            FontColorOverride = Color.FromHex("#C6BEB2"),
            Align = Label.AlignMode.Center,
            ClipText = true,
        };
        AddChild(keyboard);
        _ink.Changed += () => MarkChanged?.Invoke();
    }

    public void AdvanceEntrance(float delta, bool reduceMotion) => _entrance.Advance(delta, reduceMotion);

    public void Lock()
    {
        _locked = true;
        _submitDown = false;
        _entrance.Advance(0f, reduceMotion: true);
        _ink.Lock();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.TextSubmit || _locked)
            return;

        _submitDown = true;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.TextSubmit || !_submitDown || _locked)
            return;

        _submitDown = false;
        args.Handle();
        if (HasMark)
            OnKeyboardConfirm?.Invoke();
        else
            _ink.PlaceMark();
    }

    protected override void ExitedTree()
    {
        _submitDown = false;
        _ink.Clear();
        base.ExitedTree();
    }

    private sealed class PaperEntrance : Control
    {
        private const float Duration = 0.28f;
        private readonly Control _paper;
        private float _elapsed;

        public PaperEntrance(Control paper, bool reduceMotion)
        {
            _paper = paper;
            _elapsed = reduceMotion ? Duration : 0f;
            RectClipContent = true;
            _paper.Modulate = Color.White.WithAlpha(reduceMotion ? 1f : 0.48f);
            AddChild(paper);
        }

        private float Remaining
        {
            get
            {
                var remaining = 1f - _elapsed / Duration;
                return remaining * remaining * remaining;
            }
        }

        public void Advance(float delta, bool reduceMotion)
        {
            if (_elapsed >= Duration)
                return;

            _elapsed = reduceMotion ? Duration : Math.Min(Duration, _elapsed + delta);
            _paper.Modulate = Color.White.WithAlpha(1f - 0.52f * Remaining);
            InvalidateArrange();
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            _paper.Arrange(UIBox2.FromDimensions(new Vector2(0f, 31f * Remaining), finalSize));
            return finalSize;
        }
    }

    private sealed class PaperArtwork : Control
    {
        private static readonly UIBox2 PaperCrop = UIBox2.FromDimensions(10, 9, 12, 14);
        private static readonly UIBox2 WritingArea = UIBox2.FromDimensions(2.18f, 4.25f, 7.64f, 7.38f);
        private static readonly ResPath PaperRsi = new("/Textures/Objects/Misc/bureaucracy.rsi");
        private readonly Texture? _paper;
        private readonly SignatureInk _ink;
        private UIBox2 _screen;

        public PaperArtwork(IResourceCache resources, SignatureInk ink)
        {
            _ink = ink;
            MouseFilter = MouseFilterMode.Ignore;
            if (resources.TryGetResource<RSIResource>(PaperRsi, out var source) &&
                source.RSI.TryGetState("paper", out var frame))
                _paper = frame.Frame0;

            AddChild(ink);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            _ink.Measure(availableSize);
            return Vector2.Zero;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var available = finalSize * UIScale;
            var margin = new Vector2(3f, 5f) * UIScale;
            var limit = Vector2.Max(Vector2.Zero, available - 2f * margin);
            var scale = Math.Min(limit.X / PaperCrop.Width, limit.Y / PaperCrop.Height);
            if (scale >= 1f)
                scale = MathF.Floor(scale);
            var paperSize = PaperCrop.Size * scale;
            var center = (available - paperSize) * 0.5f;
            var origin = new Vector2(MathF.Floor(center.X), MathF.Floor(center.Y));
            _screen = UIBox2.FromDimensions(origin, paperSize);
            _ink.Arrange(UIBox2.FromDimensions((origin + WritingArea.TopLeft * scale) / UIScale,
                WritingArea.Size * (scale / UIScale)));

            return finalSize;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (_screen.Width <= 0f || _screen.Height <= 0f)
                return;

            if (_paper != null)
                handle.DrawTextureRectRegion(_paper, _screen, PaperCrop);
            else
                handle.DrawRect(_screen, Color.FromHex("#F0ECE2"));

        }
    }

    private sealed partial class SignatureInk : Control
    {
        private const int MaxSegments = 512;
        private static readonly Color BlueInk = Color.FromHex("#243F64");
        private static readonly Color GuideLine = Color.FromHex("#A8B1BC");
        private readonly List<(Vector2 From, Vector2 To)> _segments = new();
        private readonly Vector2[] _quad = new Vector2[4];
        private Vector2? _last;
        private bool _dragging;
        private bool _locked;

        public bool HasInk => _segments.Count != 0;
        public event Action? Changed;

        public SignatureInk()
        {
            RectClipContent = true;
            MouseFilter = MouseFilterMode.Stop;
            DefaultCursorShape = CursorShape.Crosshair;
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            base.KeyBindDown(args);
            if (args.Function != EngineKeyFunctions.UIClick || _locked)
                return;

            BeginStroke(args.RelativePosition);
            args.Handle();
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            base.KeyBindUp(args);
            if (args.Function != EngineKeyFunctions.UIClick || !_dragging)
                return;

            ContinueStroke(args.RelativePosition);
            EndStroke();
            args.Handle();
        }

        protected override void MouseMove(GUIMouseMoveEventArgs args)
        {
            base.MouseMove(args);
            ContinueStroke(args.RelativePosition);
        }

        protected override void ControlFocusExited()
        {
            EndStroke();
            base.ControlFocusExited();
        }

        public void BeginStroke(Vector2 position)
        {
            if (_locked || !Contains(position))
                return;
            _dragging = true;
            _last = null;
            ContinueStroke(position);
        }

        public void ContinueStroke(Vector2 position)
        {
            if (!_dragging || _locked)
                return;

            if (!Contains(position))
            {
                _last = null;
                return;
            }

            var point = Vector2.Clamp(position / Size, new Vector2(0.02f), new Vector2(0.98f));
            var last = _last ?? point;
            if (_last.HasValue && Vector2.DistanceSquared(last * Size, point * Size) < 1.44f)
                return;

            AddInk(last, point);
            _last = point;
        }

        public void EndStroke()
        {
            _dragging = false;
            _last = null;
        }

        public void Clear()
        {
            EndStroke();
            if (_segments.Count == 0)
                return;

            _segments.Clear();
            Changed?.Invoke();
        }

        public void PlaceMark()
        {
            if (_locked || HasInk)
                return;

            EndStroke();
            AddInk(new Vector2(0.43f, 0.39f), new Vector2(0.57f, 0.59f));
            AddInk(new Vector2(0.56f, 0.38f), new Vector2(0.44f, 0.61f));
        }

        public void Lock()
        {
            _locked = true;
            EndStroke();
            MouseFilter = MouseFilterMode.Ignore;
        }

        private bool Contains(Vector2 position)
            => Size.X > 0f && Size.Y > 0f && position.X >= 0f && position.Y >= 0f &&
               position.X <= Size.X && position.Y <= Size.Y;

        private void AddInk(Vector2 from, Vector2 to)
        {
            if (_segments.Count >= MaxSegments)
                return;

            var wasEmpty = _segments.Count == 0;
            _segments.Add((from, to));
            if (wasEmpty)
                Changed?.Invoke();
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var area = (Vector2) PixelSize;
            if (area.X <= 0f || area.Y <= 0f)
                return;

            var width = Math.Max(1f, 1.35f * UIScale);
            var lineY = area.Y * 0.79f;
            handle.DrawRect(UIBox2.FromDimensions(area.X * 0.06f, lineY, area.X * 0.88f, Math.Max(1f, UIScale)), GuideLine);
            foreach (var (from, to) in _segments)
            {
                var start = from * area;
                var end = to * area;
                var direction = end - start;
                if (direction.LengthSquared() < 0.001f)
                {
                    handle.DrawCircle(start, width, BlueInk);
                    continue;
                }

                var normal = Vector2.Normalize(new Vector2(-direction.Y, direction.X)) * width;
                _quad[0] = start - normal;
                _quad[1] = start + normal;
                _quad[2] = end + normal;
                _quad[3] = end - normal;
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, BlueInk);
            }
        }
    }
}
