using System.Numerics;
using Content.Shared._BlackM.Radio;
using Content.Shared.Speech;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioOverheadSystem : EntitySystem
{
    private const float Lifetime = 1.8f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private readonly Dictionary<NetEntity, TimeSpan> _pulses = new();
    private readonly List<NetEntity> _expired = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<DepartmentRadioTransmitPulseEvent>(OnTransmit);
        _overlays.AddOverlay(new DepartmentRadioOverheadOverlay(this));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<DepartmentRadioOverheadOverlay>();
        _pulses.Clear();
        base.Shutdown();
    }

    private void OnTransmit(DepartmentRadioTransmitPulseEvent args)
    {
        _pulses[args.Sender] = _timing.RealTime;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _expired.Clear();
        var now = _timing.RealTime;
        foreach (var (sender, start) in _pulses)
        {
            if ((now - start).TotalSeconds >= Lifetime)
                _expired.Add(sender);
        }

        foreach (var sender in _expired)
            _pulses.Remove(sender);
    }

    private sealed partial class DepartmentRadioOverheadOverlay : Overlay
    {
        private const string Path = "/Textures/_BlackM/Interface/Icons/department_radio_overhead.rsi";
        private const string State = "transmitting";
        private const float Gap = 0.08f;
        private const float Fade = 0.28f;
        private const float MaxSight = 24f;

        [Dependency] private IEntityManager _entities = default!;
        [Dependency] private IResourceCache _cache = default!;

        private readonly DepartmentRadioOverheadSystem _system;
        private readonly SharedTransformSystem _transforms;
        private readonly SharedContainerSystem _containers;
        private readonly SpriteSystem _sprites;
        private readonly ClientOccluderSystem _occluders;
        private RSI.State? _animation;

        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

        public DepartmentRadioOverheadOverlay(DepartmentRadioOverheadSystem system)
        {
            IoCManager.InjectDependencies(this);
            _system = system;
            _transforms = _entities.System<SharedTransformSystem>();
            _containers = _entities.System<SharedContainerSystem>();
            _sprites = _entities.System<SpriteSystem>();
            _occluders = _entities.System<ClientOccluderSystem>();
        }

        protected override bool BeforeDraw(in OverlayDrawArgs args)
        {
            return _system._pulses.Count != 0;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.Viewport.Eye is not { } eye)
                return;

            if (_animation == null)
            {
                var rsi = _cache.GetResource<RSIResource>(Path).RSI;
                if (!rsi.TryGetState(State, out _animation))
                    return;
            }

            var animation = _animation;
            var rotation = -eye.Rotation;
            var up = rotation.RotateVec(Vector2.UnitY);
            var view = args.WorldAABB.Enlarged(1f);
            var now = _system._timing.RealTime;

            foreach (var (sender, start) in _system._pulses)
            {
                var age = (float) (now - start).TotalSeconds;
                if (age >= Lifetime || !_entities.TryGetEntity(sender, out var uid) || uid is not { } entity ||
                    !_entities.TryGetComponent<TransformComponent>(entity, out var xform) || xform.MapID != args.MapId ||
                    !_entities.TryGetComponent<MetaDataComponent>(entity, out var meta) ||
                    meta.Deleted || (meta.Flags & MetaDataFlags.Detached) != 0 ||
                    !_entities.TryGetComponent<SpriteComponent>(entity, out var sprite) || !sprite.Visible ||
                    _containers.IsEntityOrParentInContainer(entity, meta, xform))
                    continue;

                var (position, angle) = _transforms.GetWorldPositionRotation(xform);
                if (!view.Contains(position) ||
                    !_occluders.InRangeUnoccluded(eye.Position, new MapCoordinates(position, args.MapId), MaxSight,
                        ignoreTouching: false))
                    continue;

                var bounds = _sprites.CalculateBounds((entity, sprite), position, angle, eye.Rotation);
                var top = MathF.Max(
                    MathF.Max(Vector2.Dot(bounds.TopLeft - position, up), Vector2.Dot(bounds.TopRight - position, up)),
                    MathF.Max(Vector2.Dot(bounds.BottomLeft - position, up), Vector2.Dot(bounds.BottomRight - position, up)));
                var speechOffset = _entities.TryGetComponent<SpeechComponent>(entity, out var speech)
                    ? speech.SpeechBubbleOffset
                    : 0f;
                var height = MathF.Max(top, 0.5f + speechOffset) + Gap;
                var frame = FrameAt(animation, age);
                var size = (Vector2) frame.Size / EyeManager.PixelsPerMeter;
                var center = position + up * (height + size.Y * 0.5f);
                var alpha = Math.Clamp((Lifetime - age) / Fade, 0f, 1f);
                var rect = new Box2Rotated(Box2.CenteredAround(center, size), rotation, center);
                args.WorldHandle.DrawTextureRect(frame, rect, Color.White.WithAlpha(alpha));
            }
        }

        private static Texture FrameAt(RSI.State state, float age)
        {
            var phase = state.AnimationLength > 0f ? age % state.AnimationLength : 0f;
            for (var i = 0; i < state.DelayCount; i++)
            {
                var delay = state.GetDelay(i);
                if (phase < delay)
                    return state.GetFrame(RsiDirection.South, i);

                phase -= delay;
            }

            return state.Frame0;
        }
    }
}