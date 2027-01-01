using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared._BlackM.Mining;
using Content.Shared._BlackM.Vehicles.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Mining;

public sealed partial class BMAntlionSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private BMMineSystem _mine = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;

    private static readonly Vector2i[] Neighbours = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private static readonly ProtoId<Content.Shared.NPC.Prototypes.NpcFactionPrototype>[] ColonyFactions = { "BlackMXen" };

    private static readonly ProtoId<DamageTypePrototype> StructuralDamage = "Structural";

    private static readonly TimeSpan AlertCheckInterval = TimeSpan.FromSeconds(1);

    private readonly HashSet<Entity<ActorComponent>> _actors = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly HashSet<Entity<BMAntlionResinComponent>> _resins = new();
    private readonly HashSet<Entity<BMAntlionCocoonComponent>> _cocoons = new();
    private readonly HashSet<Vector2i> _resinTiles = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMAntlionComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<BMAntlionComponent, DamageDealtEvent>(OnDamageChanged);
        SubscribeLocalEvent<BMAntlionComponent, GunShotEvent>(OnGunShot);
        SubscribeLocalEvent<BMAcidSpitComponent, ProjectileHitEvent>(OnAcidHit);
        SubscribeLocalEvent<BMAntlionDraggerComponent, RefreshMovementSpeedModifiersEvent>(OnDragSpeed);
        SubscribeLocalEvent<BMAntlionDraggedComponent, PullStoppedMessage>(OnDraggedPullStopped);
    }

    private void OnDraggedPullStopped(EntityUid uid, BMAntlionDraggedComponent comp, PullStoppedMessage args)
    {
        if (args.PulledUid == uid && comp.Dragger == args.PullerUid)
            RemCompDeferred<BMAntlionDraggedComponent>(uid);
    }

    private bool IsDragTarget(EntityUid target) =>
        !TerminatingOrDeleted(target) && HasComp<MobStateComponent>(target) && !_mobState.IsAlive(target);

    private void OnDragSpeed(EntityUid uid, BMAntlionDraggerComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        if (comp.Victim != null && _pulling.GetPulling(uid) == comp.Victim)
            args.ModifySpeed(comp.SpeedModifier, comp.SpeedModifier);
    }

    public EntityUid? GetColonyCore(EntityUid uid)
    {
        var xform = Transform(uid);
        EntityUid? core = null;
        if (xform.GridUid is { } grid && TryComp<BMMineActivityComponent>(grid, out var activity))
            core = activity.Core;
        else if (xform.MapUid is { } map && TryComp<BMMineActivityComponent>(map, out var mapActivity))
            core = mapActivity.Core;

        if (core is not { } found || TerminatingOrDeleted(found) || Transform(found).MapID != xform.MapID)
            return null;

        return found;
    }

    public bool IsDragging(EntityUid uid, BMAntlionDraggerComponent dragger, out EntityUid victim)
    {
        victim = default;
        if (dragger.Victim is not { } target)
            return false;

        if (!IsDragTarget(target) || _pulling.GetPulling(uid) != target || !_mobState.IsAlive(uid) ||
            _timing.CurTime > dragger.Started + dragger.GiveUp)
            return false;

        victim = target;
        return true;
    }

    public List<EntityUid> GetDragVictims(EntityUid uid, BMAntlionDraggerComponent dragger, EntityUid core)
    {
        var result = new List<EntityUid>();
        if (_timing.CurTime < dragger.NextGrab || _pulling.GetPulling(uid) != null)
            return result;

        var origin = _transform.GetWorldPosition(uid);
        var corePosition = _transform.GetWorldPosition(core);
        var coreMap = Transform(core).MapID;
        var dropRange = (dragger.DropRange + 1f) * (dragger.DropRange + 1f);
        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, dragger.SeekRange, _mobs);
        foreach (var mob in _mobs)
        {
            var target = mob.Owner;
            if (_mobState.IsAlive(target, mob.Comp) || HasComp<BMAntlionComponent>(target) ||
                HasComp<BMAntlionDraggedComponent>(target) || _faction.IsMemberOfAny(target, ColonyFactions) ||
                !TryComp<PullableComponent>(target, out var pullable) || pullable.BeingPulled ||
                Transform(target).MapID != coreMap ||
                (_transform.GetWorldPosition(target) - corePosition).LengthSquared() <= dropRange)
                continue;

            result.Add(target);
        }

        result.Sort((a, b) => (_transform.GetWorldPosition(a) - origin).LengthSquared()
            .CompareTo((_transform.GetWorldPosition(b) - origin).LengthSquared()));
        return result;
    }

    public bool TryGrab(EntityUid uid, BMAntlionDraggerComponent dragger, EntityUid victim)
    {
        if (!_mobState.IsAlive(uid) || !IsDragTarget(victim) ||
            (_transform.GetWorldPosition(victim) - _transform.GetWorldPosition(uid)).Length() > dragger.GrabRange + 0.5f)
            return false;

        if (TryComp<PullableComponent>(victim, out var pullable) && pullable.BeingPulled)
            return false;

        if (!_pulling.TryStartPull(uid, victim))
            return false;

        dragger.Victim = victim;
        dragger.Started = _timing.CurTime;
        dragger.DigTile = null;
        dragger.StepTile = null;
        dragger.Visited.Clear();
        var dragged = EnsureComp<BMAntlionDraggedComponent>(victim);
        dragged.Dragger = uid;
        Dirty(victim, dragged);
        _speed.RefreshMovementSpeedModifiers(uid);
        Play(uid, BMAntlionAnim.Attack);
        _popup.PopupEntity(Loc.GetString("bm-antlion-drag-start"), victim, PopupType.MediumCaution);
        return true;
    }

    public void Release(EntityUid uid, BMAntlionDraggerComponent dragger)
    {
        if (dragger.Victim is { } victim && !TerminatingOrDeleted(victim))
        {
            if (TryComp<PullableComponent>(victim, out var pullable) && pullable.Puller == uid)
                _pulling.TryStopPull(victim, pullable);

            if (TryComp<BMAntlionDraggedComponent>(victim, out var dragged) && dragged.Dragger == uid)
                RemComp(victim, dragged);
        }

        dragger.Victim = null;
        dragger.DigTile = null;
        dragger.StepTile = null;
        dragger.Visited.Clear();
        dragger.NextGrab = _timing.CurTime + dragger.Cooldown;
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    public void DropAtCore(EntityUid uid, BMAntlionDraggerComponent dragger)
    {
        if (dragger.Victim is { } victim && !TerminatingOrDeleted(victim))
            _popup.PopupEntity(Loc.GetString("bm-antlion-drag-drop"), victim, PopupType.MediumCaution);

        Release(uid, dragger);
    }

    public bool AtCore(EntityUid uid, BMAntlionDraggerComponent dragger, EntityUid core) =>
        (_transform.GetWorldPosition(uid) - _transform.GetWorldPosition(core)).Length() <= dragger.DropRange;

    public void StopTunnel(EntityUid uid, BMAntlionDraggerComponent dragger)
    {
        dragger.DigTile = null;
        dragger.StepTile = null;
        _steering.Unregister(uid);
    }

    public bool UpdateTunnel(EntityUid uid, BMAntlionDraggerComponent dragger, EntityUid core)
    {
        var now = _timing.CurTime;
        var xform = Transform(uid);
        if (!_mine.TryGetDragGrid(core, out var gridUid, out var grid, out var coreTile) || xform.GridUid != gridUid)
            return false;

        var here = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        dragger.Visited.Add(here);

        if (dragger.DigTile is { } dig)
        {
            if (now < dragger.DigEnds)
                return true;

            dragger.DigTile = null;
            if (!_mine.DragDig(core, dig, dragger.DigSound))
                dragger.Visited.Add(dig);
            return true;
        }

        if (dragger.StepTile is { } step)
        {
            var stuck = TryComp<NPCSteeringComponent>(uid, out var steering) && steering.Status == SteeringStatus.NoPath;
            if (here != step && !stuck && now < dragger.StepEnds)
                return true;

            if (here != step)
                dragger.Visited.Add(step);
            dragger.StepTile = null;
            _steering.Unregister(uid);
        }

        Vector2i? best = null;
        var bestRock = false;
        var bestScore = float.MaxValue;
        foreach (var offset in Neighbours)
        {
            var next = here + offset;
            if (dragger.Visited.Contains(next))
                continue;

            var kind = _mine.GetDragTile(core, next);
            if (kind == BMDragTile.Blocked)
                continue;

            var score = (next - coreTile).Length + (kind == BMDragTile.Rock ? dragger.RockPenalty : 0f);
            if (score >= bestScore)
                continue;

            best = next;
            bestScore = score;
            bestRock = kind == BMDragTile.Rock;
        }

        if (best is not { } target)
            return false;

        if (bestRock)
        {
            dragger.DigTile = target;
            dragger.DigEnds = now + dragger.DigTime;
            Play(uid, BMAntlionAnim.Attack);
            return true;
        }

        dragger.StepTile = target;
        dragger.StepEnds = now + dragger.StepTimeout;
        var steer = _steering.Register(uid, _maps.GridTileToLocal(gridUid, grid, target));
        steer.Range = 0.3f;
        return true;
    }

    private void OnGunShot(EntityUid uid, BMAntlionComponent comp, ref GunShotEvent args)
    {
        if (!_mobState.IsAlive(uid))
            return;

        Play(uid, BMAntlionAnim.Spit);
    }

    private void OnAcidHit(EntityUid uid, BMAcidSpitComponent comp, ref ProjectileHitEvent args)
    {
        if (comp.Spawned)
            return;
        comp.Spawned = true;

        var coords = Transform(uid).Coordinates;
        _audio.PlayPvs(comp.HitSound, coords);
        if (comp.Pool != null)
            SpawnAtPosition(comp.Pool.Value, coords);
    }

    private void OnMeleeHit(EntityUid uid, BMAntlionComponent comp, MeleeHitEvent args)
    {
        if (args.User != uid || !_mobState.IsAlive(uid))
            return;

        Play(uid, BMAntlionAnim.Attack);
    }

    private void OnDamageChanged(EntityUid uid, BMAntlionComponent comp, ref DamageDealtEvent args)
    {
        if (!args.Damage.AnyPositive() || !_mobState.IsAlive(uid) || !_random.Prob(comp.HurtScreamChance))
            return;

        TryScream(uid, comp);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var draggers = EntityQueryEnumerator<BMAntlionDraggerComponent>();
        while (draggers.MoveNext(out var draggerUid, out var dragger))
        {
            if (dragger.Victim != null && !IsDragging(draggerUid, dragger, out _))
                Release(draggerUid, dragger);
        }

        var query = EntityQueryEnumerator<BMAntlionComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var mob, out var xform))
        {
            if (now < comp.NextAlertCheck)
                continue;
            comp.NextAlertCheck = now + AlertCheckInterval;

            if (!_mobState.IsAlive(uid, mob))
                continue;

            var near = false;
            var far = false;
            var pos = _transform.GetWorldPosition(xform);
            var alertRange = comp.AlertRange * comp.AlertRange;
            _actors.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, comp.AlertRange * 1.5f, _actors);
            foreach (var actor in _actors)
            {
                if (actor.Owner == uid || !_mobState.IsAlive(actor.Owner))
                    continue;
                far = true;
                if ((_transform.GetWorldPosition(actor.Owner) - pos).LengthSquared() <= alertRange)
                {
                    near = true;
                    break;
                }
            }

            if (near && !comp.Alerted)
            {
                comp.Alerted = true;
                TryScream(uid, comp);
            }
            else if (!far)
            {
                comp.Alerted = false;
            }
        }
    }

    public bool TryScream(EntityUid uid, BMAntlionComponent? comp = null)
    {
        if (!Resolve(uid, ref comp) || _timing.CurTime < comp.NextScream)
            return false;

        comp.NextScream = _timing.CurTime + comp.ScreamCooldown;
        _audio.PlayPvs(comp.ScreamSound, uid);
        Play(uid, BMAntlionAnim.Scream);
        return true;
    }

    public enum GnawResult : byte
    {
        Continue,

        Done,

        Failed,
    }

    public bool IsOccupiedDrill(EntityUid uid)
    {
        return HasComp<BMMineDrillComponent>(uid)
            && TryComp<BMCarComponent>(uid, out var car)
            && car.DriverSlot?.ContainedEntity is { } driver
            && _mobState.IsAlive(driver);
    }

    public float GetGnawRange(EntityUid target, BMAntlionComponent antlion)
    {
        return HasComp<BMMineDrillComponent>(target) ? antlion.GnawRange + 0.7f : antlion.GnawRange;
    }

    public GnawResult TryGnaw(EntityUid uid, EntityUid support, BMAntlionComponent? comp = null)
    {
        if (!Resolve(uid, ref comp, false) || !comp.GnawSupports || !_mobState.IsAlive(uid))
            return GnawResult.Failed;

        var isSupport = HasComp<BMMineSupportComponent>(support);
        BMAntlionTargetComponent? machine = null;
        if (TerminatingOrDeleted(support) || !isSupport && !TryComp(support, out machine))
            return GnawResult.Done;

        if (HasComp<BMMineDrillComponent>(support) && !IsOccupiedDrill(support))
            return GnawResult.Done;

        var xform = Transform(uid);
        var target = Transform(support);
        if (xform.MapID != target.MapID)
            return GnawResult.Failed;

        var dir = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(xform);
        if (dir.Length() > GetGnawRange(support, comp))
            return GnawResult.Failed;

        var now = _timing.CurTime;
        if (now < comp.NextGnaw)
            return GnawResult.Continue;
        comp.NextGnaw = now + comp.GnawInterval;

        if (dir.LengthSquared() > 0.001f)
            _transform.SetWorldRotation(uid, dir.ToWorldAngle());

        Play(uid, BMAntlionAnim.Attack);
        _audio.PlayPvs(comp.GnawSound, support);

        if (isSupport)
            return _mine.GnawSupport(support, comp.GnawLoad) ? GnawResult.Done : GnawResult.Continue;

        if (machine != null && machine.BiteDamage > 0f)
        {
            var damage = new DamageSpecifier(_proto.Index(StructuralDamage), machine.BiteDamage);
            _damageable.TryChangeDamage(support, damage, origin: uid);
        }

        return TerminatingOrDeleted(support) ? GnawResult.Done : GnawResult.Continue;
    }

    private static readonly float[] FleeAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f };
    private static readonly float[] FleeDistanceFactors = { 1f, 0.6f };

    private static float DistSq(Vector2i a, Vector2i b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    public enum BuildResult : byte
    {
        Continue,
        Done,
        Failed,
    }

    public EntityUid? GetThreat(EntityUid uid, BMAntlionBuilderComponent builder)
    {
        var xform = Transform(uid);
        var pos = _transform.GetWorldPosition(xform);
        EntityUid? best = null;
        var bestDist = builder.FleeRange * builder.FleeRange;

        _actors.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, builder.FleeRange, _actors);
        foreach (var actor in _actors)
        {
            if (actor.Owner == uid || HasComp<BMAntlionComponent>(actor.Owner) || !_mobState.IsAlive(actor.Owner))
                continue;

            var d = (_transform.GetWorldPosition(actor.Owner) - pos).LengthSquared();
            if (d > bestDist)
                continue;

            bestDist = d;
            best = actor.Owner;
        }

        return best;
    }

    public List<EntityCoordinates> GetFleePoints(EntityUid uid, BMAntlionBuilderComponent builder, EntityUid threat)
    {
        var result = new List<EntityCoordinates>(FleeAngles.Length);
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return result;

        var pos = _transform.GetWorldPosition(xform);
        var away = pos - _transform.GetWorldPosition(threat);
        if (away.LengthSquared() < 0.01f)
            away = _random.NextAngle().ToVec();
        away = Vector2.Normalize(away);

        foreach (var deg in FleeAngles)
        {
            var dir = new Angle(MathHelper.DegreesToRadians(deg)).RotateVec(away);
            foreach (var factor in FleeDistanceFactors)
            {
                var world = pos + dir * (builder.FleeDistance * factor);
                var tile = _maps.WorldToTile(gridUid, grid, world);
                if (!_mine.IsTileFree(gridUid, grid, tile))
                    continue;

                result.Add(_maps.GridTileToLocal(gridUid, grid, tile));
                break;
            }
        }

        return result;
    }

    public List<EntityCoordinates> GetBuildSpots(EntityUid uid, BMAntlionBuilderComponent builder)
    {
        var result = new List<EntityCoordinates>(4);
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return result;

        var here = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var resinTiles = _resinTiles;
        resinTiles.Clear();
        _resins.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, builder.NestRange, _resins);
        foreach (var resin in _resins)
        {
            var rx = Transform(resin.Owner);
            if (rx.Anchored && rx.GridUid == gridUid)
                resinTiles.Add(_maps.TileIndicesFor(gridUid, grid, rx.Coordinates));
        }

        var candidates = new List<Vector2i>();
        if (_timing.CurTime >= builder.NextCocoon && CountIdleCocoons(xform.Coordinates, builder.NestRange) < builder.MaxCocoons)
        {
            foreach (var tile in resinTiles)
            {
                if (CanPlaceCocoon(gridUid, grid, tile))
                    candidates.Add(tile);
            }
        }

        if (candidates.Count == 0)
        {
            if (builder.Plan.Count > 32 && !builder.Building)
                builder.Plan.Clear();

            foreach (var (stand, target) in _mine.GetDigPlan(uid))
            {
                builder.Plan[stand] = target;
                result.Add(_maps.GridTileToLocal(gridUid, grid, stand));
            }

            if (result.Count > 0)
                return result;
        }

        if (candidates.Count == 0 && resinTiles.Count < builder.MaxResin)
        {
            if (resinTiles.Count == 0)
            {
                if (CanInfect(gridUid, grid, here, builder))
                    candidates.Add(here);
            }
            else
            {
                foreach (var tile in resinTiles)
                {
                    foreach (var off in Neighbours)
                    {
                        var next = tile + off;
                        if (!resinTiles.Contains(next) && !candidates.Contains(next) && CanInfect(gridUid, grid, next, builder))
                            candidates.Add(next);
                    }
                }
            }
        }

        var range = builder.BuildRange * builder.BuildRange;
        foreach (var tile in candidates
                     .Where(t => DistSq(t, here) <= range && _mine.WithinColony(uid, gridUid, grid, t))
                     .OrderBy(t => DistSq(t, here) + _random.NextFloat(0f, 2f))
                     .Take(4))
        {
            builder.Plan.Remove(tile);
            result.Add(_maps.GridTileToLocal(gridUid, grid, tile));
        }

        return result;
    }

    private bool CanInfect(EntityUid gridUid, MapGridComponent grid, Vector2i tile, BMAntlionBuilderComponent builder)
    {
        if (!_mine.IsTileFree(gridUid, grid, tile))
            return false;

        if (TryComp<BMMineMapComponent>(gridUid, out var mine)
            && DistSq(tile, mine.Landing) <= MathF.Pow(Math.Max(builder.LandingClearance, mine.LandingRadius), 2))
            return false;

        return !_maps.GetAnchoredEntities(gridUid, grid, tile).Any();
    }

    private bool CanPlaceCocoon(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (!_mine.IsTileFree(gridUid, grid, tile))
            return false;

        var resin = false;
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (HasComp<BMAntlionResinComponent>(ent))
                resin = true;
            else
                return false;
        }

        if (!resin)
            return false;

        _cocoons.Clear();
        _lookup.GetEntitiesInRange(_maps.GridTileToLocal(gridUid, grid, tile), 0.45f, _cocoons);
        return _cocoons.Count == 0;
    }

    private int CountIdleCocoons(EntityCoordinates coords, float range)
    {
        _cocoons.Clear();
        _lookup.GetEntitiesInRange(coords, range, _cocoons);
        var count = 0;
        foreach (var cocoon in _cocoons)
        {
            if (cocoon.Comp.State == BMCocoonState.Idle)
                count++;
        }

        return count;
    }

    public BuildResult TryBuild(EntityUid uid, EntityCoordinates spot, BMAntlionBuilderComponent? builder = null)
    {
        if (!Resolve(uid, ref builder, false) || !_mobState.IsAlive(uid))
            return BuildResult.Failed;

        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return BuildResult.Failed;

        var tile = _maps.CoordinatesToTile(gridUid, grid, spot);
        var digging = builder.Plan.TryGetValue(tile, out var planned);
        if (!digging && !_mine.WithinColony(uid, gridUid, grid, tile))
            return BuildResult.Failed;

        var center = _maps.GridTileToLocal(gridUid, grid, tile);
        var dir = _transform.ToMapCoordinates(center).Position - _transform.GetWorldPosition(xform);
        if (dir.Length() > 1.6f)
            return BuildResult.Failed;

        var now = _timing.CurTime;
        if (!builder.Building || builder.BuildTile != tile || now > builder.BuildEnds + TimeSpan.FromSeconds(2))
        {
            builder.Building = true;
            builder.BuildTile = tile;
            builder.DigTarget = digging ? planned : null;
            builder.BuildEnds = now + builder.BuildTime;
            builder.NextBuildAnim = now;
            if (digging && TryComp<BMAntlionExcavatorComponent>(uid, out var excavator))
                builder.BuildEnds = now + (_mine.IsTunnelRock(uid, planned) ? excavator.DigTime : excavator.ClaimTime);
        }

        if (builder.DigTarget is { } digTile)
        {
            var face = _transform.ToMapCoordinates(_maps.GridTileToLocal(gridUid, grid, digTile)).Position -
                       _transform.GetWorldPosition(xform);
            if (face.LengthSquared() > 0.01f)
                dir = face;
        }

        if (now < builder.BuildEnds)
        {
            if (now >= builder.NextBuildAnim)
            {
                builder.NextBuildAnim = now + TimeSpan.FromSeconds(1);
                if (dir.LengthSquared() > 0.01f)
                    _transform.SetWorldRotation(uid, dir.ToWorldAngle());
                Play(uid, BMAntlionAnim.Attack);
                if (builder.BuildSound != null)
                    _audio.PlayPvs(builder.BuildSound, uid);
            }

            return BuildResult.Continue;
        }

        builder.Building = false;

        if (builder.DigTarget is { } dig)
        {
            builder.DigTarget = null;
            builder.Plan.Remove(tile);
            return _mine.Excavate(uid, dig, builder.Resin) ? BuildResult.Done : BuildResult.Failed;
        }

        if (CanPlaceCocoon(gridUid, grid, tile))
        {
            Spawn(builder.Cocoon, center);
            builder.NextCocoon = now + builder.CocoonCooldown;
            return BuildResult.Done;
        }

        if (CanInfect(gridUid, grid, tile, builder))
        {
            Spawn(builder.Resin, center);
            _mine.AddToColony(uid, tile);
            return BuildResult.Done;
        }

        return BuildResult.Failed;
    }

    private void Play(EntityUid uid, BMAntlionAnim anim)
    {
        RaiseNetworkEvent(new BMAntlionAnimEvent(GetNetEntity(uid), anim), Filter.Pvs(uid, entityManager: EntityManager));
    }
}

