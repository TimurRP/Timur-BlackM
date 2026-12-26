using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._BlackM.VoidFall;
using Content.Shared.Rotation;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Timing;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._BlackM.VoidFall;

public sealed partial class BlackMVoidFallVisualsSystem : SharedBlackMVoidFallSystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private readonly Dictionary<EntityUid, SpriteComponent> _underFloor = new();
    private readonly List<EntityUid> _finished = new();
    private readonly Dictionary<EntityUid, (MapId Map, Vector2 Origin, float Reach, TimeSpan Until)> _restingReach = new();
    private EntityQuery<TransformComponent> _xforms;
    private EntityQuery<MetaDataComponent> _metadata;

    public override void Initialize()
    {
        base.Initialize();
        _xforms = GetEntityQuery<TransformComponent>();
        _metadata = GetEntityQuery<MetaDataComponent>();
        UpdatesAfter.Add(typeof(ContainerSystem));
        UpdatesBefore.Add(typeof(SpriteTreeSystem));
        SubscribeLocalEvent<BlackMVoidFallingComponent, ComponentRemove>(OnRemove);
        _overlays.AddOverlay(new BlackMVoidFallOverlay(this));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<BlackMVoidFallOverlay>();
        _finished.Clear();
        _finished.AddRange(_underFloor.Keys);
        foreach (var uid in _finished)
            Restore(uid);
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _finished.Clear();
        foreach (var (uid, held) in _underFloor)
        {
            if (TerminatingOrDeleted(uid) ||
                !TryComp<BlackMVoidFallingComponent>(uid, out var fall) ||
                !TryComp<SpriteComponent>(uid, out var sprite) || !ReferenceEquals(sprite, held) ||
                !CanTrack(uid, fall, held))
            {
                _finished.Add(uid);
            }
        }
        foreach (var uid in _finished)
            Restore(uid);

        var query = EntityQueryEnumerator<BlackMVoidFallingComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var fall, out var sprite))
        {
            if (!CanTrack(uid, fall, sprite))
                continue;

            if (_underFloor.ContainsKey(uid))
            {
                if (!sprite.ContainerOccluded)
                    _sprites.SetContainerOccluded((uid, sprite), true);
                continue;
            }

            if (sprite.ContainerOccluded)
                continue;

            _underFloor.Add(uid, sprite);
            _sprites.SetContainerOccluded((uid, sprite), true);
        }
    }

    private bool CanTrack(EntityUid uid, BlackMVoidFallingComponent fall, SpriteComponent sprite) =>
        sprite.Visible && !sprite.OverrideContainerOcclusion && fall.EndTime != TimeSpan.Zero &&
        _metadata.TryComp(uid, out var meta) && (meta.Flags & MetaDataFlags.Detached) == 0 &&
        _xforms.TryComp(uid, out var xform) && xform.MapID != MapId.Nullspace &&
        !_containers.IsEntityOrParentInContainer(uid);

    private void OnRemove(Entity<BlackMVoidFallingComponent> ent, ref ComponentRemove args)
    {
        Restore(ent.Owner);
    }

    private void Restore(EntityUid uid)
    {
        _restingReach.Remove(uid);
        if (!_underFloor.Remove(uid, out var held) || TerminatingOrDeleted(uid) ||
            !TryComp<SpriteComponent>(uid, out var current) || !ReferenceEquals(current, held) ||
            _containers.IsEntityOrParentInContainer(uid))
            return;

        _sprites.SetContainerOccluded((uid, current), false);
    }

    private bool IsCovered(MapCoordinates point)
    {
        if (!_map.TryFindGridAt(point, out var gridUid, out var grid))
            return false;

        var tile = _map.CoordinatesToTile(gridUid, grid, _transform.ToCoordinates(gridUid, point));
        return _map.TryGetTileRef(gridUid, grid, tile, out var reference) && !reference.Tile.IsEmpty;
    }

    private float GetReach(EntityUid uid, BlackMVoidFallingComponent fall, MapId map, Vector2 origin, TimeSpan now)
    {
        if (fall.Resting && _restingReach.TryGetValue(uid, out var entry) &&
            entry.Map == map && entry.Origin == origin && now < entry.Until)
            return entry.Reach;

        var reach = fall.LooseItem && !fall.ImpactDebris ? 2.38f : 2.64f;
        for (var step = 1; step <= 22; step++)
        {
            var distance = reach * step / 22f;
            if (!IsCovered(new MapCoordinates(origin - Vector2.UnitY * distance, map)))
                continue;

            reach = MathF.Max(0f, distance - 0.19f);
            break;
        }

        if (fall.Resting)
            _restingReach[uid] = (map, origin, reach, now + TimeSpan.FromSeconds(0.2));
        return reach;
    }

    private TimeSpan GetRenderStateTime()
    {
        var (baseTime, baseTick) = _timing.TimeBase;
        var ticks = Math.Max(0L, (long) _timing.LastRealTick.Value - baseTick.Value);
        var period = _timing.TickPeriod.Ticks;
        var fraction = Math.Clamp(_timing.TickRemainder.Ticks, 0L, period);
        return baseTime + TimeSpan.FromTicks(ticks * period + fraction);
    }

    internal void DrawBelowFloor(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || _underFloor.Count == 0)
            return;

        var down = -Vector2.UnitY;
        var now = _timing.CurTime;
        var stateTime = GetRenderStateTime();
        var visibleBounds = args.WorldAABB.Enlarged(3.1f);
        var handle = args.WorldHandle;

        foreach (var (uid, sprite) in _underFloor)
        {
            if (!sprite.Visible || !sprite.ContainerOccluded || sprite.Color.A <= 0f ||
                !TryComp<BlackMVoidFallingComponent>(uid, out var fall) ||
                !_xforms.TryComp(uid, out var xform) || xform.MapID != args.MapId ||
                !_metadata.TryComp(uid, out var metadata) ||
                (metadata.Flags & MetaDataFlags.Detached) != 0 ||
                _containers.IsEntityOrParentInContainer(uid))
                continue;

            var origin = _transform.GetWorldPosition(xform);
            if (!visibleBounds.Contains(origin) || IsCovered(new MapCoordinates(origin, args.MapId)))
                continue;

            var renderTime = fall.BreaksAtImpact || fall.ImpactDebris ? stateTime : now;
            var age = (float) (renderTime - fall.StartTime).TotalSeconds;
            var lipTime = fall.LipSeconds;
            var progress = fall.Resting ? 1f : Math.Clamp((age - lipTime) / (fall.AnimationSeconds - lipTime), 0f, 1f);
            var contactAt = fall.ContactProgress;
            if (fall.BreaksAtImpact && !fall.Resting)
                progress = MathF.Min(progress, contactAt * 0.98f);

            var descent = Math.Clamp(progress / contactAt, 0f, 1f);
            var depth = descent * descent;
            var contact = Math.Clamp((progress - contactAt) / (1f - contactAt), 0f, 1f);
            var settled = contact * contact * (3f - 2f * contact);
            var rebound = fall.Resting ? 0f : MathF.Sin(MathF.PI * contact) * (1f - contact);
            var lipStep = progress == 0f ? Math.Clamp(age / lipTime, 0f, 1f) : 1f;

            var impact = fall.ImpactDebris
                ? Math.Clamp((float) (renderTime - fall.EndTime).TotalSeconds / 0.30f, 0f, 1f)
                : 1f;
            var impactTravel = 1f - impact;
            var impactOffset = fall.ImpactOffset * (impactTravel * impactTravel * 0.72f);
            var impactHop = MathF.Sin(MathF.PI * impact) * impactTravel * 0.14f;

            var reach = GetReach(uid, fall, args.MapId, origin, now);
            var bounce = fall.LooseItem ? 0.23f : 0.08f;
            var ground = origin + down * reach - impactOffset;
            var position = origin + down * (depth * reach + lipStep * (1f - depth) * 0.08f - rebound * bounce - impactHop)
                - impactOffset;
            var scale = sprite.Scale;
            var rotation = sprite.Rotation;
            var color = sprite.Color;
            var sign = (GetNetEntity(uid).GetHashCode() & 1) == 0 ? 1f : -1f;
            var size = 1f / (1f + depth * (fall.LooseItem ? 0.62f : 0.52f));
            var tilt = progress > 0f ? MathF.Min(descent * 5f, 1f) : lipStep;
            var settledScale = scale * size * new Vector2(1f + rebound * 0.16f, 1f - rebound * 0.18f);
            var remains = fall.LooseItem || fall.Resting ||
                TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState == MobState.Dead;
            var shade = 1f - depth * (remains ? 0.58f : 0.05f);
            var angle = rotation + Angle.FromDegrees(sign * (tilt * 17f + descent * 17f));

            if (fall.LooseItem)
            {
                var tumbling = rotation + Angle.FromDegrees(sign * (lipStep * 12f + descent * 140f));
                var tipped = rotation + Angle.FromDegrees(sign * (17f + rebound * 23f));
                angle = Angle.Lerp(tumbling, tipped, settled) + Angle.FromDegrees(sign * impactTravel * 28f);
            }
            else if (TryComp<RotationVisualsComponent>(uid, out var pose))
            {
                var flatten = Math.Clamp((descent - 0.39f) / 0.61f, 0f, 1f);
                flatten = flatten * flatten * (3f - 2f * flatten);
                angle = Angle.Lerp(angle, pose.HorizontalRotation, flatten) + new Angle(sign * rebound * 0.10f);
            }

            try
            {
                if (reach > 0.25f)
                {
                    var opacity = Math.Clamp(descent * 1.25f, 0f, 1f);
                    var width = fall.LooseItem ? 0.26f : 0.38f;
                    var shadow = ground + down * 0.11f;
                    handle.SetTransform(Matrix3x2.CreateScale(width * (1.20f - depth * 0.20f), 0.10f)
                        * Matrix3x2.CreateTranslation(shadow));
                    handle.DrawCircle(Vector2.Zero, 1f, new Color(0.014f, 0.011f, 0.009f, color.A * opacity * 0.15f));
                    handle.SetTransform(Matrix3x2.CreateScale(width * 0.66f, 0.073f)
                        * Matrix3x2.CreateTranslation(shadow));
                    handle.DrawCircle(Vector2.Zero, 1f, new Color(0.016f, 0.012f, 0.010f, color.A * opacity * 0.16f));
                    handle.SetTransform(Matrix3x2.Identity);


                    var dust = fall.ImpactCue
                        ? Math.Clamp((impact + 0.045f) * 1.65f, 0f, 1f)
                        : Math.Clamp(contact * 2.2f, 0f, 1f);
                    if (dust > 0f && dust < 1f)
                    {
                        var spread = 0.12f + dust * 0.46f;
                        var spark = new Color(0.57f, 0.45f, 0.32f, color.A * 0.17f * (1f - dust));
                        handle.DrawCircle(ground + new Vector2(-spread, dust * 0.14f), 0.047f, spark);
                        handle.DrawCircle(ground + new Vector2(spread * 0.88f, dust * 0.19f), 0.039f, spark);
                        handle.DrawCircle(ground + new Vector2(-spread * 0.51f, -dust * 0.12f), 0.035f, spark);
                    }
                }

                _sprites.SetScale((uid, sprite), settledScale);
                _sprites.SetRotation((uid, sprite), angle);
                _sprites.SetColor((uid, sprite), new Color(color.R * shade, color.G * shade, color.B * shade, color.A));
                _sprites.RenderSprite((uid, sprite), handle, eye.Rotation, _transform.GetWorldRotation(xform),
                    position, _sprites.GetPostShaders((uid, sprite)));
            }
            finally
            {
                _sprites.SetScale((uid, sprite), scale);
                _sprites.SetRotation((uid, sprite), rotation);
                _sprites.SetColor((uid, sprite), color);
                handle.SetTransform(Matrix3x2.Identity);
            }
        }
    }
}

public sealed class BlackMVoidFallOverlay : Overlay
{
    private readonly BlackMVoidFallVisualsSystem _system;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public BlackMVoidFallOverlay(BlackMVoidFallVisualsSystem system)
    {
        _system = system;
        ZIndex = ParallaxSystem.ParallaxZIndex + 1;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _system.DrawBelowFloor(args);
    }
}
