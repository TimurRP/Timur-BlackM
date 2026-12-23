using System.Numerics;
using Content.Shared._BlackM.BlackOps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.BlackOps;

public sealed partial class PhaseMotionVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private PhaseFeedbackSystem _feedback = default!;

    private const string EchoPass = "phase-echo";
    private static readonly ProtoId<PhaseMotionStylePrototype> StyleId = "TacticalManeuvers";
    private static readonly ProtoId<ShaderPrototype> EchoId = "PhaseEcho";

    private sealed class PhaseMotionOverlay(PhaseMotionVisualSystem system) : Overlay
    {
        private readonly Vector2[] _vertices = new Vector2[4];

        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

        protected override bool BeforeDraw(in OverlayDrawArgs args) => system._traces.Count > 0;

        protected override void Draw(in OverlayDrawArgs args)
        {
            var handle = args.WorldHandle;
            var s = system.Style;
            var now = system._timing.CurTime;
            foreach (var trace in system._traces)
            {
                if (!system.TryComp(trace.At.EntityId, out TransformComponent? xf) || xf.MapID != args.MapId)
                    continue;
                var position = Vector2.Transform(trace.At.Position, system._xform.GetWorldMatrix(trace.At.EntityId));
                var normal = new Vector2(-trace.Direction.Y, trace.Direction.X);
                var progress = Phase(Seconds(now - trace.Born), s.TraceTime);
                var center = position + normal * s.TraceClearance + trace.Direction * ((progress - 0.5f) * s.TraceLength);
                var length = trace.Direction * s.TraceLength * 0.5f;
                Strip(handle, center - length, center + length, s.TraceWidth, 0f,
                    s.TraceColor.WithAlpha(s.TraceColor.A * (1f - progress)));
            }
        }

        private void Strip(DrawingHandleWorld handle, Vector2 a, Vector2 b, float aWidth, float bWidth, Color color)
        {
            var d = b - a;
            if (d.LengthSquared() <= 0f)
                return;
            var normal = Vector2.Normalize(new Vector2(-d.Y, d.X)) * 0.5f;
            _vertices[0] = a + normal * aWidth;
            _vertices[1] = a - normal * aWidth;
            _vertices[2] = b + normal * bWidth;
            _vertices[3] = b - normal * bWidth;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _vertices, color);
        }
    }

    private sealed class Shade
    {
        public EntityUid Uid;
        public ShaderInstance Shader = default!;
        public Vector2 Follow;
    }

    private sealed class Echo
    {
        public Shade Shade = default!;
        public EntityUid Source;
        public TimeSpan Born;
        public float Lifetime;
        public bool Disintegrate;
        public bool PixelsSpawned;
        public TimeSpan? Pull;
        public Vector2 PullFrom;
        public float PullAlpha;
    }

    private sealed class Dodge
    {
        public TimeSpan Started;
        public TimeSpan Motion;
        public TimeSpan Refresh;
        public Angle Facing;
        public EntityUid Parent;
        public readonly List<Shade> Shades = new();
    }

    private sealed class Dash
    {
        public EntityCoordinates Previous;
        public TimeSpan Born;
        public TimeSpan PreviousTime;
        public TimeSpan Next;
        public TimeSpan? Stop;
        public Vector2 Direction;
        public float Stretch;
        public bool Active;
        public bool Moved;
    }

    private readonly record struct Trace(EntityCoordinates At, Vector2 Direction, TimeSpan Born);
    private readonly record struct Avoid(Vector2 Direction, TimeSpan Born);
    private readonly record struct MatrixPatch(SpriteComponent Sprite, Matrix3x2 Before, Matrix3x2 After);

    private readonly Dictionary<EntityUid, Dodge> _dodges = new();
    private readonly Dictionary<EntityUid, Dash> _dashes = new();
    private readonly Dictionary<EntityUid, Avoid> _avoids = new();
    private readonly List<Echo> _echoes = new();
    private readonly List<Trace> _traces = new();
    private readonly List<MatrixPatch> _patches = new();
    private readonly List<EntityUid> _stale = new();
    private readonly HashSet<EntityUid> _seen = new();

    private PhaseMotionStylePrototype Style => _prototypes.Index(StyleId);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<TacticalDodgeAvoidedEvent>(OnAvoid);
        SubscribeLocalEvent<TacticalDashCueLocalEvent>(OnDashCue);
        _overlays.AddOverlay(new PhaseMotionOverlay(this));
    }

    private void OnAvoid(TacticalDodgeAvoidedEvent ev)
    {
        _feedback.OnDodgeAvoided(ev);
        var uid = GetEntity(ev.Performer);
        if (!TryComp<SpriteComponent>(uid, out var sprite) || !TryComp(uid, out TransformComponent? xf) || !CanShow(uid, sprite, xf))
            return;

        var now = _timing.CurTime;
        var direction = SafeUnit(ev.Direction, _xform.GetWorldRotation(xf).GetDir().ToVec());
        var s = Style;
        _avoids[uid] = new Avoid(direction, now);
        var shade = MakeShade(uid, sprite, xf.Coordinates, xf.LocalRotation, s);
        _echoes.Add(new Echo { Source = uid, Shade = shade, Born = now, Lifetime = s.AvoidCopyLife, Disintegrate = true });
        if (ev.Projectile)
            _traces.Add(new Trace(xf.Coordinates, direction, now));
    }

    private void OnDashCue(TacticalDashCueLocalEvent ev)
    {
        var uid = GetEntity(ev.Performer);
        if (!TryComp(uid, out TransformComponent? xf) || !TryComp<SpriteComponent>(uid, out var sprite) || !CanShow(uid, sprite, xf))
            return;

        var now = _timing.CurTime;
        if (ev.Stopping)
        {
            if (_dashes.TryGetValue(uid, out var active))
            {
                if (ev.Direction.LengthSquared() > 0f)
                    active.Direction = Vector2.Normalize(ev.Direction);
                StopDash(uid, active, now, Style);
            }
            return;
        }

        if (!_dashes.TryGetValue(uid, out var old) || old.Stop != null)
            _dashes[uid] = BeginDash(xf, now);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        RestorePoses();
        var now = _timing.CurTime;
        var s = Style;
        _seen.Clear();

        var dodges = EntityQueryEnumerator<TacticalDodgeActiveComponent, SpriteComponent, TransformComponent>();
        while (dodges.MoveNext(out var uid, out var ability, out var sprite, out var xf))
        {
            if (ability.EndTime <= now || !CanShow(uid, sprite, xf))
                continue;
            _seen.Add(uid);
            if (!_dodges.TryGetValue(uid, out var state) || state.Started != ability.StartTime || state.Parent != xf.ParentUid)
            {
                if (state != null)
                    EndDodge(state);
                var complete = TimeSpan.FromSeconds(s.DodgeStepIn + s.DodgeStepOut);
                state = new Dodge { Started = ability.StartTime, Motion = now - ability.StartTime < complete ? now : ability.StartTime,
                    Facing = _xform.GetWorldRotation(xf), Parent = xf.ParentUid, Refresh = now + Sec(s.DodgeRefresh) };
                for (var i = 0; i < s.DodgeCopies; i++)
                    state.Shades.Add(MakeShade(uid, sprite, xf.Coordinates, xf.LocalRotation, s));
                _dodges[uid] = state;
            }
            DrawDodge(uid, sprite, xf, state, now, frameTime, s);
        }
        _stale.Clear();
        foreach (var (uid, dodge) in _dodges)
        {
            if (_seen.Contains(uid))
                continue;
            EndDodge(dodge);
            _stale.Add(uid);
        }
        foreach (var uid in _stale)
            _dodges.Remove(uid);

        _seen.Clear();
        var dashes = EntityQueryEnumerator<DashActiveComponent, SpriteComponent, TransformComponent>();
        while (dashes.MoveNext(out var uid, out var ability, out var sprite, out var xf))
        {
            if (ability.EndsAt <= now || !CanShow(uid, sprite, xf))
                continue;
            _seen.Add(uid);
            if (!_dashes.TryGetValue(uid, out var state))
                _dashes[uid] = state = BeginDash(xf, now);
            state.Active = true;
            if (state.Stop == null)
                Fly(uid, state, sprite, xf, now, frameTime, s);
        }

        _stale.Clear();
        foreach (var (uid, state) in _dashes)
        {
            if (!TryComp(uid, out TransformComponent? xf) || !TryComp<SpriteComponent>(uid, out var sprite) || !CanShow(uid, sprite, xf))
            {
                _stale.Add(uid);
                continue;
            }
            if (!_seen.Contains(uid) && (state.Active || Seconds(now - state.Born) > s.StartTime))
                StopDash(uid, state, now, s);
            if (state.Stop is not { } stop)
                continue;
            var age = Seconds(now - stop);
            if (age < s.StopTime && state.Moved)
            {
                var t = Phase(age, s.StopTime);
                var slide = MathF.Sin(MathF.PI * t) * (1f - t);
                PushPose(sprite, Matrix3x2.CreateTranslation(ToScreen(state.Direction) * (slide * s.StopSlide)));
            }
            if (age >= s.StopTime && !_seen.Contains(uid))
                _stale.Add(uid);
        }
        foreach (var uid in _stale)
            _dashes.Remove(uid);

        _stale.Clear();
        foreach (var (uid, hit) in _avoids)
        {
            var age = Seconds(now - hit.Born);
            var power = Pulse(age, s.AvoidAttack, s.AvoidRecovery);
            if (age >= s.AvoidAttack + s.AvoidRecovery || !TryComp<SpriteComponent>(uid, out var sprite))
            {
                _stale.Add(uid);
                continue;
            }

            var dir = ToScreen(hit.Direction);
            var lean = -MathF.CopySign(1f, dir.X) * power * s.AvoidLean * MathF.PI / 180f;
            var shape = Matrix3x2.CreateRotation(lean);
            shape.Translation = dir * (s.AvoidShift * power);
            PushPose(sprite, shape);
        }
        foreach (var uid in _stale)
            _avoids.Remove(uid);
        UpdateEchoes(now, s);
        _traces.RemoveAll(t => Seconds(now - t.Born) >= s.TraceTime);
    }

    private void DrawDodge(EntityUid uid, SpriteComponent sprite, TransformComponent xf, Dodge dodge, TimeSpan now, float dt, PhaseMotionStylePrototype s)
    {
        var age = Seconds(now - dodge.Motion);
        var side = ToScreen(dodge.Facing.RotateVec(Vector2.UnitX));
        var step = side * (s.DodgeStep * Pulse(age, s.DodgeStepIn, s.DodgeStepOut));
        var refresh = now >= dodge.Refresh;
        if (refresh)
            dodge.Refresh = now + Sec(s.DodgeRefresh);
        for (var i = 0; i < dodge.Shades.Count; i++)
        {
            var shade = dodge.Shades[i];
            if (!TryComp<SpriteComponent>(shade.Uid, out var shadow))
                continue;
            if (refresh)
            {
                CopyLayers(uid, sprite, shade, s);
                _xform.SetLocalRotationNoLerp(shade.Uid, xf.LocalRotation);
            }

            var index = i + 1f;
            var target = xf.LocalPosition;
            shade.Follow = Vector2.DistanceSquared(shade.Follow, target) > s.EchoBreakDistance * s.EchoBreakDistance ? target :
                Vector2.Lerp(shade.Follow, target, Response(dt, s.DodgeFollowTime * index));
            _xform.SetLocalPositionNoLerp(shade.Uid, shade.Follow);
            var sign = i % 2 == 0 ? -1f : 1f;
            var phase = Seconds(now - dodge.Started) * MathF.Tau * s.DodgeJitterHz + i * MathF.PI;
            var jitter = new Vector2(MathF.Sin(phase), MathF.Sin(phase + index)) * s.DodgeJitterDistance;
            var offset = side * (sign * s.DodgeGhostSpread) + jitter + step / (index + 1f);
            _sprites.SetOffset((shade.Uid, shadow), sprite.Offset + offset);
            shade.Shader.SetParameter("fade", s.DodgeGhostAlpha / index);
        }
        PushPose(sprite, Matrix3x2.CreateTranslation(step));
    }

    private static Dash BeginDash(TransformComponent xf, TimeSpan now) => new()
    {
        Born = now, PreviousTime = now, Previous = xf.Coordinates, Next = now,
    };

    private void Fly(EntityUid uid, Dash dash, SpriteComponent sprite, TransformComponent xf, TimeSpan now, float dt, PhaseMotionStylePrototype s)
    {
        var current = xf.Coordinates;
        var previous = dash.Previous;
        var oldTime = dash.PreviousTime;
        var elapsed = Seconds(now - oldTime);
        var delta = current.Position - previous.Position;
        var distance = delta.Length();
        dash.Previous = current;
        dash.PreviousTime = now;
        var broken = current.EntityId != previous.EntityId || distance > s.EchoBreakDistance || elapsed > s.EchoLifetime;
        if (broken)
        {
            dash.Next = now;
            dash.Stretch = 0f;
            return;
        }

        if (distance > 0f)
        {
            dash.Moved = true;
            dash.Direction = _xform.GetWorldRotation(current.EntityId).RotateVec(delta / distance);
        }
        var speed = elapsed > 0f ? distance / elapsed : 0f;
        dash.Stretch += (Math.Clamp(speed / Math.Max(s.SpeedForFullStretch, float.Epsilon), 0f, 1f) - dash.Stretch) * Response(dt, s.PoseResponse);
        var axis = SafeUnit(ToScreen(dash.Direction), Vector2.UnitX);
        var launch = MathF.Sin(MathF.PI * Phase(Seconds(now - dash.Born), s.StartTime));
        var shape = Along(axis, 1f + (s.FlightStretch - 1f) * dash.Stretch, 1f + (s.FlightSqueeze - 1f) * dash.Stretch);
        shape *= Matrix3x2.CreateScale(Vector2.Lerp(Vector2.One, s.StartScale, launch));
        shape.Translation = new Vector2(0f, -launch * s.StartDrop);
        PushPose(sprite, shape);

        if (distance <= 0f)
        {
            dash.Next = now;
            return;
        }
        if (s.EchoCount <= 0 || s.EchoLifetime <= 0f)
            return;
        var interval = Sec(s.EchoLifetime / s.EchoCount);
        if (interval <= TimeSpan.Zero)
            return;
        if (dash.Next < oldTime)
            dash.Next = oldTime;
        for (var i = 0; i < s.EchoCount && dash.Next <= now; i++, dash.Next += interval)
        {
            var fraction = elapsed <= 0f ? 1f : Math.Clamp(Seconds(dash.Next - oldTime) / elapsed, 0f, 1f);
            var point = Vector2.Lerp(previous.Position, current.Position, fraction);
            if (Vector2.DistanceSquared(point, current.Position) > s.EchoBreakDistance * s.EchoBreakDistance)
                continue;
            if (_echoes.FindLast(e => e.Source == uid && !e.Disintegrate && e.Pull == null) is {} last &&
                TryComp(last.Shade.Uid, out TransformComponent? lastXf) && lastXf.ParentUid == current.EntityId &&
                Vector2.DistanceSquared(lastXf.LocalPosition, point) < s.EchoMinDistance * s.EchoMinDistance)
                continue;
            TrimEchoes(uid, s.EchoCount);
            var shade = MakeShade(uid, sprite, current.WithPosition(point), xf.LocalRotation, s);
            _echoes.Add(new Echo { Source = uid, Shade = shade, Born = dash.Next, Lifetime = s.EchoLifetime });
        }
    }

    private void TrimEchoes(EntityUid owner, int cap)
    {
        var oldest = -1;
        var count = 0;
        for (var i = 0; i < _echoes.Count; i++)
        {
            var echo = _echoes[i];
            if (echo.Source != owner || echo.Disintegrate)
                continue;
            if (oldest < 0)
                oldest = i;
            count++;
        }
        if (count >= cap && oldest >= 0)
        {
            Destroy(_echoes[oldest].Shade);
            _echoes.RemoveAt(oldest);
        }
    }

    private void StopDash(EntityUid uid, Dash dash, TimeSpan now, PhaseMotionStylePrototype s)
    {
        if (dash.Stop != null)
            return;
        dash.Stop = now;
        foreach (var echo in _echoes)
        {
            if (echo.Source != uid || echo.Disintegrate || !TryComp(echo.Shade.Uid, out TransformComponent? xf))
                continue;
            echo.Pull = now;
            echo.PullFrom = xf.LocalPosition;
            echo.PullAlpha = Alpha(Phase(Seconds(now - echo.Born), echo.Lifetime), s);
        }
    }

    private void UpdateEchoes(TimeSpan now, PhaseMotionStylePrototype s)
    {
        for (var i = _echoes.Count - 1; i >= 0; i--)
        {
            var echo = _echoes[i];
            var age = Phase(Seconds(now - echo.Born), echo.Lifetime);
            var alpha = Alpha(age, s);
            if (echo.Pull is { } start && TryComp(echo.Source, out TransformComponent? target) &&
                TryComp(echo.Shade.Uid, out TransformComponent? xf) && target.ParentUid == xf.ParentUid)
            {
                var t = Phase(Seconds(now - start), s.PullTime);
                _xform.SetLocalPositionNoLerp(echo.Shade.Uid, Vector2.Lerp(echo.PullFrom, target.LocalPosition, Smooth(t)));
                age = t;
                alpha = echo.PullAlpha * (1f - t);
            }
            if (age >= 1f || !Exists(echo.Shade.Uid))
            {
                Destroy(echo.Shade);
                _echoes.RemoveAt(i);
                continue;
            }

            if (echo.Disintegrate)
            {
                if (age >= s.DiffuseFrom && !echo.PixelsSpawned)
                {
                    echo.PixelsSpawned = true;
                    Spawn(s.PixelEffect, Transform(echo.Shade.Uid).Coordinates);
                }
                echo.Shade.Shader.SetParameter("dissolve", Smooth(age));
            }
            echo.Shade.Shader.SetParameter("fade", alpha);
        }
    }

    private Shade MakeShade(EntityUid source, SpriteComponent sprite, EntityCoordinates at, Angle rotation, PhaseMotionStylePrototype s)
    {
        var shade = new Shade
        {
            Uid = Spawn("ClientsideClone", at),
            Shader = _prototypes.Index(EchoId).InstanceUnique(),
            Follow = at.Position,
        };
        CopyLayers(source, sprite, shade, s);
        _xform.SetLocalRotationNoLerp(shade.Uid, rotation);
        return shade;
    }

    private void CopyLayers(EntityUid uid, SpriteComponent source, Shade shade, PhaseMotionStylePrototype s)
    {
        var copy = shade.Uid;
        var sprite = Comp<SpriteComponent>(copy);
        _sprites.RemovePostShader(sprite, EchoPass);
        _sprites.CopySprite((uid, source), (copy, sprite));
        foreach (var pass in _sprites.GetPostShaders(sprite))
        {
            if (pass.Shader.Mutable)
                pass.Shader.Dispose();
        }
        _sprites.ClearPostShaders(sprite);
        _sprites.SetDrawDepth((copy, sprite), source.DrawDepth + s.EchoDepthOffset);
        var index = 0;
        foreach (var _ in sprite.AllLayers)
            _sprites.LayerSetAutoAnimated((copy, sprite), index++, false);
        sprite.LocalMatrix = source.LocalMatrix;
        _sprites.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(EchoPass, shade.Shader));
    }

    private void EndDodge(Dodge dodge)
    {
        foreach (var shade in dodge.Shades)
            Destroy(shade);
    }

    private void Destroy(Shade shade)
    {
        if (TryComp<SpriteComponent>(shade.Uid, out var sprite))
        {
            _sprites.SetVisible((shade.Uid, sprite), false);
            _sprites.RemovePostShader(sprite, EchoPass);
            QueueDel(shade.Uid);
        }
        shade.Shader.Dispose();
    }

    private void PushPose(SpriteComponent sprite, Matrix3x2 shape)
    {
        if (shape == Matrix3x2.Identity)
            return;
        var basis = sprite.LocalMatrix;
        var drawn = basis * shape;
        drawn.Translation = basis.Translation + shape.Translation;
        _patches.Add(new MatrixPatch(sprite, basis, drawn));
        sprite.LocalMatrix = drawn;
    }

    private void RestorePoses()
    {
        for (var i = _patches.Count - 1; i >= 0; i--)
        {
            var patch = _patches[i];
            if (patch.Sprite.LocalMatrix == patch.After)
                patch.Sprite.LocalMatrix = patch.Before;
        }
        _patches.Clear();
    }

    private static Matrix3x2 Along(Vector2 unit, float along, float across)
    {
        var d = along - across;
        var cross = d * unit.X * unit.Y;
        return new Matrix3x2(across + d * unit.X * unit.X, cross, cross, across + d * unit.Y * unit.Y, 0f, 0f);
    }

    private Vector2 ToScreen(Vector2 world) => _eye.CurrentEye.Rotation.RotateVec(world);
    private static Vector2 SafeUnit(Vector2 v, Vector2 fallback) => v.LengthSquared() > 0f ? Vector2.Normalize(v) : fallback;
    private static TimeSpan Sec(float t) => TimeSpan.FromSeconds(t);
    private static float Seconds(TimeSpan t) => (float)t.TotalSeconds;
    private static float Phase(float t, float duration) => duration <= 0f ? 1f : Math.Clamp(t / duration, 0f, 1f);
    private static float Smooth(float t) => t * t * (3f - 2f * t);
    private static float Response(float dt, float duration) => duration <= 0f ? 1f : 1f - MathF.Exp(-dt / duration);
    private static float Alpha(float age, PhaseMotionStylePrototype s) => MathF.Pow(1f - age, s.EchoFadeExponent);
    private static float Pulse(float age, float enter, float exit) => age < enter ? Smooth(Phase(age, enter)) : 1f - Smooth(Phase(age - enter, exit));

    private bool CanShow(EntityUid uid, SpriteComponent sprite, TransformComponent xf) =>
        sprite.Visible && xf.ParentUid.IsValid() && xf.MapID == _eye.CurrentEye.Position.MapId && !_containers.IsEntityOrParentInContainer(uid);

    public override void Shutdown()
    {
        RestorePoses();
        foreach (var dodge in _dodges.Values)
            EndDodge(dodge);
        foreach (var echo in _echoes)
            Destroy(echo.Shade);
        _dashes.Clear();
        _dodges.Clear();
        _echoes.Clear();
        _traces.Clear();
        _avoids.Clear();
        _overlays.RemoveOverlay<PhaseMotionOverlay>();
        base.Shutdown();
    }
}