public sealed partial class BMAntlionCocoonSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<Entity<ActorComponent>> _actors = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMAntlionCocoonComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<BMAntlionCocoonComponent, DamageDealtEvent>(OnDamaged);
    }

    private void OnMapInit(EntityUid uid, BMAntlionCocoonComponent comp, MapInitEvent args)
    {
        if (comp.State == BMCocoonState.Idle && comp.AutoHatchDelay is { } delay)
            comp.AutoHatchAt ??= _timing.CurTime + TimeSpan.FromSeconds(delay.TotalSeconds * _random.NextFloat(0.8f, 1.2f));

        _appearance.SetData(uid, BMCocoonVisuals.State, comp.State);
    }

    private void OnDamaged(EntityUid uid, BMAntlionCocoonComponent comp, ref DamageDealtEvent args)
    {
        if (comp.HatchOnDamage && args.Damage.AnyPositive())
            StartHatch(uid, comp);
    }

    public void StartHatch(EntityUid uid, BMAntlionCocoonComponent comp)
    {
        if (comp.State != BMCocoonState.Idle)
            return;

        comp.State = BMCocoonState.Hatching;
        comp.AutoHatchAt = null;
        comp.HatchStart = _timing.CurTime;
        _appearance.SetData(uid, BMCocoonVisuals.State, comp.State);
        _audio.PlayPvs(comp.CrackSound, uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMAntlionCocoonComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            switch (comp.State)
            {
                case BMCocoonState.Idle:
                    if (comp.AutoHatchAt is { } deadline && now >= deadline)
                    {
                        StartHatch(uid, comp);
                        break;
                    }

                    if (now < comp.NextCheck)
                        break;
                    comp.NextCheck = now + CheckInterval;
                    _actors.Clear();
                    _lookup.GetEntitiesInRange(xform.Coordinates, comp.TriggerRange, _actors);
                    foreach (var actor in _actors)
                    {
                        if (!_mobState.IsAlive(actor.Owner))
                            continue;
                        StartHatch(uid, comp);
                        break;
                    }
                    break;

                case BMCocoonState.Hatching:
                    if (!comp.Spawned && now >= comp.HatchStart + comp.SpawnDelay)
                    {
                        comp.Spawned = true;
                        _audio.PlayPvs(comp.BurstSound, uid);
                        var mob = SpawnAtPosition(comp.Spawn, xform.Coordinates);
                        _antlion.TryScream(mob);
                    }

                    if (now >= comp.HatchStart + comp.HatchLength)
                    {
                        comp.State = BMCocoonState.Empty;
                        _appearance.SetData(uid, BMCocoonVisuals.State, comp.State);

                        if (comp.HuskLifetime is { } life)
                            EnsureComp<TimedDespawnComponent>(uid).Lifetime = (float) life.TotalSeconds;
                    }
                    break;
            }
        }
    }
}

