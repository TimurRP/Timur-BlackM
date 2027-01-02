using System.Numerics;
using Content.Shared._BlackM.Vehicles.Helicopter;
using DrawDepthTag = Content.Shared.DrawDepth.DrawDepth;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private BMHelicopterSystem _heli = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private const float RotorRadius = 4.5f;

    internal const float RotorSpriteBelow = 0.05f;

    internal readonly List<BMHelicopterFx> Effects = new();

    private BMHelicopterGroundOverlay _groundOverlay = default!;
    private BMHelicopterAirOverlay _airOverlay = default!;

    private const float CrewHighAlpha = 0.6f;

    private const float UnderAlpha = 0.35f;

    private const float AirborneAlpha = 0.9f;

    private const float RotorTilt = 0.035f;
    private const float RotorTiltMax = 0.3f;

    private static readonly BMHelicopterVisualLayers[] Lifted =
    {
        BMHelicopterVisualLayers.Body,
        BMHelicopterVisualLayers.TailRotor,
        BMHelicopterVisualLayers.NavLeft,
        BMHelicopterVisualLayers.NavRight,
        BMHelicopterVisualLayers.Beacon,
        BMHelicopterVisualLayers.Strobe,
    };

    private static readonly BMHelicopterVisualLayers[] RotorLayers =
    {
        BMHelicopterVisualLayers.RotorBlur,
        BMHelicopterVisualLayers.Rotor,
    };

    private readonly Dictionary<EntityUid, HeliVisualState> _states = new();
    private readonly List<EntityUid> _stale = new();

    private sealed class HeliVisualState
    {
        public int BaseDepth;
        public float RotorAngle;
        public float ShadowAngle;
        public float Bob;
        public EntityUid? Shadow;
        public float Alpha = 1f;
        public float Under;
        public float Blink;
        public Vector2 LastPos;
        public bool HasLastPos;
        public Vector2 Velocity;
    }

    public override void Initialize()
    {
        base.Initialize();

        _groundOverlay = new BMHelicopterGroundOverlay(this);
        _airOverlay = new BMHelicopterAirOverlay(this);
        _overlays.AddOverlay(_groundOverlay);
        _overlays.AddOverlay(_airOverlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_groundOverlay);
        _overlays.RemoveOverlay(_airOverlay);
        Effects.Clear();

        foreach (var state in _states.Values)
        {
            DeleteShadow(state);
        }

        _states.Clear();
    }

    private void DeleteShadow(HeliVisualState state)
    {
        if (state.Shadow is { } shadow && !TerminatingOrDeleted(shadow))
            QueueDel(shadow);

        state.Shadow = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _stale.Clear();
        foreach (var (uid, state) in _states)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<SpriteComponent>(uid) || !HasComp<BMHelicopterComponent>(uid))
            {
                DeleteShadow(state);
                _stale.Add(uid);
            }
        }

        foreach (var uid in _stale)
        {
            _states.Remove(uid);
        }

        Effects.Clear();
        var now = _timing.CurTime;
        var eyeRotation = _eye.CurrentEye.Rotation;

        var query = EntityQueryEnumerator<BMHelicopterComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var heli, out var sprite, out var xform))
        {
            if (!_states.TryGetValue(uid, out var state))
            {
                state = new HeliVisualState { BaseDepth = sprite.DrawDepth };
                _states[uid] = state;
            }

            Entity<SpriteComponent?> ent = (uid, sprite);
            var rotor = SharedBMHelicopterSystem.GetRotor(heli, now);
            var altitude = SharedBMHelicopterSystem.GetLift(heli, now);
            var highness = SharedBMHelicopterSystem.GetHighness(heli, now);

            state.RotorAngle = (state.RotorAngle + rotor * heli.RotorSpeed * frameTime) % MathF.Tau;
            var strobe = 1f - 0.95f * Smooth(0.25f, 0.85f, rotor);
            state.ShadowAngle = (state.ShadowAngle + rotor * heli.RotorSpeed * strobe * frameTime) % MathF.Tau;
            state.Bob = (state.Bob + frameTime * 2.1f) % MathF.Tau;

            var (worldPos, worldRot) = _transform.GetWorldPositionRotation(xform);
            var height = altitude * heli.LiftHeight + MathF.Sin(state.Bob) * 0.035f * altitude;
            var lift = (-worldRot).RotateVec((-eyeRotation).RotateVec(new Vector2(0f, height)));
            var scale = new Vector2(1f + heli.LiftScale * altitude);

            foreach (var key in Lifted)
            {
                if (!_sprite.LayerMapTryGet(ent, key, out var layer, false))
                    continue;

                _sprite.LayerSetOffset(ent, layer, lift);
                _sprite.LayerSetScale(ent, layer, scale);
            }

            if (state.HasLastPos && frameTime > 0f)
            {
                var raw = (worldPos - state.LastPos) / frameTime;
                if (raw.LengthSquared() > 400f)
                    raw = Vector2.Zero;
                var k = Math.Clamp(frameTime * 3f, 0f, 1f);
                state.Velocity += (raw - state.Velocity) * k;
            }

            state.LastPos = worldPos;
            state.HasLastPos = true;

            var tiltWorld = state.Velocity * RotorTilt * altitude;
            if (tiltWorld.Length() > RotorTiltMax)
                tiltWorld = tiltWorld.Normalized() * RotorTiltMax;
            var tilt = (-worldRot).RotateVec(tiltWorld);
            var rotorOffset = heli.RotorOffset * scale + lift + tilt;

            foreach (var key in RotorLayers)
            {
                if (!_sprite.LayerMapTryGet(ent, key, out var layer, false))
                    continue;

                _sprite.LayerSetOffset(ent, layer, rotorOffset);
                _sprite.LayerSetScale(ent, layer, scale);
            }

            UpdateLights(ent, state, rotor, frameTime);

            var blur = Smooth(0.25f, 0.85f, rotor);
            var spriteRotor = 1f - Smooth(RotorSpriteBelow, RotorSpriteBelow + 0.1f, rotor);
            if (_sprite.LayerMapTryGet(ent, BMHelicopterVisualLayers.Rotor, out var rotorLayer, false))
            {
                _sprite.LayerSetVisible(ent, rotorLayer, spriteRotor > 0.01f);
                _sprite.LayerSetRotation(ent, rotorLayer, new Angle(state.RotorAngle));
                _sprite.LayerSetColor(ent, rotorLayer, Color.White.WithAlpha(spriteRotor));
            }

            if (_sprite.LayerMapTryGet(ent, BMHelicopterVisualLayers.RotorBlur, out var blurLayer, false))
                _sprite.LayerSetVisible(ent, blurLayer, false);

            UpdateAlpha(ent, state, uid, highness, altitude, worldPos, xform.MapID, frameTime);

            var depth = altitude > 0.2f ? (int) DrawDepthTag.Overdoors : state.BaseDepth;
            if (sprite.DrawDepth != depth)
                _sprite.SetDrawDepth(ent, depth);

            UpdateShadow(state, heli, xform, worldPos, worldRot, altitude, highness, blur, rotor, frameTime);

            var shadowScale = ShadowScale(altitude, highness);
            var groundPos = worldPos + heli.ShadowDrift * altitude;
            Effects.Add(new BMHelicopterFx
            {
                Uid = uid,
                Map = xform.MapID,
                Rotor = worldPos + worldRot.RotateVec(rotorOffset),
                RotorGround = groundPos + worldRot.RotateVec(heli.RotorOffset * shadowScale),
                Rotation = worldRot,
                Radius = RotorRadius * scale.X,
                ShadowRadius = RotorRadius * shadowScale,
                BladeAngle = state.RotorAngle,
                ShadowAngle = state.ShadowAngle,
                Spin = rotor,
                Blur = blur,
                Alpha = state.Alpha,
                Lift = altitude,
                Highness = highness,
            });
        }
    }

    private void UpdateLights(Entity<SpriteComponent?> ent, HeliVisualState state, float rotor, float frameTime)
    {
        var running = rotor > 0.05f;
        state.Blink = (state.Blink + frameTime) % 2f;

        SetVisible(ent, BMHelicopterVisualLayers.NavLeft, running);
        SetVisible(ent, BMHelicopterVisualLayers.NavRight, running);

        var beacon = running && state.Blink % 1f < 0.18f;
        var strobe = running && (state.Blink is > 0.5f and < 0.56f or > 0.68f and < 0.74f);
        SetVisible(ent, BMHelicopterVisualLayers.Beacon, beacon);
        SetVisible(ent, BMHelicopterVisualLayers.Strobe, strobe);

        if (_sprite.LayerMapTryGet(ent, BMHelicopterVisualLayers.TailRotor, out var tail, false))
        {
            var visible = rotor > 0.3f;
            _sprite.LayerSetVisible(ent, tail, visible);
            if (visible)
            {
                var flicker = 0.55f + 0.35f * MathF.Sin(state.Blink * MathF.Tau * 7f);
                _sprite.LayerSetColor(ent, tail, Color.White.WithAlpha(Math.Clamp(flicker * rotor, 0f, 1f)));
            }
        }
    }

    private void SetVisible(Entity<SpriteComponent?> ent, BMHelicopterVisualLayers key, bool visible)
    {
        if (_sprite.LayerMapTryGet(ent, key, out var layer, false))
            _sprite.LayerSetVisible(ent, layer, visible);
    }

    private void UpdateAlpha(Entity<SpriteComponent?> ent, HeliVisualState state, EntityUid uid, float highness,
        float altitude, Vector2 heliPos, MapId map, float frameTime)
    {
        var crew = _heli.IsLocalCrew(uid);

        var under = 0f;
        if (!crew && altitude > 0.2f && _player.LocalEntity is { } local && TryComp(local, out TransformComponent? localXform)
            && localXform.MapID == map)
        {
            var dist = (_transform.GetWorldPosition(localXform) - heliPos).Length();
            under = 1f - Smooth(2.5f, 4.5f, dist);
        }

        state.Under += (under - state.Under) * Math.Clamp(frameTime * 4f, 0f, 1f);

        var target = crew
            ? 1f - (1f - CrewHighAlpha) * highness
            : 1f - highness;
        target *= 1f - (1f - AirborneAlpha) * Math.Clamp(altitude, 0f, 1f);
        target *= 1f - (1f - UnderAlpha) * state.Under;
        target = Math.Clamp(target, 0f, 1f);

        if (MathF.Abs(state.Alpha - target) < 0.005f && MathF.Abs(ent.Comp!.Color.A - target) < 0.005f)
            return;

        state.Alpha = target;
        _sprite.SetColor(ent, ent.Comp!.Color.WithAlpha(target));
    }

    private void UpdateShadow(HeliVisualState state, BMHelicopterComponent heli, TransformComponent xform, Vector2 pos, Angle rot, float altitude, float highness, float blur, float rotor, float frameTime)
    {
        if (xform.MapUid is not { } map)
        {
            DeleteShadow(state);
            return;
        }

        if (state.Shadow is not { } shadow || TerminatingOrDeleted(shadow) || Transform(shadow).MapUid != map)
        {
            DeleteShadow(state);
            shadow = Spawn(heli.ShadowPrototype, new MapCoordinates(pos, xform.MapID));
            state.Shadow = shadow;
        }

        _transform.SetWorldPositionRotation(shadow, pos + heli.ShadowDrift * altitude, rot);

        if (!TryComp<SpriteComponent>(shadow, out var sprite))
            return;

        Entity<SpriteComponent?> ent = (shadow, sprite);
        var fade = 1f - highness;
        _sprite.SetScale(ent, new Vector2(ShadowScale(altitude, highness)));

        SetLayer(ent, BMHelicopterShadowLayers.Hull, (1f - 0.65f * altitude) * fade);
        SetLayer(ent, BMHelicopterShadowLayers.HullSoft, (0.25f + 0.55f * altitude) * fade);
        SetLayer(ent, BMHelicopterShadowLayers.Rotor, (1f - Smooth(RotorSpriteBelow, RotorSpriteBelow + 0.1f, rotor)) * fade);
        SetLayer(ent, BMHelicopterShadowLayers.RotorBlur, 0f);

        if (_sprite.LayerMapTryGet(ent, BMHelicopterShadowLayers.Rotor, out var rotorLayer, false))
            _sprite.LayerSetRotation(ent, rotorLayer, new Angle(state.RotorAngle));
    }

    private void SetLayer(Entity<SpriteComponent?> ent, BMHelicopterShadowLayers key, float alpha)
    {
        if (!_sprite.LayerMapTryGet(ent, key, out var layer, false))
            return;

        alpha = Math.Clamp(alpha, 0f, 1f);
        _sprite.LayerSetVisible(ent, layer, alpha > 0.01f);
        _sprite.LayerSetColor(ent, layer, Color.White.WithAlpha(alpha));
    }

    private static float ShadowScale(float altitude, float highness)
    {
        return 1f - 0.12f * altitude + 0.25f * highness;
    }

    internal static float Smooth(float from, float to, float value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
