using System.Numerics;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.RiftHotspot;

public sealed partial class RiftEmergingVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, Applied> _applied = new();
    private readonly List<EntityUid> _finished = new();
    private RiftEmergingOverlay _overlay = default!;

    private sealed class Applied(SpriteComponent sprite)
    {
        public readonly SpriteComponent Sprite = sprite;
        public Vector2 BaseOffset = sprite.Offset;
        public Vector2 BaseScale = sprite.Scale;
        public Color BaseColor = sprite.Color;
        public Vector2 Offset;
        public Vector2 Scale = sprite.Scale;
        public Color Color = sprite.Color;
    }

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new RiftEmergingOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        _finished.Clear();
        foreach (var uid in _applied.Keys)
            _finished.Add(uid);
        foreach (var uid in _finished)
            Restore(uid);
        _finished.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var eyeRotation = _eye.CurrentEye.Rotation;

        var query = EntityQueryEnumerator<RiftEmergingComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var emerging, out var sprite, out var xform))
        {
            if (!_applied.TryGetValue(uid, out var applied) || !ReferenceEquals(applied.Sprite, sprite))
            {
                applied = new Applied(sprite);
                _applied[uid] = applied;
            }

            if (sprite.Offset != applied.BaseOffset + applied.Offset)
                applied.BaseOffset = sprite.Offset - applied.Offset;
            if (sprite.Scale != applied.Scale)
                applied.BaseScale = sprite.Scale;
            if (sprite.Color != applied.Color)
                applied.BaseColor = sprite.Color;

            var progress = RiftEmergingMath.Flight(emerging, now);
            var landing = _transform.GetWorldPosition(xform);
            var world = RiftEmergingMath.Position(emerging, landing, progress, eyeRotation) - landing;

            var spriteAngle = sprite.NoRotation ? -eyeRotation : _transform.GetWorldRotation(xform);
            if (!sprite.NoRotation && sprite.SnapCardinals)
                spriteAngle -= (spriteAngle + eyeRotation).RoundToCardinalAngle();

            applied.Offset = (-spriteAngle).RotateVec(world);
            applied.Scale = applied.BaseScale * RiftEmergingMath.Scale(progress);

            var glow = 1f - RiftEmergingMath.Smooth(progress * 1.15f);
            var tint = Color.InterpolateBetween(emerging.Color, Color.White, 0.35f);
            applied.Color = Color.InterpolateBetween(applied.BaseColor, tint, glow * 0.85f)
                .WithAlpha(applied.BaseColor.A * Math.Clamp(progress * 6f, 0f, 1f));

            _sprites.SetOffset((uid, sprite), applied.BaseOffset + applied.Offset);
            _sprites.SetScale((uid, sprite), applied.Scale);
            _sprites.SetColor((uid, sprite), applied.Color);
        }

        _finished.Clear();
        foreach (var uid in _applied.Keys)
        {
            if (!HasComp<RiftEmergingComponent>(uid))
                _finished.Add(uid);
        }

        foreach (var uid in _finished)
            Restore(uid);
    }

    private void Restore(EntityUid uid)
    {
        if (!_applied.Remove(uid, out var applied) || applied.Sprite.Deleted || TerminatingOrDeleted(uid))
            return;

        var sprite = applied.Sprite;
        _sprites.SetOffset((uid, sprite), applied.BaseOffset);
        _sprites.SetScale((uid, sprite), applied.BaseScale);
        _sprites.SetColor((uid, sprite), applied.BaseColor);
    }
}