public sealed partial class BMFleeOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;

    [DataField] public string TargetCoordinatesKey = "BMFleeCoordinates";

    [DataField] public string PathfindKey = "BMFleePathfind";

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionBuilderComponent>(owner, out var builder))
            return (false, null);

        if (_antlion.GetThreat(owner, builder) is not { } threat)
            return (false, null);

        var start = _entManager.GetComponent<TransformComponent>(owner).Coordinates;
        foreach (var point in _antlion.GetFleePoints(owner, builder, threat))
        {
            var path = await _pathfinding.GetPath(owner, start, point, 1f, cancelToken,
                _pathfinding.GetFlags(blackboard));

            if (path.Result != PathResult.Path)
                continue;

            return (true, new Dictionary<string, object>
            {
                { TargetCoordinatesKey, point },
                { PathfindKey, path },
            });
        }

        return (false, null);
    }
}

public sealed partial class BMPickSupportOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;

    private const int MaxCandidates = 3;

    [DataField] public bool OccupiedDrillOnly;

    [DataField] public string RangeKey = "BMGnawRange";

    [DataField] public string TargetKey = "Target";

    [DataField] public string TargetCoordinatesKey = "TargetCoordinates";

    [DataField] public string PathfindKey = NPCBlackboard.PathfindKey;

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionComponent>(owner, out var antlion) || !antlion.GnawSupports)
            return (false, null);

        if (!blackboard.TryGetValue<EntityCoordinates>(NPCBlackboard.OwnerCoordinates, out var coordinates, _entManager))
            return (false, null);

        var origin = _transform.ToMapCoordinates(coordinates).Position;

        var targets = new HashSet<EntityUid>();
        if (OccupiedDrillOnly)
        {
            foreach (var drill in _lookup.GetEntitiesInRange<BMMineDrillComponent>(coordinates, antlion.SupportSeekRange))
            {
                if (_antlion.IsOccupiedDrill(drill.Owner))
                    targets.Add(drill.Owner);
            }
        }
        else
        {
            foreach (var support in _lookup.GetEntitiesInRange<BMMineSupportComponent>(coordinates, antlion.SupportSeekRange))
                targets.Add(support.Owner);
            foreach (var machine in _lookup.GetEntitiesInRange<BMAntlionTargetComponent>(coordinates, antlion.SupportSeekRange))
                targets.Add(machine.Owner);
        }

        var candidates = targets
            .Where(s => _entManager.TryGetComponent<TransformComponent>(s, out var x) && (OccupiedDrillOnly || x.Anchored))
            .OrderBy(s => (_transform.GetWorldPosition(s) - origin).LengthSquared())
            .Take(MaxCandidates)
            .ToList();

        foreach (var support in candidates)
        {
            var range = _antlion.GetGnawRange(support, antlion);
            var path = await _pathfinding.GetPath(owner, support, range, cancelToken,
                flags: _pathfinding.GetFlags(blackboard));

            if (path.Result != PathResult.Path || _entManager.Deleted(support) ||
                OccupiedDrillOnly && !_antlion.IsOccupiedDrill(support))
                continue;

            return (true, new Dictionary<string, object>
            {
                { TargetKey, support },
                { TargetCoordinatesKey, new EntityCoordinates(support, Vector2.Zero) },
                { RangeKey, range },
                { PathfindKey, path },
            });
        }

        return (false, null);
    }
}

