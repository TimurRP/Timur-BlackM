using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using static Content.Client._BlackM.RiftHotspot.RiftFogOverlay;

namespace Content.Client._BlackM.RiftHotspot;

public sealed partial class RiftVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private RiftLeapSystem _leap = default!;

    private const float MinimumScale = 0.04f;

    private static readonly FogLayer[] Background =
    {
        new(0.15f, 48f, 3f, new Vector2(0.004f, 0.0015f), FogTint.Deep, FogTint.Far, 0.26f, 0.8f, 0f, 0.12f, false),
        new(0.4f, 32f, 3f, new Vector2(-0.006f, 0.003f), FogTint.Far, FogTint.Mist, 0.16f, 0.7f, -0.04f, 0.15f, false),
        new(0.7f, 22f, 3f, new Vector2(0.009f, -0.004f), FogTint.Near, FogTint.Mist, 0.1f, 0.6f, -0.06f, 0.18f, false),
    };

    private static readonly FogLayer[] Ground =
    {
        new(1f, 24f, 4f, new Vector2(0.012f, 0.005f), FogTint.Mist, FogTint.Mist, 0.05f, 0.55f, 0f, 0.14f, true),
    };

    private readonly Dictionary<EntityUid, Vector2> _shakes = new();
    private readonly HashSet<EntityUid> _shaking = new();
    private readonly Dictionary<EntityUid, LeapSprite> _leaps = new();
    private readonly List<EntityUid> _finished = new();
    private Overlay[] _overlayList = Array.Empty<Overlay>();

    private sealed class LeapSprite(SpriteComponent sprite)
    {
        public readonly SpriteComponent Sprite = sprite;
        public Vector2 BaseOffset = sprite.Offset;
        public Vector2 BaseScale = sprite.Scale;
        public Vector2 Offset;
        public Vector2 Scale = sprite.Scale;
    }

    public override void Initialize()
    {
        base.Initialize();
        _overlayList = new Overlay[]
        {
            new RiftFxOverlay(),
            new RiftVoidFogOverlay(ParallaxSystem.ParallaxZIndex + 1, Background),
            new RiftGroundMistOverlay(Ground),
        };

        foreach (var overlay in _overlayList)
            _overlays.AddOverlay(overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var overlay in _overlayList)
            _overlays.RemoveOverlay(overlay);

        _finished.Clear();
        _finished.AddRange(_leaps.Keys);
        foreach (var uid in _finished)
            RestoreLeap(uid);

        _finished.Clear();
        _shakes.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        UpdatePortals(now);
        UpdateCores(now);
        UpdateLeaps(now + _timing.TickPeriod * (_timing.TickFraction / (double) ushort.MaxValue));
    }

    private void UpdatePortals(TimeSpan now)
    {
        var time = (float) (_timing.RealTime.TotalSeconds % 3600.0);
        var portals = EntityQueryEnumerator<RiftHotspotComponent, SpriteComponent>();
        while (portals.MoveNext(out var uid, out var hotspot, out var sprite))
        {
            var presence = RiftHotspotMath.Presence(hotspot, now);
            var breathe = 1f + 0.035f * MathF.Sin(time * 2.3f + uid.Id);
            var scale = MathF.Max(MinimumScale, presence * breathe);
            _sprite.SetScale((uid, sprite), new Vector2(scale, scale));
            _sprite.SetVisible((uid, sprite), presence > 0.01f);
        }
    }

    private void UpdateCores(TimeSpan now)
    {
        _shaking.Clear();
        var cores = EntityQueryEnumerator<RiftCoreComponent, SpriteComponent>();
        while (cores.MoveNext(out var uid, out var core, out var sprite))
        {
            _shakes.TryGetValue(uid, out var applied);
            if (core.BreakStart is not { } start)
            {
                if (applied == Vector2.Zero)
                    continue;

                _sprite.SetOffset((uid, sprite), sprite.Offset - applied);
                _shakes.Remove(uid);
                continue;
            }

            var progress = Math.Clamp((float) ((now - start) / core.BreakDuration), 0f, 1f);
            var amplitude = 0.015f + 0.06f * progress * progress;
            var shake = new Vector2(_random.NextFloat(-1f, 1f), _random.NextFloat(-1f, 1f)) * amplitude;

            _shaking.Add(uid);
            _shakes[uid] = shake;
            _sprite.SetOffset((uid, sprite), sprite.Offset - applied + shake);
        }

        if (_shakes.Count == _shaking.Count)
            return;

        _finished.Clear();
        foreach (var uid in _shakes.Keys)
        {
            if (!_shaking.Contains(uid))
                _finished.Add(uid);
        }

        foreach (var uid in _finished)
            _shakes.Remove(uid);

        _finished.Clear();
    }

    private void UpdateLeaps(TimeSpan now)
    {
        if (_leaps.Count == 0 && EntityManager.Count<RiftLeapComponent>() == 0)
            return;

        var eyeRotation = _eye.CurrentEye.Rotation;
        var up = (-eyeRotation).RotateVec(Vector2.UnitY);

        var query = EntityQueryEnumerator<RiftLeapComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var leap, out var sprite, out var xform))
        {
            if (!_leaps.TryGetValue(uid, out var applied) || !ReferenceEquals(applied.Sprite, sprite))
            {
                applied = new LeapSprite(sprite);
                _leaps[uid] = applied;
            }

            if (sprite.Offset != applied.BaseOffset + applied.Offset)
                applied.BaseOffset = sprite.Offset - applied.Offset;
            if (sprite.Scale != applied.Scale)
                applied.BaseScale = sprite.Scale;

            var arc = MathF.Sin(_leap.Progress(leap, now) * MathF.PI);
            var world = up * arc * leap.Height;

            var spriteAngle = sprite.NoRotation ? -eyeRotation : _transform.GetWorldRotation(xform);
            if (!sprite.NoRotation && sprite.SnapCardinals)
                spriteAngle -= (spriteAngle + eyeRotation).RoundToCardinalAngle();

            applied.Offset = (-spriteAngle).RotateVec(world);
            applied.Scale = applied.BaseScale * (1f + 0.12f * arc);

            _sprite.SetOffset((uid, sprite), applied.BaseOffset + applied.Offset);
            _sprite.SetScale((uid, sprite), applied.Scale);
        }

        _finished.Clear();
        foreach (var uid in _leaps.Keys)
        {
            if (!HasComp<RiftLeapComponent>(uid))
                _finished.Add(uid);
        }

        foreach (var uid in _finished)
            RestoreLeap(uid);

        _finished.Clear();
    }

    private void RestoreLeap(EntityUid uid)
    {
        if (!_leaps.Remove(uid, out var applied) || TerminatingOrDeleted(uid))
            return;

        _sprite.SetOffset((uid, applied.Sprite), applied.BaseOffset);
        _sprite.SetScale((uid, applied.Sprite), applied.BaseScale);
    }
}
