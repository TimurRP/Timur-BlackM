using System.Numerics;
using Content.Shared._BlackM.VoidFall;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Damage.Prototypes;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Parallax;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Misc;
using Content.Shared.Zombies;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.VoidFall;

public sealed partial class BlackMVoidFallSystem : SharedBlackMVoidFallSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private CollisionWakeSystem _collisionWake = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(0.35);
    private static readonly TimeSpan KnockdownTime = TimeSpan.FromSeconds(2.5);
    private const float EdgeTolerance = 0.2f;
    private const float SafeSearchRadius = 12f;
    private const int StartPopups = 6;
    private const int LandPopups = 3;

    private static readonly ProtoId<TagPrototype> CatwalkTag = "Catwalk";
    private static readonly ProtoId<DamageTypePrototype> BluntDamage = "Blunt";
    private static readonly SoundSpecifier FallSound = new SoundPathSpecifier("/Audio/Effects/falling.ogg");
    private static readonly SoundSpecifier ScreamSound = new SoundPathSpecifier("/Audio/Voice/Human/wilhelm_scream.ogg");
    private static readonly SoundSpecifier LandSound = new SoundPathSpecifier("/Audio/Effects/bodyfall1.ogg");

    private static readonly Vector2[] Probes =
    {
        Vector2.Zero,
        new(EdgeTolerance, 0f),
        new(-EdgeTolerance, 0f),
        new(0f, EdgeTolerance),
        new(0f, -EdgeTolerance),
    };

    private readonly Dictionary<EntityUid, (EntityUid? Map, TimeSpan Since)> _overVoid = new();
    private readonly Dictionary<EntityUid, EntityCoordinates> _lastSafe = new();
    private readonly HashSet<string> _parallaxes = new();
    private readonly List<EntityUid> _buffer = new();
    private readonly List<EntityUid> _expiredResting = new();
    private readonly HashSet<EntityUid> _releaseResting = new();
    private List<Entity<MapGridComponent>> _grids = new();

    private EntityQuery<TransformComponent> _xforms;
    private TimeSpan _nextCheck;
    private TimeSpan _nextCleanup;
    private bool _enabled;
    private bool _lethal;
    private float _damage;
    private float _screamChance;

    public override void Initialize()
    {
        base.Initialize();

        _xforms = GetEntityQuery<TransformComponent>();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<BlackMVoidFallingComponent, MoveEvent>(OnRestingMoved);
        SubscribeLocalEvent<BlackMVoidFallingComponent, MobStateChangedEvent>(OnRestingMobStateChanged);
        SubscribeLocalEvent<BlackMVoidFallingComponent, ComponentRemove>(OnFallingRemoved);

        Subs.CVar(_cfg, VoidFallCVars.VoidFallEnabled, v => _enabled = v, true);
        Subs.CVar(_cfg, VoidFallCVars.VoidFallLethal, v => _lethal = v, true);
        Subs.CVar(_cfg, VoidFallCVars.VoidFallDamage, v => _damage = v, true);
        Subs.CVar(_cfg, VoidFallCVars.VoidFallScreamChance, v => _screamChance = v, true);
        Subs.CVar(_cfg, VoidFallCVars.VoidFallParallaxes, OnParallaxesChanged, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        ReleaseResting();

        _buffer.Clear();
        _expiredResting.Clear();
        var falling = EntityQueryEnumerator<BlackMVoidFallingComponent>();
        while (falling.MoveNext(out var uid, out var comp))
        {
            if (comp.Resting)
            {
                if (comp.RestingExpiresAt is { } expires && expires <= now)
                    _expiredResting.Add(uid);

                continue;
            }

            if (FallComplete(comp, now) || !_xforms.TryComp(uid, out var xform) ||
                !TryComp<PhysicsComponent>(uid, out var body) || !CanKeepFalling(uid, comp, xform, body))
                _buffer.Add(uid);
        }

        foreach (var uid in _expiredResting)
            ExpireResting(uid, now);

        foreach (var uid in _buffer)
        {
            if (!TryComp<BlackMVoidFallingComponent>(uid, out var comp) ||
                !_xforms.TryComp(uid, out var xform) ||
                !TryComp<PhysicsComponent>(uid, out var body) ||
                !CanKeepFalling(uid, comp, xform, body))
            {
                RemComp<BlackMVoidFallingComponent>(uid);
                Forget(uid);
                continue;
            }

            if (FallComplete(comp, now))
                Land(uid, comp);
        }

        if (now >= _nextCleanup)
        {
            _nextCleanup = now + CleanupInterval;
            Cleanup();
        }

        if (!_enabled || now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;

        _buffer.Clear();
        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent, PhysicsComponent>();
        while (mobs.MoveNext(out var uid, out _, out var xform, out var body))
            CheckFall(uid, xform, body, looseItem: false, now);

        var items = EntityQueryEnumerator<ItemComponent, TransformComponent, PhysicsComponent>();
        while (items.MoveNext(out var uid, out _, out var xform, out var body))
        {
            if (!HasComp<MobStateComponent>(uid))
                CheckFall(uid, xform, body, looseItem: true, now);
        }

        foreach (var uid in _buffer)
        {
            if (_xforms.TryComp(uid, out var xform) && TryComp<PhysicsComponent>(uid, out var body))
                StartFalling(uid, xform, body, !HasComp<MobStateComponent>(uid));
        }
    }

    private void CheckFall(EntityUid uid, TransformComponent xform, PhysicsComponent body, bool looseItem, TimeSpan now)
    {
        if (HasComp<BlackMVoidFallingComponent>(uid))
            return;

        if (!IsVoidMap(xform.MapUid) || !CanFall(uid, xform, body, looseItem))
        {
            Forget(uid);
            return;
        }

        if (IsSupported(uid, xform))
        {
            _overVoid.Remove(uid);
            return;
        }

        if (!_overVoid.TryGetValue(uid, out var candidate) || candidate.Map != xform.MapUid)
        {
            _overVoid[uid] = (xform.MapUid, now);
            return;
        }

        if (now - candidate.Since >= Grace)
            _buffer.Add(uid);
    }

    public bool IsVoidMap(EntityUid? map)
    {
        if (map is not { } uid)
            return false;

        if (TryComp<BlackMVoidMapComponent>(uid, out var marker))
            return marker.Enabled;

        return TryComp<ParallaxComponent>(uid, out var parallax) && _parallaxes.Contains(parallax.Parallax);
    }

    private bool CanFall(EntityUid uid, TransformComponent xform, PhysicsComponent body, bool looseItem)
    {
        if (xform.Anchored || Paused(uid) || TerminatingOrDeleted(uid) || _container.IsEntityOrParentInContainer(uid))
            return false;

        if (body.BodyStatus == BodyStatus.InAir)
            return false;

        if (looseItem)
        {
            if (!HasComp<ItemComponent>(uid) || HasComp<TetheredComponent>(uid) ||
                (body.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) == 0 ||
                TryComp<ProjectileComponent>(uid, out var projectile) && !projectile.OnlyCollideWhenShot)
                return false;
        }
        else if (!HasComp<MobStateComponent>(uid))
        {
            return false;
        }

        if (HasComp<GhostComponent>(uid) ||
            HasComp<ThrownItemComponent>(uid) ||
            HasComp<JetpackUserComponent>(uid) ||
            HasComp<CanMoveInAirComponent>(uid) ||
            HasComp<MovementIgnoreGravityComponent>(uid))
        {
            return false;
        }

        return !TryComp<BuckleComponent>(uid, out var buckle) || !buckle.Buckled;
    }

    private bool CanKeepFalling(EntityUid uid, BlackMVoidFallingComponent comp, TransformComponent xform, PhysicsComponent body) =>
        xform.MapUid == comp.SourceMap && IsVoidMap(xform.MapUid) &&
        CanFall(uid, xform, body, comp.LooseItem) && !IsSupported(uid, xform, remember: false);

    private bool IsSupported(EntityUid uid, TransformComponent xform, bool remember = true)
    {
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var coords = xform.ParentUid == gridUid
                ? xform.Coordinates
                : _transform.ToCoordinates(gridUid, _transform.GetMapCoordinates(uid, xform));

            for (var i = 0; i < Probes.Length; i++)
            {
                var tile = _map.CoordinatesToTile(gridUid, grid, coords.Offset(Probes[i]));
                if (!HasFloor(gridUid, grid, tile))
                    continue;

                if (i == 0 && remember)
                    _lastSafe[uid] = _map.GridTileToLocal(gridUid, grid, tile);

                return true;
            }

            return false;
        }

        var position = _transform.GetMapCoordinates(uid, xform);
        for (var i = 0; i < Probes.Length; i++)
        {
            var probe = new MapCoordinates(position.Position + Probes[i], position.MapId);
            if (!_map.TryFindGridAt(probe, out var supportUid, out var support))
                continue;

            var local = _transform.ToCoordinates(supportUid, probe);
            var tile = _map.CoordinatesToTile(supportUid, support, local);
            if (!HasFloor(supportUid, support, tile))
                continue;

            if (i == 0 && remember)
                _lastSafe[uid] = _map.GridTileToLocal(supportUid, support, tile);

            return true;
        }

        return false;
    }

    private bool HasFloor(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) && !tileRef.Tile.IsEmpty)
            return true;

        var anchored = _map.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (ent is { } support && _tag.HasTag(support, CatwalkTag))
                return true;
        }

        return false;
    }

    private void StartFalling(EntityUid uid, TransformComponent xform, PhysicsComponent body, bool looseItem)
    {
        _overVoid.Remove(uid);
        if (HasComp<BlackMVoidFallingComponent>(uid) || !IsVoidMap(xform.MapUid) ||
            !CanFall(uid, xform, body, looseItem) || IsSupported(uid, xform))
            return;

        var comp = EnsureComp<BlackMVoidFallingComponent>(uid);
        comp.EndTime = _timing.CurTime + comp.Duration;
        comp.SourceMap = xform.MapUid;
        comp.LooseItem = looseItem;
        comp.BreaksAtImpact = !looseItem && _lethal;
        Dirty(uid, comp);

        _physics.SetLinearVelocity(uid, Vector2.Zero);
        if (looseItem)
        {
            _physics.SetAngularVelocity(uid, 0f);
            return;
        }

        _audio.PlayPvs(FallSound, uid);

        if (_random.Prob(Math.Clamp(_screamChance, 0f, 1f)))
            _audio.PlayPvs(ScreamSound, uid);

        var message = Loc.GetString($"blackm-void-fall-start-{_random.Next(1, StartPopups + 1)}",
            ("name", Identity.Entity(uid, EntityManager)));
        _popup.PopupEntity(message, uid, PopupType.MediumCaution);
    }

    private static bool FallComplete(BlackMVoidFallingComponent comp, TimeSpan now) =>
        now >= (comp.BreaksAtImpact ? comp.ImpactAt : comp.EndTime);

    private void Land(EntityUid uid, BlackMVoidFallingComponent comp)
    {
        if (TerminatingOrDeleted(uid))
            return;

        var looseItem = comp.LooseItem;
        if (looseItem ? _lethal : comp.BreaksAtImpact)
        {
            Settle(uid, comp);
            return;
        }

        if (!TryGetSafeSpot(uid, out var safe))
        {
            if (!looseItem)
            {
                _popup.PopupCoordinates(Loc.GetString("blackm-void-fall-gone", ("name", Identity.Entity(uid, EntityManager))),
                    Transform(uid).Coordinates, PopupType.LargeCaution);
            }
            Forget(uid);
            QueueDel(uid);
            return;
        }

        _transform.SetCoordinates(uid, safe);
        _transform.AttachToGridOrMap(uid);
        RemComp<BlackMVoidFallingComponent>(uid);
        _physics.SetLinearVelocity(uid, Vector2.Zero);

        if (looseItem)
        {
            _physics.SetAngularVelocity(uid, 0f);
            return;
        }

        if (_damage > 0f)
            _damageable.TryChangeDamage(uid, new DamageSpecifier(_proto.Index(BluntDamage), _damage));

        _stun.TryKnockdown(uid, KnockdownTime, refresh: true, drop: false);
        _audio.PlayPvs(LandSound, uid);

        var message = Loc.GetString($"blackm-void-fall-land-{_random.Next(1, LandPopups + 1)}",
            ("name", Identity.Entity(uid, EntityManager)));
        _popup.PopupEntity(message, uid, PopupType.Medium);
    }

    private void OnRestingMoved(Entity<BlackMVoidFallingComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.Resting || args.OnlyRotation || TerminatingOrDeleted(ent.Owner))
            return;

        var position = _transform.GetMapCoordinates(ent.Owner, args.Component);
        var original = ent.Comp.RestingLocation;
        if (position.MapId != original.MapId || Vector2.DistanceSquared(position.Position, original.Position) > 0.0004f)
            _releaseResting.Add(ent.Owner);
    }

    private void OnRestingMobStateChanged(Entity<BlackMVoidFallingComponent> ent, ref MobStateChangedEvent args)
    {
        if (ent.Comp.Resting && args.NewMobState != MobState.Dead)
            _releaseResting.Add(ent.Owner);
    }

    private void ReleaseResting()
    {
        if (_releaseResting.Count == 0)
            return;

        _buffer.Clear();
        _buffer.AddRange(_releaseResting);
        _releaseResting.Clear();
        foreach (var uid in _buffer)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<BlackMVoidFallingComponent>(uid, out var comp) || !comp.Resting)
                continue;

            var needsRescue = !comp.LooseItem &&
                TryComp<MobStateComponent>(uid, out var state) && state.CurrentState != MobState.Dead &&
                _xforms.TryComp(uid, out var xform) && xform.MapUid == comp.SourceMap && !IsSupported(uid, xform);

            RemComp<BlackMVoidFallingComponent>(uid);
            Forget(uid);
            if (!needsRescue || !TryGetSafeSpot(uid, out var safe))
                continue;

            _transform.SetCoordinates(uid, safe);
            _transform.AttachToGridOrMap(uid);
        }
    }

    private void OnFallingRemoved(Entity<BlackMVoidFallingComponent> ent, ref ComponentRemove args)
    {
        var uid = ent.Owner;
        if (TerminatingOrDeleted(uid))
            return;

        if (ent.Comp.RestoreAllowRevives)
            _thresholds.SetAllowRevives(uid, true);

        if (ent.Comp.PreviousBodyType is not { } type ||
            !TryComp<PhysicsComponent>(uid, out var body))
            return;

        _physics.SetBodyType(uid, type, body: body);
        _physics.SetCanCollide(uid, ent.Comp.PreviouslyCollidable, body: body);
        if (ent.Comp.RestoreCollisionWake && TryComp<CollisionWakeComponent>(uid, out var wake))
            _collisionWake.SetEnabled(uid, true, wake);
    }

    private bool TryGetSafeSpot(EntityUid uid, out EntityCoordinates coords)
    {
        var mapPos = _transform.GetMapCoordinates(uid);
        if (_lastSafe.Remove(uid, out coords) &&
            !TerminatingOrDeleted(coords.EntityId) &&
            TryComp<MapGridComponent>(coords.EntityId, out var lastGrid) &&
            Transform(coords.EntityId).MapID == mapPos.MapId)
        {
            var tile = _map.CoordinatesToTile(coords.EntityId, lastGrid, coords);
            if (HasFloor(coords.EntityId, lastGrid, tile) &&
                (!_map.TryGetTileRef(coords.EntityId, lastGrid, tile, out var tileRef) ||
                 tileRef.Tile.IsEmpty || !_turf.IsTileBlocked(tileRef, CollisionGroup.Impassable)))
                return true;
        }

        var box = Box2.CenteredAround(mapPos.Position, new Vector2(SafeSearchRadius * 2f));
        var best = float.MaxValue;
        var found = false;
        coords = default;

        _grids.Clear();
        _map.FindGridsIntersecting(mapPos.MapId, box, ref _grids);

        foreach (var grid in _grids)
        {
            foreach (var tileRef in _map.GetTilesIntersecting(grid.Owner, grid.Comp, box))
            {
                if (tileRef.Tile.IsEmpty || _turf.IsTileBlocked(tileRef, CollisionGroup.Impassable))
                    continue;

                var local = _map.GridTileToLocal(grid.Owner, grid.Comp, tileRef.GridIndices);
                var distance = (_transform.ToMapCoordinates(local).Position - mapPos.Position).LengthSquared();
                if (distance >= best)
                    continue;

                best = distance;
                coords = local;
                found = true;
            }
        }

        return found;
    }

    private void OnParallaxesChanged(string value)
    {
        _parallaxes.Clear();
        foreach (var id in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _parallaxes.Add(id);
        }
    }

    private void Forget(EntityUid uid)
    {
        _overVoid.Remove(uid);
        _lastSafe.Remove(uid);
    }

    private void Cleanup()
    {
        _buffer.Clear();
        foreach (var uid in _lastSafe.Keys)
        {
            if (TerminatingOrDeleted(uid))
                _buffer.Add(uid);
        }

        foreach (var uid in _overVoid.Keys)
        {
            if (TerminatingOrDeleted(uid))
                _buffer.Add(uid);
        }

        foreach (var uid in _buffer)
        {
            Forget(uid);
        }

        _buffer.Clear();
    }

    private void Reset()
    {
        _expiredResting.Clear();
        _releaseResting.Clear();
        _overVoid.Clear();
        _lastSafe.Clear();
    }
}