public sealed partial class BMGnawSupportOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;

    [DataField] public string TargetKey = "Target";

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var support, _entManager))
            return HTNOperatorStatus.Failed;

        return _antlion.TryGnaw(owner, support) switch
        {
            BMAntlionSystem.GnawResult.Continue => HTNOperatorStatus.Continuing,
            BMAntlionSystem.GnawResult.Done => HTNOperatorStatus.Finished,
            _ => HTNOperatorStatus.Failed,
        };
    }
}

public sealed partial class BMPickBuildSpotOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;

    [DataField] public string TargetCoordinatesKey = "BMBuildCoordinates";

    [DataField] public string PathfindKey = "BMBuildPathfind";

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionBuilderComponent>(owner, out var builder))
            return (false, null);

        if (_antlion.GetThreat(owner, builder) != null)
            return (false, null);

        var start = _entManager.GetComponent<TransformComponent>(owner).Coordinates;
        foreach (var spot in _antlion.GetBuildSpots(owner, builder))
        {
            var path = await _pathfinding.GetPath(owner, start, spot, 1f, cancelToken,
                _pathfinding.GetFlags(blackboard));

            if (path.Result != PathResult.Path)
                continue;

            return (true, new Dictionary<string, object>
            {
                { TargetCoordinatesKey, spot },
                { PathfindKey, path },
            });
        }

        return (false, null);
    }
}

