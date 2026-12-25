using Content.Server._BlackM.SpawnEffects;
using Content.Shared._BlackM.Zombies;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using System.Linq;
using Content.Shared._BlackM.ZenRift;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Random.Helpers;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.ZenRift;

public sealed partial class ZenRiftSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedJobSystem _job = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public static readonly ProtoId<DepartmentPrototype>[] SecurityDepartments = { "Security" };

    private static readonly TimeSpan NavigatorInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextNavigatorUpdate;
    private readonly List<ZenRiftMarker> _markers = new();
    private readonly HashSet<EntityUid> _recipients = new();
    private readonly HashSet<EntityCoordinates> _reservedSpawnTiles = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZenRiftComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ZenRiftComponent, ExaminedEvent>(OnExamined);

        SubscribeLocalEvent<ZenRiftSpawnedComponent, MobStateChangedEvent>(OnSpawnedMobState);

        SubscribeLocalEvent<ZenRiftNavigatorComponent, PlayerDetachedEvent>(OnNavigatorDetached);
        SubscribeLocalEvent<ZenRiftNavigatorComponent, MobStateChangedEvent>(OnNavigatorMobState);
    }

    #region Public API

    public void Configure(EntityUid uid, EntityUid? rule, int? budget = null, TimeSpan? openDelay = null,
        ZenRiftComponent? rift = null)
    {
        if (!Resolve(uid, ref rift))
            return;

        rift.Rule = rule;
        if (budget != null)
            rift.SpawnBudget = Math.Max(1, budget.Value);

        if (openDelay != null && rift.Phase == ZenRiftPhase.Opening)
        {
            rift.OpenDuration = openDelay.Value;
            SetPhase(uid, rift, ZenRiftPhase.Opening, openDelay.Value);
        }
    }

    public void ForceClose(EntityUid uid, ZenRiftComponent? rift = null)
    {
        if (!Resolve(uid, ref rift, false))
            return;

        Finish(uid, rift);
    }

    public bool IsActiveSecurity(EntityUid mob)
    {
        if (TerminatingOrDeleted(mob) || HasComp<GhostComponent>(mob) || !HasComp<ActorComponent>(mob))
            return false;

        if (_mobState.IsIncapacitated(mob))
            return false;

        if (!_mind.TryGetMind(mob, out var mindId, out var mind) || mind.OwnedEntity != mob)
            return false;

        if (!_job.MindTryGetJobId(mindId, out var job) || job == null)
            return false;

        foreach (var deptId in SecurityDepartments)
        {
            if (_proto.TryIndex(deptId, out var dept) && dept.Roles.Contains(job.Value))
                return true;
        }

        return false;
    }

    public bool IsThreat(EntityUid mob)
    {
        return !TerminatingOrDeleted(mob) && !_mobState.IsIncapacitated(mob);
    }

    #endregion

    #region Events

    private void OnMapInit(Entity<ZenRiftComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Grid = Transform(ent).GridUid;
        SetPhase(ent, ent.Comp, ZenRiftPhase.Opening, ent.Comp.OpenDuration);
        _audio.PlayPvs(ent.Comp.OpenSound, ent);
    }

    private void OnExamined(Entity<ZenRiftComponent> ent, ref ExaminedEvent args)
    {
        var key = ent.Comp.Phase switch
        {
            ZenRiftPhase.Opening => "zen-rift-examine-opening",
            ZenRiftPhase.Active => "zen-rift-examine-active",
            _ => "zen-rift-examine-closing",
        };

        args.PushMarkup(Loc.GetString(key));
    }

    private void OnSpawnedMobState(Entity<ZenRiftSpawnedComponent> ent, ref MobStateChangedEvent args)
    {
        if (ent.Comp.Neutralized || args.NewMobState == MobState.Alive)
            return;

        ent.Comp.Neutralized = true;

        if (ent.Comp.Rule is { } rule && Exists(rule))
        {
            var ev = new ZenRiftMobNeutralizedEvent(ent);
            RaiseLocalEvent(rule, ref ev);
        }
    }

    private void OnNavigatorDetached(Entity<ZenRiftNavigatorComponent> ent, ref PlayerDetachedEvent args)
    {
        RemCompDeferred<ZenRiftNavigatorComponent>(ent);
    }

    private void OnNavigatorMobState(Entity<ZenRiftNavigatorComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            RemCompDeferred<ZenRiftNavigatorComponent>(ent);
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        _reservedSpawnTiles.Clear();
        var query = EntityQueryEnumerator<ZenRiftComponent>();
        while (query.MoveNext(out var uid, out var rift))
        {
            if (EntityManager.IsQueuedForDeletion(uid))
                continue;

            rift.AliveMobs.RemoveWhere(m => !IsThreat(m));

            switch (rift.Phase)
            {
                case ZenRiftPhase.Opening:
                    if (now >= rift.PhaseEnd)
                        Activate(uid, rift, now);
                    break;

                case ZenRiftPhase.Active:
                    if (now >= rift.PhaseEnd)
                    {
                        BeginClosing(uid, rift);
                        break;
                    }

                    if (rift.Spawned < rift.SpawnBudget && now >= rift.NextSpawn)
                    {
                        SpawnBatch(uid, rift, now);
                        rift.NextSpawn = now + RandomInterval(rift);
                    }
                    break;

                case ZenRiftPhase.Closing:
                    if (now >= rift.PhaseEnd)
                        Finish(uid, rift);
                    break;
            }
        }

        if (now < _nextNavigatorUpdate)
            return;

        _nextNavigatorUpdate = now + NavigatorInterval;
        UpdateNavigators();
    }

    #region Lifecycle

    private void SetPhase(EntityUid uid, ZenRiftComponent rift, ZenRiftPhase phase, TimeSpan duration)
    {
        var now = _timing.CurTime;
        rift.Phase = phase;
        rift.PhaseEnd = now + duration;

        var visuals = EnsureComp<ZenRiftVisualsComponent>(uid);
        visuals.Phase = phase;
        visuals.PhaseStart = now;
        visuals.PhaseDuration = duration;
        Dirty(uid, visuals);
    }

    private void Activate(EntityUid uid, ZenRiftComponent rift, TimeSpan now)
    {
        SetPhase(uid, rift, ZenRiftPhase.Active, rift.ActiveDuration);
        rift.NextSpawn = now;

        if (rift.Rule is { } rule && Exists(rule))
        {
            var ev = new ZenRiftActivatedEvent(uid);
            RaiseLocalEvent(rule, ref ev);
        }
    }

    private void BeginClosing(EntityUid uid, ZenRiftComponent rift)
    {
        if (rift.Phase == ZenRiftPhase.Closing)
            return;

        SetPhase(uid, rift, ZenRiftPhase.Closing, rift.CloseDuration);
        _audio.PlayPvs(rift.CloseSound, uid);
    }

    private void Finish(EntityUid uid, ZenRiftComponent rift)
    {
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            return;

        if (rift.Rule is { } rule && Exists(rule))
        {
            var ev = new ZenRiftClosedEvent(uid, rift.Spawned);
            RaiseLocalEvent(rule, ref ev);
        }

        QueueDel(uid);
    }

    private TimeSpan RandomInterval(ZenRiftComponent rift)
    {
        var min = rift.MinSpawnInterval.TotalSeconds;
        var max = Math.Max(min, rift.MaxSpawnInterval.TotalSeconds);
        return TimeSpan.FromSeconds(_random.NextDouble(min, max));
    }

    private void SpawnBatch(EntityUid uid, ZenRiftComponent rift, TimeSpan now)
    {
        if (rift.Mobs.Count == 0)
            return;

        var count = _random.Next(rift.MinBatch, rift.MaxBatch + 1);
        count = Math.Min(count, rift.SpawnBudget - rift.Spawned);
        count = Math.Min(count, rift.MaxAlive - rift.AliveMobs.Count);
        var spawnedAny = false;

        for (var i = 0; i < count; i++)
        {
            if (rift.Phase != ZenRiftPhase.Active || EntityManager.IsQueuedForDeletion(uid) ||
                !TryGetSpawnCoordinates(uid, rift, out var coords))
                break;

            if (!_reservedSpawnTiles.Add(coords) || !IsSpawnLocationSafe(uid, rift, coords))
                continue;

            var origin = GetNetCoordinates(Transform(uid).Coordinates);
            var proto = _random.Pick(rift.Mobs);
            var overrides = new ComponentRegistry
            {
                ["MobSpawnZap"] = new(new MobSpawnZapComponent { Suppressed = true }),
            };
            var mob = SpawnAttachedTo(proto.Id, coords, overrides);
            if (rift.SpawnEmergenceDuration > TimeSpan.Zero)
            {
                var emerging = EnsureComp<XenEmergingComponent>(mob);
                emerging.FlightOrigin = origin;
                emerging.RiseDuration = rift.SpawnEmergenceDuration;
                emerging.EndTime = now + emerging.RiseDuration;
                Dirty(mob, emerging);
            }

            var tag = EnsureComp<ZenRiftSpawnedComponent>(mob);
            tag.Rift = uid;
            tag.Rule = rift.Rule;
            rift.Spawned++;
            rift.AliveMobs.Add(mob);
            spawnedAny = true;

            if (rift.Rule is { } rule && Exists(rule))
            {
                var ev = new ZenRiftMobSpawnedEvent(uid, mob);
                RaiseLocalEvent(rule, ref ev);
            }
        }

        if (spawnedAny)
            _audio.PlayPvs(rift.SpawnSound, uid);

        if (spawnedAny && rift.Spawned >= rift.SpawnBudget)
        {
            var lingerEnd = now + rift.LingerDuration;
            if (lingerEnd < rift.PhaseEnd)
                rift.PhaseEnd = lingerEnd;
        }
    }

    private bool TryGetSpawnCoordinates(EntityUid uid, ZenRiftComponent rift, out EntityCoordinates coords)
    {
        coords = default;
        if (rift.Grid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            Transform(uid).GridUid != gridUid ||
            !_transform.TryGetGridTilePosition(uid, out var origin, grid))
            return false;

        var radius = Math.Max(1, rift.SpawnRadius);
        var candidates = new List<EntityCoordinates>();
        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var tile = origin + new Vector2i(dx, dy);
                var candidate = _map.GridTileToLocal(gridUid, grid, tile);
                if (!_reservedSpawnTiles.Contains(candidate) && IsSpawnLocationSafe(uid, rift, candidate))
                    candidates.Add(candidate);
            }
        }

        if (candidates.Count == 0)
            return false;

        coords = _random.Pick(candidates);
        return true;
    }

    private bool IsSpawnLocationSafe(EntityUid uid, ZenRiftComponent rift, EntityCoordinates coords)
    {
        if (rift.Grid is not { } gridUid || coords.EntityId != gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid) ||
            Transform(uid).GridUid != gridUid ||
            !_transform.TryGetGridTilePosition(uid, out var origin, grid) ||
            !coords.IsValid(EntityManager))
            return false;

        var tile = _map.LocalToTile(gridUid, grid, coords);
        var offset = tile - origin;
        var radius = Math.Max(1, rift.SpawnRadius);
        if (offset == Vector2i.Zero || Math.Abs(offset.X) > radius || Math.Abs(offset.Y) > radius ||
            !_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) ||
            tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
            return false;

        return _interaction.InRangeUnobstructed(uid, coords, range: (radius * MathF.Sqrt(2f) + 1f) * grid.TileSize) &&
               !_lookup.AnyEntitiesIntersecting(coords, LookupFlags.Static | LookupFlags.Dynamic) &&
               _lookup.GetEntitiesInRange<MobStateComponent>(coords, 0.55f, LookupFlags.Uncontained).Count == 0;
    }

    #endregion

    #region Navigator

    private void UpdateNavigators()
    {
        _markers.Clear();
        _recipients.Clear();

        var riftQuery = EntityQueryEnumerator<ZenRiftComponent, TransformComponent>();
        while (riftQuery.MoveNext(out var uid, out var rift, out var xform))
        {
            var map = _transform.GetMapCoordinates(uid, xform);
            if (map.MapId == MapId.Nullspace)
                continue;

            var color = rift.Phase switch
            {
                ZenRiftPhase.Opening => rift.OpeningColor,
                ZenRiftPhase.Active => rift.ActiveColor,
                _ => rift.ClosingColor,
            };

            _markers.Add(new ZenRiftMarker(GetNetEntity(uid), map.Position, map.MapId, GetNetEntity(xform.GridUid), color));
        }

        if (_markers.Count > 0)
        {
            var actors = EntityQueryEnumerator<ActorComponent, MobStateComponent>();
            while (actors.MoveNext(out var mob, out _, out _))
            {
                if (!IsActiveSecurity(mob))
                    continue;

                _recipients.Add(mob);
                var nav = EnsureComp<ZenRiftNavigatorComponent>(mob);
                if (nav.Markers.SequenceEqual(_markers))
                    continue;

                nav.Markers = new List<ZenRiftMarker>(_markers);
                Dirty(mob, nav);
            }
        }

        var navs = EntityQueryEnumerator<ZenRiftNavigatorComponent>();
        while (navs.MoveNext(out var uid, out _))
        {
            if (!_recipients.Contains(uid))
                RemCompDeferred<ZenRiftNavigatorComponent>(uid);
        }
    }

    #endregion
}
