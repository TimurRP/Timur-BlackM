using System.Numerics;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.Shot;
using Content.Shared.Damage.Components;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Reflect;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Client._BlackM.Shot;

public sealed partial class ShotSystem : EntitySystem, IShotWorld
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private const float ProjectileTickPositionWeight = 0.4f;
    private const float MuzzleOffset = 0.45f;

    private const float MaxMuzzleDistance = 6f;

    private readonly Dictionary<EntityUid, ShotState> _states = new();
    private readonly HashSet<EntityUid> _smokingWeapons = new();
    private ShotOverlay _overlay = default!;
    private EntityQuery<OccluderComponent> _occluders;
    private EntityQuery<ProjectileComponent> _projectiles;
    private EntityQuery<ReflectiveComponent> _reflective;
    private EntityQuery<StaminaDamageOnCollideComponent> _staminaOnCollide;

    private static readonly string[] PhysicalDamage = { "Blunt", "Piercing", "Slash" };
    private static readonly string[] EnergyDamage = { "Heat", "Shock", "Radiation", "Cold" };

    private readonly Dictionary<(MapId, Vector2i), bool> _visCache = new();
    private float _visTimer;

    private bool _enabled = true;
    private bool _muzzleSmoke = true;

    public override void Initialize()
    {
        base.Initialize();
        _occluders = GetEntityQuery<OccluderComponent>();
        _projectiles = GetEntityQuery<ProjectileComponent>();
        _reflective = GetEntityQuery<ReflectiveComponent>();
        _staminaOnCollide = GetEntityQuery<StaminaDamageOnCollideComponent>();
        _overlay = new ShotOverlay(_cache, _states, this);
        SubscribeLocalEvent<ShotComponent, ComponentShutdown>(OnShutdown);

        Subs.CVar(_cfg, BlackMCVars.ShotEffectsEnabled, OnEnabledChanged, invokeImmediately: true);
        Subs.CVar(_cfg, BlackMCVars.ShotTrailsEnabled, OnMuzzleSmokeChanged, invokeImmediately: true);
    }

    private void OnEnabledChanged(bool value)
    {
        _enabled = value;

        if (value)
        {
            if (!_overlays.HasOverlay<ShotOverlay>())
                _overlays.AddOverlay(_overlay);
            return;
        }

        ClearShots();
        _visCache.Clear();
        _overlay.ClearSmoke();
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnMuzzleSmokeChanged(bool value)
    {
        _muzzleSmoke = value;
        if (!value)
            _overlay.ClearSmoke();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        _overlay.ClearSmoke();
        ClearShots();
    }

    public override void FrameUpdate(float frameTime)
    {
        if (!_enabled)
            return;

        _visTimer += frameTime;
        if (_visTimer >= 0.2f)
        {
            _visTimer = 0f;
            _visCache.Clear();
        }

        _smokingWeapons.Clear();
        var query = EntityQueryEnumerator<ShotComponent, TransformComponent, PhysicsComponent>();

        while (query.MoveNext(out var uid, out var shot, out var xform, out var body))
        {
            if (body.LinearVelocity.LengthSquared() < 9f)
                continue;

            var pos = _xform.GetWorldPosition(xform);
            _projectiles.TryComp(uid, out var projectile);
            var rotation = _xform.GetWorldRotation(xform);
            var dir = (rotation - (projectile?.Angle ?? Angle.Zero)).ToWorldVec();

            if (_states.TryGetValue(uid, out var state))
            {
                if (state.HasTrail)
                    pos = UpdateBulletVisual(uid, state, xform, pos, rotation);

                state.Dist += Vector2.Distance(pos, state.Pos);
                state.Pos = pos;
                state.Dir = dir;
                state.Map = xform.MapID;
                continue;
            }

            var hasMuzzle = TryGetMuzzle(projectile, xform.MapID, pos, dir, out var source, out var muzzle, out var distance);
            var physical = !IsEnergy(uid);
            var newState = new ShotState
            {
                Comp = shot,
                Map = xform.MapID,
                Pos = pos,
                Dir = dir,
                Dist = MathF.Max(0f, distance),
                HasTrail = physical && shot.ProjectileSmoke,
            };

            if (newState.HasTrail)
            {
                if (TryComp<SpriteComponent>(uid, out var sprite) && !sprite.NoRotation)
                {
                    newState.Sprite = sprite;
                    newState.SpriteOffset = sprite.Offset;
                }

                newState.Pos = UpdateBulletVisual(uid, newState, xform, pos, rotation);
            }

            _states[uid] = newState;
            if (hasMuzzle && _muzzleSmoke && physical && shot.Smoke && _smokingWeapons.Add(source))
                _overlay.AddMuzzleSmoke(xform.MapID, muzzle, dir, shot);
        }
    }

    private Vector2 UpdateBulletVisual(
        EntityUid uid, ShotState state, TransformComponent xform, Vector2 position, Angle rotation)
    {
        var target = position;
        if (xform.ActivelyLerping && xform.LerpParent == xform.ParentUid &&
            xform.NextPosition is { } next && xform.ParentUid.IsValid())
        {
            var tickPosition = Vector2.Transform(next, _xform.GetWorldMatrix(xform.ParentUid));
            target = Vector2.Lerp(position, tickPosition, ProjectileTickPositionWeight);
        }

        if (state.Sprite is { Deleted: false } sprite)
            _sprites.SetOffset((uid, sprite), state.SpriteOffset + (-rotation).RotateVec(target - position));

        return target;
    }

    private bool IsEnergy(EntityUid uid)
    {
        if (_reflective.TryComp(uid, out var reflective) &&
            (reflective.Reflective & ReflectType.Energy) != 0)
            return true;

        if (_staminaOnCollide.HasComp(uid))
            return true;

        if (!_projectiles.TryComp(uid, out var proj))
            return false;

        var dict = proj.Damage.DamageDict;
        foreach (var type in PhysicalDamage)
        {
            if (dict.TryGetValue(type, out var value) && value > 0)
                return false;
        }

        foreach (var type in EnergyDamage)
        {
            if (dict.ContainsKey(type))
                return true;
        }

        return false;
    }

    private bool TryGetMuzzle(
        ProjectileComponent? projectile,
        MapId map,
        Vector2 pos,
        Vector2 dir,
        out EntityUid source,
        out Vector2 muzzle,
        out float distance)
    {
        source = default;
        muzzle = default;
        distance = 0f;
        if ((projectile?.Weapon ?? projectile?.Shooter) is not { } uid || TerminatingOrDeleted(uid))
            return false;

        var srcXform = Transform(uid);
        if (srcXform.MapID != map)
            return false;

        source = uid;
        muzzle = _xform.GetWorldPosition(srcXform) + dir * MuzzleOffset;
        distance = Vector2.Dot(pos - muzzle, dir);
        return Vector2.DistanceSquared(pos, muzzle) <= MaxMuzzleDistance * MaxMuzzleDistance;
    }

    private void OnShutdown(Entity<ShotComponent> ent, ref ComponentShutdown args)
    {
        if (_states.Remove(ent.Owner, out var state))
            RestoreSprite(ent.Owner, state);
    }

    private void ClearShots()
    {
        foreach (var (uid, state) in _states)
            RestoreSprite(uid, state);

        _states.Clear();
    }

    private void RestoreSprite(EntityUid uid, ShotState state)
    {
        if (state.Sprite is { Deleted: false } sprite && !TerminatingOrDeleted(uid))
            _sprites.SetOffset((uid, sprite), state.SpriteOffset);
    }

    public bool Visible(MapId map, Vector2 pos)
    {
        var eye = _eye.CurrentEye;
        if (!eye.DrawFov)
            return true;

        MapCoordinates origin;
        if (_player.LocalEntity is { } local && !TerminatingOrDeleted(local))
            origin = _xform.GetMapCoordinates(local);
        else
            origin = eye.Position;

        if (origin.MapId != map)
            return false;

        var key = (map, new Vector2i((int) MathF.Floor(pos.X), (int) MathF.Floor(pos.Y)));
        if (_visCache.TryGetValue(key, out var cached))
            return cached;

        var visible = !IsOccluded(origin.Position, pos, map);
        _visCache[key] = visible;
        return visible;
    }

    private bool IsOccluded(Vector2 from, Vector2 to, MapId map)
    {
        var delta = to - from;
        var len = delta.Length();

        if (len > 40f)
            return true;

        if (len < 0.6f)
            return false;

        var ray = new CollisionRay(from, delta / len, (int) CollisionGroup.Opaque);

        foreach (var hit in _physics.IntersectRay(map, ray, len, returnOnFirstHit: false))
        {
            if (hit.Distance >= len - 0.5f)
                continue;

            if (_occluders.TryComp(hit.HitEntity, out var occluder) && occluder.Enabled)
                return true;
        }

        return false;
    }
}