public sealed partial class BMBuildOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;

    [DataField] public string TargetCoordinatesKey = "BMBuildCoordinates";

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityCoordinates>(TargetCoordinatesKey, out var spot, _entManager))
            return HTNOperatorStatus.Failed;

        return _antlion.TryBuild(owner, spot) switch
        {
            BMAntlionSystem.BuildResult.Continue => HTNOperatorStatus.Continuing,
            BMAntlionSystem.BuildResult.Done => HTNOperatorStatus.Finished,
            _ => HTNOperatorStatus.Failed,
        };
    }
}

public sealed partial class BMDragCarryOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;

    [DataField] public string TargetCoordinatesKey = "BMDragCoreCoordinates";

    [DataField] public string PathfindKey = "BMDragCorePathfind";

    [DataField] public string RangeKey = "BMDragDropRange";

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger) ||
            !_antlion.IsDragging(owner, dragger, out _))
            return (false, null);

        if (_antlion.GetColonyCore(owner) is not { } core)
            return (false, null);

        var target = new EntityCoordinates(core, Vector2.Zero);
        var range = Math.Max(0.5f, dragger.DropRange - 0.5f);
        var effects = new Dictionary<string, object>
        {
            { TargetCoordinatesKey, target },
            { RangeKey, range },
        };

        if (_antlion.AtCore(owner, dragger, core))
            return (true, effects);

        var start = _entManager.GetComponent<TransformComponent>(owner).Coordinates;
        var path = await _pathfinding.GetPath(owner, start, target, range, cancelToken,
            _pathfinding.GetFlags(blackboard));

        if (path.Result != PathResult.Path)
            return (false, null);

        effects[PathfindKey] = path;
        return (true, effects);
    }
}

