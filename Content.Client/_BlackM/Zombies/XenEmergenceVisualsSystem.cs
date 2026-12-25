using System.Numerics;
using Content.Client.Graphics;
using Content.Shared._BlackM.Zombies;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Zombies;

public sealed partial class XenEmergenceVisualsSystem : XenEmergenceBlockerSystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IGameTiming _clock = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;

    private const string Pass = "blackm-xen-emergence";
    private static readonly ProtoId<ShaderPrototype> Shader = "BlackMXenEmergence";
    private readonly Dictionary<EntityUid, (SpriteComponent Sprite, ShaderInstance Shader)> _active = new();
    private readonly Dictionary<EntityUid, FlightVisual> _flights = new();
    private readonly List<EntityUid> _finished = new();

    private sealed class FlightVisual(SpriteComponent sprite)
    {
        public readonly SpriteComponent Sprite = sprite;
        public Vector2 BaseOffset = sprite.Offset;
        public Vector2 AppliedOffset;
        public bool HasAppliedOffset;
        public bool OriginUnavailable;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenEmergingComponent, AfterAutoHandleStateEvent>(OnState);
    }

    public override void Shutdown()
    {
        foreach (var effect in _active.Values)
            _sprites.RemovePostShader(effect.Sprite, Pass);
        foreach (var (uid, flight) in _flights)
            RestoreFlight(uid, flight);

        _active.Clear();
        _flights.Clear();
        base.Shutdown();
    }

    protected override void OnStart(Entity<XenEmergingComponent> ent, ref ComponentStartup args)
    {
        base.OnStart(ent, ref args);
        UpdateEffect(ent);
    }

    private void OnState(Entity<XenEmergingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.Running)
            UpdateEffect(ent);
    }

    protected override void OnStop(Entity<XenEmergingComponent> ent, ref ComponentShutdown args)
    {
        base.OnStop(ent, ref args);
        RemoveEffect(ent);
    }

    private void UpdateEffect(Entity<XenEmergingComponent> ent)
    {
        var now = _clock.CurTime - _metadata.GetPauseTime(ent);
        if (ent.Comp.EndTime <= now || !TryComp<SpriteComponent>(ent, out var sprite))
        {
            RemoveEffect(ent);
            return;
        }

        var progress = GetProgress(ent.Comp.EndTime - now, ent.Comp.RiseDuration);
        if (ent.Comp.FlightOrigin is { } origin)
        {
            RemoveShader(ent);
            UpdateFlight(ent, sprite, origin, progress);
            return;
        }

        RemoveFlight(ent);
        if (_active.TryGetValue(ent, out var effect) && ReferenceEquals(effect.Sprite, sprite))
        {
            effect.Shader.SetParameter("progress", progress);
            return;
        }

        RemoveShader(ent);
        var shader = ProtoMan.Index(Shader).InstanceUnique();
        shader.SetParameter("progress", progress);
        _sprites.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(Pass, shader)
        {
            Before = ContentPostShaderIds.BeforeOutlines,
        });
        _active.Add(ent, (sprite, shader));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _clock.CurTime;

        var flights = AllEntityQuery<XenEmergingComponent, SpriteComponent>();
        while (flights.MoveNext(out var uid, out var emerging, out var sprite))
        {
            if (emerging.FlightOrigin is not { } origin)
                continue;

            RemoveShader(uid);
            var remaining = emerging.EndTime + _metadata.GetPauseTime(uid) - now;
            if (remaining <= TimeSpan.Zero)
                RemoveFlight(uid);
            else
                UpdateFlight(uid, sprite, origin, GetProgress(remaining, emerging.RiseDuration));
        }

        _finished.Clear();
        foreach (var (uid, flight) in _flights)
        {
            if (!TryComp<XenEmergingComponent>(uid, out var emerging) || emerging.FlightOrigin == null ||
                !TryComp<SpriteComponent>(uid, out var sprite) || !ReferenceEquals(sprite, flight.Sprite) ||
                emerging.EndTime + _metadata.GetPauseTime(uid) <= now)
            {
                _finished.Add(uid);
            }
        }

        foreach (var uid in _finished)
            RemoveFlight(uid);

        _finished.Clear();
        foreach (var (uid, effect) in _active)
        {
            if (!TryComp<XenEmergingComponent>(uid, out var emerging) || emerging.FlightOrigin != null ||
                !TryComp<SpriteComponent>(uid, out var sprite) || !ReferenceEquals(sprite, effect.Sprite))
            {
                _finished.Add(uid);
                continue;
            }

            var remaining = emerging.EndTime + _metadata.GetPauseTime(uid) - now;
            if (remaining <= TimeSpan.Zero)
                _finished.Add(uid);
            else
                effect.Shader.SetParameter("progress", GetProgress(remaining, emerging.RiseDuration));
        }

        foreach (var uid in _finished)
            RemoveShader(uid);
    }

    private void UpdateFlight(EntityUid uid, SpriteComponent sprite, NetCoordinates origin, float progress)
    {
        if (TerminatingOrDeleted(uid) ||
            !TryComp<MetaDataComponent>(uid, out var metadata) || (metadata.Flags & MetaDataFlags.Detached) != 0 ||
            !TryComp<TransformComponent>(uid, out var xform) || xform.MapID == MapId.Nullspace)
        {
            RemoveFlight(uid);
            return;
        }

        if (!_flights.TryGetValue(uid, out var flight) || !ReferenceEquals(flight.Sprite, sprite))
        {
            RemoveFlight(uid);
            flight = new FlightVisual(sprite);
            _flights.Add(uid, flight);
        }

        if (flight.OriginUnavailable)
            return;

        if (!TryGetEntity(origin.NetEntity, out var source) || source is not { } sourceUid ||
            TerminatingOrDeleted(sourceUid) || !TryComp<TransformComponent>(sourceUid, out var sourceXform) ||
            sourceXform.MapID != xform.MapID ||
            !TryComp<MetaDataComponent>(sourceUid, out var sourceMeta) ||
            (sourceMeta.Flags & MetaDataFlags.Detached) != 0)
        {
            HandleUnavailableOrigin(uid, flight);
            return;
        }

        var portal = _transform.ToMapCoordinates(new EntityCoordinates(sourceUid, origin.Position), false);
        var landing = _transform.GetMapCoordinates(xform);
        var delta = portal.Position - landing.Position;
        if (portal.MapId != landing.MapId || !float.IsFinite(delta.X) || !float.IsFinite(delta.Y))
        {
            HandleUnavailableOrigin(uid, flight);
            return;
        }

        var eyeRotation = _eye.CurrentEye.Rotation;
        var travel = progress * progress * (3f - 2f * progress);
        var hop = 0.30f * MathF.Sin(progress * MathF.PI);
        var worldOffset = delta * (1f - travel) + (-eyeRotation).RotateVec(Vector2.UnitY * hop);

        var spriteAngle = sprite.NoRotation ? -eyeRotation : _transform.GetWorldRotation(xform);
        if (!sprite.NoRotation && sprite.SnapCardinals)
            spriteAngle -= (spriteAngle + eyeRotation).RoundToCardinalAngle();

        var offset = (-spriteAngle).RotateVec(worldOffset);
        flight.BaseOffset = GetBaseOffset(flight);
        flight.AppliedOffset = offset;
        _sprites.SetOffset((uid, sprite), flight.BaseOffset + offset);
        flight.HasAppliedOffset = true;
    }

    private void HandleUnavailableOrigin(EntityUid uid, FlightVisual flight)
    {
        if (!flight.HasAppliedOffset)
            return;

        RestoreFlight(uid, flight);
        flight.AppliedOffset = Vector2.Zero;
        flight.OriginUnavailable = true;
    }

    private static Vector2 GetBaseOffset(FlightVisual flight)
    {
        var previous = flight.BaseOffset + flight.AppliedOffset;
        return flight.Sprite.Offset == previous
            ? flight.BaseOffset
            : flight.Sprite.Offset - flight.AppliedOffset;
    }

    private void RestoreFlight(EntityUid uid, FlightVisual flight)
    {
        if (!flight.Sprite.Deleted && !TerminatingOrDeleted(uid) &&
            TryComp<SpriteComponent>(uid, out var sprite) && ReferenceEquals(sprite, flight.Sprite))
        {
            flight.BaseOffset = GetBaseOffset(flight);
            _sprites.SetOffset((uid, sprite), flight.BaseOffset);
        }
    }

    private void RemoveFlight(EntityUid uid)
    {
        if (_flights.Remove(uid, out var flight))
            RestoreFlight(uid, flight);
    }

    private void RemoveShader(EntityUid uid)
    {
        if (_active.Remove(uid, out var effect))
            _sprites.RemovePostShader(effect.Sprite, Pass);
    }

    private void RemoveEffect(EntityUid uid)
    {
        RemoveShader(uid);
        RemoveFlight(uid);
    }

    private static float GetProgress(TimeSpan remaining, TimeSpan duration)
        => duration <= TimeSpan.Zero ? 1f : (float) Math.Clamp(1d - remaining / duration, 0d, 1d);
}