public sealed partial class BMDragTunnelOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;

    public override Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var valid = _entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger) &&
                    _antlion.IsDragging(owner, dragger, out _) && _antlion.GetColonyCore(owner) != null;
        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((valid, null));
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger) ||
            !_antlion.IsDragging(owner, dragger, out _) || _antlion.GetColonyCore(owner) is not { } core)
            return HTNOperatorStatus.Failed;

        if (_antlion.AtCore(owner, dragger, core))
            return HTNOperatorStatus.Finished;

        if (_antlion.UpdateTunnel(owner, dragger, core))
            return HTNOperatorStatus.Continuing;

        _antlion.Release(owner, dragger);
        return HTNOperatorStatus.Failed;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger))
            _antlion.StopTunnel(owner, dragger);
    }
}

public sealed partial class BMDragReleaseOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger) ||
            _antlion.GetColonyCore(owner) is not { } core || !_antlion.AtCore(owner, dragger, core))
            return HTNOperatorStatus.Failed;

        _antlion.DropAtCore(owner, dragger);
        return HTNOperatorStatus.Finished;
    }
}

public sealed partial class BMPickDragVictimOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;

    private const int MaxCandidates = 3;

    [DataField] public string TargetKey = "BMDragVictim";

    [DataField] public string TargetCoordinatesKey = "BMDragVictimCoordinates";

    [DataField] public string PathfindKey = "BMDragVictimPathfind";

    [DataField] public string RangeKey = "BMDragGrabRange";

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger) ||
            _antlion.GetColonyCore(owner) is not { } core)
            return (false, null);

        foreach (var victim in _antlion.GetDragVictims(owner, dragger, core).Take(MaxCandidates))
        {
            var path = await _pathfinding.GetPath(owner, victim, dragger.GrabRange, cancelToken,
                flags: _pathfinding.GetFlags(blackboard));

            if (path.Result != PathResult.Path || _entManager.Deleted(victim))
                continue;

            return (true, new Dictionary<string, object>
            {
                { TargetKey, victim },
                { TargetCoordinatesKey, new EntityCoordinates(victim, Vector2.Zero) },
                { RangeKey, dragger.GrabRange },
                { PathfindKey, path },
            });
        }

        return (false, null);
    }
}

public sealed partial class BMDragGrabOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private BMAntlionSystem _antlion = default!;

    [DataField] public string TargetKey = "BMDragVictim";

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<BMAntlionDraggerComponent>(owner, out var dragger) ||
            !blackboard.TryGetValue<EntityUid>(TargetKey, out var victim, _entManager))
            return HTNOperatorStatus.Failed;

        return _antlion.TryGrab(owner, dragger, victim) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }
}
