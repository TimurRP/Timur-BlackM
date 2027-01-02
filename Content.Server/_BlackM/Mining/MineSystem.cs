using System.Linq;
using System.Numerics;
using Content.Server.Administration;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.Administration;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Camera;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Parallax;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Content.Shared._BlackM.Mining;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Console;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Mining;

public sealed partial class BMMineSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private Content.Shared.NPC.Systems.NpcFactionSystem _faction = default!;
    [Dependency] private Content.Shared.Stacks.SharedStackSystem _stack = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMMineStationComponent, StationPostInitEvent>(OnStationPostInit);
        SubscribeLocalEvent<BMMineStationComponent, ComponentShutdown>(OnStationShutdown);

        SubscribeLocalEvent<BMMineEntranceComponent, ActivateInWorldEvent>(OnEntranceActivate);
        SubscribeLocalEvent<BMMineEntranceComponent, GetVerbsEvent<AlternativeVerb>>(OnEntranceVerbs);
        SubscribeLocalEvent<BMMineEntranceComponent, BMMineTravelDoAfterEvent>(OnTravelDoAfter);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        InitializeCollapse();
        InitializeCage();
        InitializeKits();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateCollapse();
        UpdateCages();
    }

    private void OnStationPostInit(Entity<BMMineStationComponent> ent, ref StationPostInitEvent args)
    {
        if (ent.Comp.Mine != null && Exists(ent.Comp.Mine))
            return;

        var seed = ent.Comp.Seed != 0 ? ent.Comp.Seed : _random.Next(1, int.MaxValue);

        EntityUid? mine;
        try
        {
            mine = GenerateMine(ent, seed);
        }
        catch (Exception e)
        {
            Log.Error($"Mine generation failed for {ToPrettyString(ent)} with seed {seed}: {e}");
            return;
        }

        if (mine == null)
            return;

        ent.Comp.Mine = mine;

        var entrance = PlaceEntrance(ent, args.Station);
        if (entrance == null)
        {
            var total = 0;
            var all = AllEntityQuery<BMMineEntranceComponent, TransformComponent>();
            while (all.MoveNext(out var uid, out var comp, out var xform))
            {
                if (!comp.Down)
                    continue;
                total++;
                Log.Warning($"Mapped mine entrance {ToPrettyString(uid)} skipped: grid {ToPrettyString(xform.GridUid)}, owner {ToPrettyString(xform.GridUid is { } g ? _station.GetOwningStation(g) : null)}, map {ToPrettyString(xform.MapUid)}.");
            }

            Log.Warning($"No mine entrance found for {ToPrettyString(ent)} ({total} on all maps). It will be linked on first use, or use 'bmmine entrance'.");
            return;
        }

        LinkEntrance(ent, entrance.Value);
    }

    public void LinkEntrance(Entity<BMMineStationComponent> station, EntityUid entrance)
    {
        station.Comp.EntranceEntity = entrance;
        if (TryComp<BMMineEntranceComponent>(entrance, out var comp))
        {
            comp.Down = true;
            comp.Mine = station.Comp.Mine;
        }

        if (station.Comp.Mine is { } mine && TryComp<BMMineMapComponent>(mine, out var mineComp))
            mineComp.Entrance = entrance;
    }

    private void EnsureLinked(Entity<BMMineEntranceComponent> ent)
    {
        if (!ent.Comp.Down)
            return;

        if (ent.Comp.Mine is { } current && !TerminatingOrDeleted(current) && HasComp<BMMineMapComponent>(current))
            return;

        var xform = Transform(ent);
        if (HasComp<BMMineMapComponent>(xform.MapUid))
            return;

        Entity<BMMineStationComponent>? station = null;
        if (xform.GridUid is { } grid && _station.GetOwningStation(grid) is { } owner &&
            TryComp<BMMineStationComponent>(owner, out var ownerComp))
            station = new Entity<BMMineStationComponent>(owner, ownerComp);

        if (station == null)
        {
            var query = EntityQueryEnumerator<BMMineStationComponent>();
            while (query.MoveNext(out var uid, out var comp))
            {
                station = new Entity<BMMineStationComponent>(uid, comp);
                if (comp.Mine != null)
                    break;
            }
        }

        if (station == null)
        {
            if ((xform.GridUid ?? xform.MapUid) is not { } host)
                return;

            station = new Entity<BMMineStationComponent>(host, EnsureComp<BMMineStationComponent>(host));
        }

        var s = station.Value;
        if (s.Comp.Mine is not { } mine || TerminatingOrDeleted(mine))
        {
            var seed = s.Comp.Seed != 0 ? s.Comp.Seed : _random.Next(1, int.MaxValue);
            try
            {
                s.Comp.Mine = GenerateMine(s, seed);
            }
            catch (Exception e)
            {
                Log.Error($"Mine generation failed for {ToPrettyString(s)} with seed {seed}: {e}");
                s.Comp.Mine = null;
            }

            if (s.Comp.Mine == null)
                return;
        }

        LinkEntrance(s, ent);
        Log.Info($"Mine entrance {ToPrettyString(ent)} linked on use to {ToPrettyString(s)}.");
    }

    private void OnStationShutdown(Entity<BMMineStationComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Mine is { } mine && !TerminatingOrDeleted(mine))
            QueueDel(mine);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        var query = EntityQueryEnumerator<BMMineMapComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            QueueDel(uid);
        }
    }

    private void OnEntranceActivate(Entity<BMMineEntranceComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = TryStartTravel(ent, args.User);
    }

    private void OnEntranceVerbs(Entity<BMMineEntranceComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Down ? "bm-mine-verb-down" : "bm-mine-verb-up"),
            Priority = 5,
            Act = () => TryStartTravel(ent, user),
        });

        if (!HasComp<BMMineCageComponent>(ent))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("bm-mine-verb-send-cargo"),
            Priority = 4,
            Act = () => TrySendCargo(ent, user),
        });
    }

    private bool TrySendCargo(Entity<BMMineEntranceComponent> ent, EntityUid user)
    {
        EnsureLinked(ent);
        if (!TryComp<BMMineCageComponent>(ent, out var cage))
            return false;

        if (GetPartner(ent) is not { } partner)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-no-mine"), ent, user);
            return false;
        }

        if (cage.Phase == BMCagePhase.Boarding && cage.Partner == partner)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-cargo-loading"), ent, user);
            return true;
        }

        var partnerCage = Comp<BMMineCageComponent>(partner);
        if (cage.Phase != BMCagePhase.Parked || cage.ReservedBy != null ||
            partnerCage.Phase != BMCagePhase.Parked || partnerCage.ReservedBy != null)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-cage-busy"), ent, user);
            return false;
        }

        GetCargoCandidates(ent, cage);
        if (_cargoCandidates.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-cargo-empty"), ent, user);
            return false;
        }

        cage.Partner = partner;
        cage.Riders.Clear();
        partnerCage.ReservedBy = ent;
        SetCagePhase(ent, cage, BMCagePhase.Boarding, cage.BoardingTime);
        _popup.PopupEntity(Loc.GetString("bm-mine-cargo-sent", ("count", _cargoCandidates.Count)), ent, user);

        if (ent.Comp.Sound != null)
            _audio.PlayPvs(ent.Comp.Sound, ent);

        return true;
    }

    private bool TryStartTravel(Entity<BMMineEntranceComponent> ent, EntityUid user)
    {
        if (!CanRide(user))
            return false;

        EnsureLinked(ent);

        if (TryComp<BMMineCageComponent>(ent, out var cage))
            return TryBoard(ent, cage, user);

        if (GetDestination(ent) == null)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-no-mine"), ent, user);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new BMMineTravelDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            DistanceThreshold = 2f,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        if (ent.Comp.Sound != null)
            _audio.PlayPvs(ent.Comp.Sound, ent);

        return true;
    }

    private void OnTravelDoAfter(Entity<BMMineEntranceComponent> ent, ref BMMineTravelDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var user = args.User;

        if (GetDestination(ent) is not { } dest)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-no-mine"), ent, user);
            return;
        }

        TeleportWithPulled(user, dest);

        if (ent.Comp.Sound != null)
            _audio.PlayPvs(ent.Comp.Sound, user);
    }

    private EntityCoordinates? GetDestination(Entity<BMMineEntranceComponent> ent)
    {
        if (ent.Comp.Down)
        {
            if (ent.Comp.Mine is not { } mapUid || !TryComp<BMMineMapComponent>(mapUid, out var mine) ||
                !TryComp<MapGridComponent>(mapUid, out var grid))
                return null;

            return mine.Exit is { } exit && !TerminatingOrDeleted(exit) ? FindLandingSpace(mapUid, grid, mine) : null;
        }

        var mapEnt = Transform(ent).MapUid;
        if (mapEnt == null || !TryComp<BMMineMapComponent>(mapEnt, out var here) || here.Entrance is not { } entrance ||
            TerminatingOrDeleted(entrance))
            return null;

        var xform = Transform(entrance);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var stationGrid))
            return xform.Coordinates;

        var center = _maps.TileIndicesFor(gridUid, stationGrid, xform.Coordinates);
        var ring = new List<Vector2i>();
        for (var r = 2; r <= 3 && ring.Count == 0; r++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                        continue;

                    var tile = center + new Vector2i(dx, dy);
                    if (IsTileFree(gridUid, stationGrid, tile))
                        ring.Add(tile);
                }
            }
        }

        if (ring.Count == 0)
            return xform.Coordinates;

        ring.Sort((a, b) => a.Y.CompareTo(b.Y));
        return _maps.GridTileToLocal(gridUid, stationGrid, ring[0]);
    }

    public void TeleportWithPulled(EntityUid user, EntityCoordinates dest)
    {
        if (TryComp<BuckleComponent>(user, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((user, buckle), null);

        if (TryComp<PullableComponent>(user, out var userPullable) && userPullable.BeingPulled)
            _pulling.TryStopPull(user, userPullable);

        EntityUid? pulled = null;
        if (_pulling.GetPulling(user) is { } p && TryComp<PullableComponent>(p, out var pullable))
        {
            pulled = p;
            _pulling.TryStopPull(p, pullable);

            if (TryComp<BuckleComponent>(p, out var pulledBuckle) && pulledBuckle.Buckled)
                _buckle.Unbuckle((p, pulledBuckle), null);
        }

        Place(user, dest);

        if (pulled is { } target && !TerminatingOrDeleted(target))
        {
            Place(target, dest);
            _pulling.TryStartPull(user, target);
        }
    }

    private void Place(EntityUid uid, EntityCoordinates dest)
    {
        _transforms.SetCoordinates(uid, dest);
        _transforms.AttachToGridOrMap(uid);
        if (TryComp<PhysicsComponent>(uid, out var body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
    }

    public EntityCoordinates? FindLandingSpace(EntityUid mapUid, MapGridComponent grid, BMMineMapComponent mine)
    {
        var center = Comp<BMMineLandingLayoutComponent>(mapUid).Center;
        var free = new List<Vector2i>();
        for (var dx = -mine.LandingRadius; dx <= mine.LandingRadius; dx++)
        {
            for (var dy = -mine.LandingRadius; dy <= mine.LandingRadius; dy++)
            {
                var tile = center + new Vector2i(dx, dy);
                if (tile != mine.Landing && IsTileFree(mapUid, grid, tile))
                    free.Add(tile);
            }
        }

        return free.Count == 0 ? null : _maps.GridTileToLocal(mapUid, grid, _random.Pick(free));
    }

    public bool IsTileFree(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (!_maps.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return false;

        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (TryComp<PhysicsComponent>(ent, out var body) && body.CanCollide && body.Hard)
                return false;
        }

        return true;
    }
}

public sealed partial class BMMineSystem
{
    private const int MaxEntranceSamples = 3000;
    private const int GoodCandidatesWanted = 24;

    private EntityUid? PlaceEntrance(Entity<BMMineStationComponent> ent, Entity<StationDataComponent> station)
    {
        // StationPostInit runs while mapped grids, cages and markers can still be paused.
        var stationMaps = new HashSet<EntityUid>();
        var memberQuery = AllEntityQuery<StationMemberComponent, TransformComponent>();
        while (memberQuery.MoveNext(out var member, out var memberXform))
        {
            if (member.Station == station.Owner && memberXform.MapUid is { } m)
                stationMaps.Add(m);
        }

        var owned = new List<EntityUid>();
        var sameMap = new List<EntityUid>();
        var mappedQuery = AllEntityQuery<BMMineEntranceComponent, TransformComponent>();
        while (mappedQuery.MoveNext(out var uid, out var entrance, out var xform))
        {
            if (!entrance.Down || entrance.Mine != null || HasComp<BMMineMapComponent>(xform.MapUid))
                continue;

            var owner = xform.GridUid is { } grid ? _station.GetOwningStation(grid) : null;
            if (owner == station.Owner)
                owned.Add(uid);
            else if (owner == null && xform.MapUid is { } map && stationMaps.Contains(map))
                sameMap.Add(uid);
        }

        var mapped = owned.Count > 0 ? owned : sameMap;
        if (mapped.Count > 0)
        {
            var markerQuery = AllEntityQuery<BMMineEntranceMarkerComponent, TransformComponent>();
            while (markerQuery.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid is { } map && stationMaps.Contains(map))
                    QueueDel(uid);
            }

            var chosenMapped = _random.Pick(mapped);
            foreach (var uid in mapped)
            {
                if (uid != chosenMapped)
                    QueueDel(uid);
            }

            Log.Info($"Mine entrance: using mapped {ToPrettyString(chosenMapped)} ({mapped.Count} on map).");
            return chosenMapped;
        }

        var markers = new List<EntityCoordinates>();
        var toDelete = new List<EntityUid>();
        var query = AllEntityQuery<BMMineEntranceMarkerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is not { } map || !stationMaps.Contains(map))
                continue;

            markers.Add(xform.Coordinates);
            toDelete.Add(uid);
        }

        foreach (var uid in toDelete)
        {
            QueueDel(uid);
        }

        if (markers.Count > 0)
        {
            var spot = _random.Pick(markers);
            Log.Info($"Mine entrance placed on mapper marker ({markers.Count} markers).");
            return SpawnAtPosition(ent.Comp.Entrance, spot);
        }

        if (!ent.Comp.AutoPlaceEntrance)
            return null;

        if (_station.GetLargestGrid((station.Owner, station.Comp)) is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return null;

        var tiles = new List<Vector2i>();
        foreach (var tileRef in _maps.GetAllTiles(gridUid, gridComp))
        {
            tiles.Add(tileRef.GridIndices);
        }

        if (tiles.Count == 0)
            return null;

        _random.Shuffle(tiles);

        var preferred = new HashSet<string>(ent.Comp.PreferredEntranceTiles);
        var good = new List<Vector2i>();
        var goodPreferred = new List<Vector2i>();
        var samples = Math.Min(tiles.Count, MaxEntranceSamples);

        for (var i = 0; i < samples; i++)
        {
            var center = tiles[i];
            if (!IsGoodEntranceSpot(gridUid, gridComp, center, ent.Comp.EntranceDoorClearance, ent.Comp.EntranceHalfSize))
                continue;

            if (preferred.Count > 0 && _maps.TryGetTileRef(gridUid, gridComp, center, out var centerRef) &&
                preferred.Contains(_tiles[centerRef.Tile.TypeId].ID))
            {
                goodPreferred.Add(center);
            }
            else
            {
                good.Add(center);
            }

            if (goodPreferred.Count >= GoodCandidatesWanted / 2 || good.Count + goodPreferred.Count >= GoodCandidatesWanted)
                break;
        }

        var pool = goodPreferred.Count > 0 ? goodPreferred : good;
        if (pool.Count == 0)
            return null;

        var chosen = _random.Pick(pool);
        Log.Info($"Mine entrance auto-placed at {chosen} on {ToPrettyString(gridUid)} ({pool.Count} candidates).");
        return SpawnAtPosition(ent.Comp.Entrance, _maps.GridTileToLocal(gridUid, gridComp, chosen));
    }

    private bool IsGoodEntranceSpot(EntityUid gridUid, MapGridComponent grid, Vector2i center, int doorClearance, int half)
    {
        half = Math.Max(1, half);

        for (var dx = -half; dx <= half; dx++)
        {
            for (var dy = -half; dy <= half; dy++)
            {
                if (!IsTileFree(gridUid, grid, center + new Vector2i(dx, dy)))
                    return false;
            }
        }

        var ring = half + 1;
        var passable = 0;
        var total = 0;
        for (var dx = -ring; dx <= ring; dx++)
        {
            for (var dy = -ring; dy <= ring; dy++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring)
                    continue;

                total++;
                var tile = center + new Vector2i(dx, dy);
                if (!_maps.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
                    return false;

                if (IsTileFree(gridUid, grid, tile))
                    passable++;
            }
        }

        if (passable * 4 < total * 3)
            return false;

        var r = Math.Max(ring, doorClearance + half);
        for (var dx = -r; dx <= r; dx++)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                foreach (var anchored in _maps.GetAnchoredEntities(gridUid, grid, center + new Vector2i(dx, dy)))
                {
                    if (HasComp<DoorComponent>(anchored) || HasComp<BMMineEntranceComponent>(anchored))
                        return false;
                }
            }
        }

        return true;
    }
}

public sealed partial class BMMineSystem
{
    private readonly List<(EntityUid Uid, BMMineCageComponent Cage)> _cageDue = new();

    private void InitializeCage()
    {
        SubscribeLocalEvent<BMMineEntranceComponent, MapInitEvent>(OnEntranceMapInit);
        SubscribeLocalEvent<BMMineCageComponent, ComponentShutdown>(OnCageShutdown);
    }

    private void OnEntranceMapInit(Entity<BMMineEntranceComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Overlay is not { } overlay)
            return;

        SpawnAttachedTo(overlay, new EntityCoordinates(ent, Vector2.Zero));
    }

    private void OnCageShutdown(Entity<BMMineCageComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Partner is { } partner && TryComp<BMMineCageComponent>(partner, out var other) &&
            other.ReservedBy == ent.Owner)
            other.ReservedBy = null;

        foreach (var rider in ent.Comp.Riders)
        {
            if (!TerminatingOrDeleted(rider))
                RemComp<BMMineRiderComponent>(rider);
        }

        ent.Comp.Riders.Clear();

        foreach (var item in ent.Comp.Cargo)
        {
            if (!TerminatingOrDeleted(item))
                RemComp<BMMineRiderComponent>(item);
        }

        ent.Comp.Cargo.Clear();
    }

    private EntityUid? GetPartner(Entity<BMMineEntranceComponent> ent)
    {
        EntityUid? partner = null;
        if (ent.Comp.Down)
        {
            if (ent.Comp.Mine is { } mapUid && TryComp<BMMineMapComponent>(mapUid, out var mine))
                partner = mine.Exit;
        }
        else if (Transform(ent).MapUid is { } mapUid && TryComp<BMMineMapComponent>(mapUid, out var here))
        {
            partner = here.Entrance;
        }

        if (partner is not { } p || TerminatingOrDeleted(p) || !HasComp<BMMineCageComponent>(p))
            return null;

        return p;
    }

    private bool TryBoard(Entity<BMMineEntranceComponent> ent, BMMineCageComponent cage, EntityUid user)
    {
        if (HasComp<BMMineRiderComponent>(user) || !CanRide(user))
            return false;

        if (GetPartner(ent) is not { } partner)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-no-mine"), ent, user);
            return false;
        }

        if (cage.Phase == BMCagePhase.Boarding && cage.Partner == partner)
        {
            if (cage.Riders.Count >= cage.Slots.Count)
            {
                _popup.PopupEntity(Loc.GetString("bm-mine-cage-full"), ent, user);
                return false;
            }

            AddRiders(ent, cage, user);
            return true;
        }

        var partnerCage = Comp<BMMineCageComponent>(partner);
        if (cage.Phase != BMCagePhase.Parked || cage.ReservedBy != null ||
            partnerCage.Phase != BMCagePhase.Parked || partnerCage.ReservedBy != null)
        {
            _popup.PopupEntity(Loc.GetString("bm-mine-cage-busy"), ent, user);
            return false;
        }

        cage.Partner = partner;
        cage.Riders.Clear();
        partnerCage.ReservedBy = ent;
        SetCagePhase(ent, cage, BMCagePhase.Boarding, cage.BoardingTime);
        AddRiders(ent, cage, user);

        if (ent.Comp.Sound != null)
            _audio.PlayPvs(ent.Comp.Sound, ent);

        return true;
    }

    private void AddRiders(EntityUid end, BMMineCageComponent cage, EntityUid user)
    {
        if (TryComp<BuckleComponent>(user, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((user, buckle), null);

        if (TryComp<PullableComponent>(user, out var userPullable) && userPullable.BeingPulled)
            _pulling.TryStopPull(user, userPullable);

        EntityUid? pulled = null;
        if (_pulling.GetPulling(user) is { } p && TryComp<PullableComponent>(p, out var pullable) &&
            !HasComp<BMMineRiderComponent>(p) && CanRide(p))
        {
            _pulling.TryStopPull(p, pullable);
            if (TryComp<BuckleComponent>(p, out var pulledBuckle) && pulledBuckle.Buckled)
                _buckle.Unbuckle((p, pulledBuckle), null);

            if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(p) && IsCargo(p))
                AddCargo(end, cage, p);
            else
                pulled = p;
        }

        var rider = AddRider(end, cage, user);
        if (pulled is { } target)
        {
            if (cage.Riders.Count < cage.Slots.Count)
            {
                AddRider(end, cage, target);
                rider.Pulling = target;
            }
            else if (IsCargo(target))
            {
                AddCargo(end, cage, target);
            }
        }
    }

    private BMMineRiderComponent AddRider(EntityUid end, BMMineCageComponent cage, EntityUid uid)
    {
        var slot = cage.Slots.Count > 0 ? cage.Slots[Math.Min(cage.Riders.Count, cage.Slots.Count - 1)] : Vector2.Zero;
        cage.Riders.Add(uid);

        var rider = EnsureComp<BMMineRiderComponent>(uid);
        rider.Cage = end;
        rider.Slot = slot;
        Dirty(uid, rider);

        PlaceInCage(uid, end, slot);
        return rider;
    }

    private void PlaceInCage(EntityUid uid, EntityUid end, Vector2 slot)
    {
        _transforms.SetCoordinates(uid, new EntityCoordinates(end, slot));
        _transforms.AttachToGridOrMap(uid);
        if (TryComp<PhysicsComponent>(uid, out var body))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
    }

    private void SetCagePhase(EntityUid uid, BMMineCageComponent cage, BMCagePhase phase, float length)
    {
        cage.Phase = phase;
        cage.PhaseStart = _timing.CurTime;
        cage.PhaseLength = length;
        Dirty(uid, cage);
    }

    private void UpdateCages()
    {
        var now = _timing.CurTime;
        _cageDue.Clear();

        var query = EntityQueryEnumerator<BMMineCageComponent>();
        while (query.MoveNext(out var uid, out var cage))
        {
            if (cage.Phase is BMCagePhase.Parked or BMCagePhase.Away)
                continue;

            if (now < cage.PhaseStart + TimeSpan.FromSeconds(cage.PhaseLength))
                continue;

            _cageDue.Add((uid, cage));
        }

        foreach (var (uid, cage) in _cageDue)
        {
            if (!TerminatingOrDeleted(uid))
                AdvanceCage(uid, cage);
        }
    }

    private void AdvanceCage(EntityUid uid, BMMineCageComponent cage)
    {
        cage.Riders.RemoveAll(r => TerminatingOrDeleted(r) || !HasComp<BMMineRiderComponent>(r));

        switch (cage.Phase)
        {
            case BMCagePhase.Boarding:
                CollectCargo(uid, cage);
                if (cage.Riders.Count == 0 && cage.Cargo.Count == 0)
                {
                    ReleaseReservation(cage);
                    SetCagePhase(uid, cage, BMCagePhase.Parked, 0f);
                    break;
                }

                SetCagePhase(uid, cage, BMCagePhase.Departing, cage.TravelTime);
                if (cage.DepartSound != null)
                    _audio.PlayPvs(cage.DepartSound, uid);
                break;

            case BMCagePhase.Departing:
                TransferRiders(uid, cage);
                break;

            case BMCagePhase.Arriving:
                SetCagePhase(uid, cage, BMCagePhase.Unloading, cage.UnloadTime);
                if (TryComp<BMMineEntranceComponent>(uid, out var entrance) && entrance.Sound != null)
                    _audio.PlayPvs(entrance.Sound, uid);
                break;

            case BMCagePhase.Unloading:
                ReleaseRiders(uid, cage);
                cage.ReservedBy = null;
                SetCagePhase(uid, cage, BMCagePhase.Parked, 0f);

                if (cage.Partner is { } origin && TryComp<BMMineCageComponent>(origin, out var originCage) &&
                    originCage.Phase == BMCagePhase.Away)
                {
                    SetCagePhase(origin, originCage, BMCagePhase.Returning, originCage.ReturnTime);
                }

                cage.Partner = null;
                break;

            case BMCagePhase.Returning:
                cage.Partner = null;
                SetCagePhase(uid, cage, BMCagePhase.Parked, 0f);
                break;
        }
    }

    private void TransferRiders(EntityUid origin, BMMineCageComponent cage)
    {
        if (cage.Partner is not { } dest || TerminatingOrDeleted(dest) ||
            !TryComp<BMMineCageComponent>(dest, out var destCage))
        {
            SetCagePhase(origin, cage, BMCagePhase.Unloading, cage.UnloadTime);
            cage.Partner = null;
            return;
        }

        destCage.Riders.Clear();
        for (var i = 0; i < cage.Riders.Count; i++)
        {
            var uid = cage.Riders[i];
            var rider = Comp<BMMineRiderComponent>(uid);
            rider.Cage = dest;
            Dirty(uid, rider);
            PlaceInCage(uid, dest, rider.Slot);
            destCage.Riders.Add(uid);
        }

        cage.Riders.Clear();

        destCage.Cargo.Clear();
        var originParent = Transform(origin).ParentUid;
        foreach (var item in cage.Cargo)
        {
            if (TerminatingOrDeleted(item))
                continue;

            if (Transform(item).ParentUid != originParent)
            {
                RemComp<BMMineRiderComponent>(item);
                continue;
            }

            if (TryComp<BMMineRiderComponent>(item, out var cargoRider))
            {
                cargoRider.Cage = dest;
                Dirty(item, cargoRider);
                PlaceInCage(item, dest, cargoRider.Slot);
            }
            else
            {
                PlaceInCage(item, dest, Vector2.Zero);
            }

            destCage.Cargo.Add(item);
        }

        cage.Cargo.Clear();
        destCage.Partner = origin;
        SetCagePhase(dest, destCage, BMCagePhase.Arriving, destCage.TravelTime);
        SetCagePhase(origin, cage, BMCagePhase.Away, 0f);

        if (destCage.ArriveSound != null)
            _audio.PlayPvs(destCage.ArriveSound, dest);
    }

    private void ReleaseReservation(BMMineCageComponent cage)
    {
        if (cage.Partner is { } partner && TryComp<BMMineCageComponent>(partner, out var partnerCage))
            partnerCage.ReservedBy = null;

        cage.Partner = null;
    }

    private void ReleaseRiders(EntityUid end, BMMineCageComponent cage)
    {
        var spots = GetExitSpots(end, cage.Riders.Count);

        for (var i = 0; i < cage.Riders.Count; i++)
        {
            var uid = cage.Riders[i];
            var spot = spots[Math.Min(i, spots.Count - 1)];
            Place(uid, spot);
        }

        foreach (var uid in cage.Riders)
        {
            if (!TryComp<BMMineRiderComponent>(uid, out var rider))
                continue;

            var pulling = rider.Pulling;
            RemComp<BMMineRiderComponent>(uid);

            if (pulling is { } target && !TerminatingOrDeleted(target))
            {
                RemComp<BMMineRiderComponent>(target);
                _pulling.TryStartPull(uid, target);
            }
        }

        cage.Riders.Clear();

        DropCargo(end, cage);
    }

    private void DropCargo(EntityUid end, BMMineCageComponent cage)
    {
        if (cage.Cargo.Count == 0)
            return;

        var spots = GetExitSpots(end, 3);
        var parent = Transform(end).ParentUid;
        for (var i = 0; i < cage.Cargo.Count; i++)
        {
            var item = cage.Cargo[i];
            if (TerminatingOrDeleted(item))
                continue;

            if (Transform(item).ParentUid != parent)
            {
                RemComp<BMMineRiderComponent>(item);
                continue;
            }

            Place(item, spots[i % spots.Count].Offset(_random.NextVector2(0.2f)));
            RemComp<BMMineRiderComponent>(item);
        }

        cage.Cargo.Clear();
    }

    private void AddCargo(EntityUid end, BMMineCageComponent cage, EntityUid uid)
    {
        if (cage.Cargo.Contains(uid) || cage.Cargo.Count >= cage.MaxCargo)
            return;

        var i = cage.Cargo.Count;
        var slot = new Vector2((i % 3 - 1) * 0.3f, -0.3f + (i / 3 % 2) * 0.15f);

        var rider = EnsureComp<BMMineRiderComponent>(uid);
        rider.Cage = end;
        rider.Slot = slot;
        Dirty(uid, rider);

        PlaceInCage(uid, end, slot);
        cage.Cargo.Add(uid);
    }

    public bool CanRide(EntityUid uid)
    {
        if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(uid) || _mobState.IsDead(uid))
            return true;

        if (HasComp<BMAntlionComponent>(uid))
            return false;

        if (!HasComp<ActorComponent>(uid) && _faction.IsMemberOfAny(uid, CageForbiddenFactions))
            return false;

        return true;
    }

    private static readonly ProtoId<Content.Shared.NPC.Prototypes.NpcFactionPrototype>[] CageForbiddenFactions = { "BlackMXen" };

    private bool IsCargo(EntityUid uid)
    {
        if (HasComp<BMMineEntranceComponent>(uid) || HasComp<BMMineRiderComponent>(uid))
            return false;

        if (HasComp<Content.Shared.Mobs.Components.MobStateComponent>(uid))
        {
            if (_mobState.IsAlive(uid) || !CanRide(uid))
                return false;
        }
        else if (HasComp<ActorComponent>(uid))
        {
            return false;
        }

        if (Transform(uid).Anchored)
            return false;

        return HasComp<Content.Shared.Item.ItemComponent>(uid) ||
               HasComp<Content.Shared.Storage.Components.EntityStorageComponent>(uid) ||
               HasComp<PullableComponent>(uid);
    }

    private readonly List<EntityUid> _cargoCandidates = new();

    private void GetCargoCandidates(EntityUid end, BMMineCageComponent cage)
    {
        _cargoCandidates.Clear();
        var xform = Transform(end);
        var parent = xform.ParentUid;

        foreach (var uid in _lookup.GetEntitiesInRange(xform.Coordinates, cage.CargoRange, LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            if (cage.Cargo.Count + _cargoCandidates.Count >= cage.MaxCargo)
                break;

            if (uid == end || cage.Riders.Contains(uid) || cage.Cargo.Contains(uid) ||
                Transform(uid).ParentUid != parent || !IsCargo(uid))
                continue;

            if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
                continue;

            _cargoCandidates.Add(uid);
        }
    }

    private void CollectCargo(EntityUid end, BMMineCageComponent cage)
    {
        GetCargoCandidates(end, cage);
        foreach (var uid in _cargoCandidates)
        {
            if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
                _buckle.Unbuckle((uid, buckle), null);

            AddCargo(end, cage, uid);
        }

        _cargoCandidates.Clear();
    }

    private List<EntityCoordinates> GetExitSpots(EntityUid end, int count)
    {
        var xform = Transform(end);
        var result = new List<EntityCoordinates>();

        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            result.Add(xform.Coordinates.Offset(new Vector2(0f, -1f)));
            return result;
        }

        var center = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var candidates = new List<(Vector2i Tile, int Score)>();
        for (var r = 1; r <= 3; r++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                        continue;

                    if (r == 1 && dy == 1)
                        continue;

                    var tile = center + new Vector2i(dx, dy);
                    if (!IsTileFree(gridUid, grid, tile))
                        continue;

                    var side = dy < 0 ? 0 : dy == 0 ? 3 : 6;
                    candidates.Add((tile, r * 10 + side + Math.Abs(dx)));
                }
            }
        }

        candidates.Sort((a, b) => a.Score.CompareTo(b.Score));
        foreach (var (tile, _) in candidates)
        {
            result.Add(_maps.GridTileToLocal(gridUid, grid, tile));
            if (result.Count >= Math.Max(1, count))
                break;
        }

        if (result.Count == 0)
            result.Add(_maps.GridTileToLocal(gridUid, grid, center + new Vector2i(0, -1)));

        return result;
    }
}

public sealed partial class BMMineSystem
{
    private void InitializeKits()
    {
        SubscribeLocalEvent<BMMineKitComponent, AfterInteractEvent>(OnKitAfterInteract);
        SubscribeLocalEvent<BMMineKitComponent, UseInHandEvent>(OnKitUseInHand);
        SubscribeLocalEvent<BMMineKitComponent, BMMineKitDoAfterEvent>(OnKitDoAfter);
    }

    private void OnKitAfterInteract(Entity<BMMineKitComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        args.Handled = TryStartKit(ent, args.User, args.ClickLocation);
    }

    private void OnKitUseInHand(Entity<BMMineKitComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryStartKit(ent, args.User, Transform(args.User).Coordinates);
    }

    private bool TryStartKit(Entity<BMMineKitComponent> ent, EntityUid user, EntityCoordinates coords)
    {
        if (!CanPlaceKit(ent, coords, out _, out _, out _, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), user, user);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(ent.Comp.Delay),
            new BMMineKitDoAfterEvent(GetNetCoordinates(coords)), ent, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        if (ent.Comp.Sound != null)
            _audio.PlayPvs(ent.Comp.Sound, user);

        return true;
    }

    private void OnKitDoAfter(Entity<BMMineKitComponent> ent, ref BMMineKitDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        var coords = GetCoordinates(args.Location);

        if (!_proto.HasIndex<EntityPrototype>(ent.Comp.Spawn))
        {
            Log.Error($"Mine kit {ToPrettyString(ent)} cannot deploy: prototype '{ent.Comp.Spawn}' is missing or failed to load. Look for the first prototype load error in the server log.");
            _popup.PopupEntity(Loc.GetString("bm-mine-kit-broken"), args.User, args.User);
            return;
        }

        if (!CanPlaceKit(ent, coords, out var gridUid, out var grid, out var tile, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), args.User, args.User);
            return;
        }

        var rotation = Angle.Zero;
        if (ent.Comp.AlignToUser)
            rotation = _transforms.GetWorldRotation(args.User).GetCardinalDir().ToAngle() - _transforms.GetWorldRotation(gridUid);

        var placed = Spawn(ent.Comp.Spawn, _maps.GridTileToLocal(gridUid, grid, tile));
        if (ent.Comp.AlignToUser)
            _transforms.SetLocalRotation(placed, rotation);

        if (TryComp<StackComponent>(ent, out var stack) && _stack.GetCount((ent.Owner, stack)) > 1)
            _stack.ReduceCount((ent.Owner, stack), 1);
        else
            QueueDel(ent);
    }

    private bool CanPlaceKit(Entity<BMMineKitComponent> ent, EntityCoordinates coords,
        out EntityUid gridUid, out MapGridComponent grid, out Vector2i tile, out string reason)
    {
        tile = default;
        grid = default!;
        gridUid = default;
        reason = "bm-mine-kit-no-room";

        if (_transforms.GetGrid(coords) is not { } g || !TryComp<MapGridComponent>(g, out var gridComp))
            return false;

        gridUid = g;
        grid = gridComp;
        tile = _maps.CoordinatesToTile(g, gridComp, coords);

        if (!IsTileFree(g, gridComp, tile))
            return false;

        var geyser = false;
        foreach (var other in _maps.GetAnchoredEntities(g, gridComp, tile))
        {
            if (MetaData(other).EntityPrototype?.ID == ent.Comp.Spawn.Id)
                return false;

            if (ent.Comp.Overhead)
                continue;

            if (HasComp<BMAntlionResinComponent>(other))
            {
                reason = "bm-mine-kit-resin";
                return false;
            }

            if (HasComp<BMMineSupportComponent>(other)
                || HasComp<BMMineConveyorComponent>(other)
                || HasComp<BMMineGeneratorComponent>(other)
                || HasComp<BMMineTurretComponent>(other))
                return false;

            if (HasComp<BMMineGeyserComponent>(other))
                geyser = true;
        }

        if (!ent.Comp.Overhead && ent.Comp.RequiresGeyser != geyser)
        {
            reason = ent.Comp.RequiresGeyser ? "bm-mine-kit-need-geyser" : "bm-mine-kit-geyser-busy";
            return false;
        }

        return true;
    }
}

[AdminCommand(AdminFlags.Debug)]
public sealed class BMMineCommand : IConsoleCommand
{
    public string Command => "bmmine";
    public string Description => "Шахта Чёрной Мезы: статус, телепорт, перенос входа, принудительный обвал.";
    public string Help => "bmmine status — состояние шахт\n" +
                          "bmmine tp — переместиться на площадку подъёмника\n" +
                          "bmmine entrance — перенести (или создать) копёр под собой на станции\n" +
                          "bmmine collapse [радиус] — обрушить свод там, где стоишь (только в шахте)";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var entMan = IoCManager.Resolve<IEntityManager>();
        var mineSys = entMan.System<BMMineSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var sub = args.Length > 0 ? args[0].ToLowerInvariant() : "status";

        if (sub == "status")
        {
            var found = false;
            var query = entMan.EntityQueryEnumerator<BMMineMapComponent>();
            while (query.MoveNext(out var uid, out var mine))
            {
                found = true;
                var stress = 0;
                foreach (var p in mine.Stress)
                {
                    stress += p.Weight;
                }

                shell.WriteLine($"{entMan.ToPrettyString(uid)}: {mine.Width}x{mine.Height}, seed {mine.Seed}, " +
                                $"вход {(mine.Entrance is { } e ? entMan.ToPrettyString(e) : "НЕТ")}, " +
                                $"порог {mine.Threshold}, нагрузка всего {stress} в {mine.Stress.Count} точках, " +
                                $"ожидает обвалов {mine.Pending.Count}, было обвалов {mine.Collapses}");
            }

            if (!found)
                shell.WriteLine("Шахт нет. Проверьте, что у станции в прототипе карты есть компонент BMMineStation.");
            return;
        }

        if (shell.Player?.AttachedEntity is not { } player)
        {
            shell.WriteError("Нужно управлять сущностью.");
            return;
        }

        switch (sub)
        {
            case "tp":
            {
                var query = entMan.EntityQueryEnumerator<BMMineMapComponent, MapGridComponent>();
                if (!query.MoveNext(out var uid, out var mine, out var grid))
                {
                    shell.WriteError("Шахт нет.");
                    return;
                }

                if (mineSys.FindLandingSpace(uid, grid, mine) is not { } destination)
                {
                    shell.WriteError("На площадке нет свободного тайла.");
                    return;
                }

                mineSys.TeleportWithPulled(player, destination);
                shell.WriteLine("Вы на площадке подъёмника.");
                return;
            }
            case "entrance":
            {
                var xform = entMan.GetComponent<TransformComponent>(player);
                if (xform.GridUid == null || entMan.HasComponent<BMMineMapComponent>(xform.MapUid))
                {
                    shell.WriteError("Встаньте на грид станции.");
                    return;
                }

                var query = entMan.EntityQueryEnumerator<BMMineStationComponent>();
                if (!query.MoveNext(out var stationUid, out var station) || station.Mine == null)
                {
                    shell.WriteError("Нет станции с шахтой.");
                    return;
                }

                if (station.EntranceEntity is { } old && entMan.EntityExists(old))
                    entMan.QueueDeleteEntity(old);

                var coords = xform.Coordinates;
                if (entMan.TryGetComponent<MapGridComponent>(xform.GridUid, out var stationGrid))
                    coords = maps.GridTileToLocal(xform.GridUid.Value, stationGrid, maps.TileIndicesFor(xform.GridUid.Value, stationGrid, coords));

                var entrance = entMan.SpawnEntity(station.Entrance, coords);
                mineSys.LinkEntrance((stationUid, station), entrance);
                shell.WriteLine($"Копёр поставлен: {entMan.ToPrettyString(entrance)}. Отойдите — центр твёрдый.");
                return;
            }
            case "collapse":
            {
                var xform = entMan.GetComponent<TransformComponent>(player);
                if (xform.MapUid is not { } map || !entMan.TryGetComponent<MapGridComponent>(map, out var grid) ||
                    !entMan.HasComponent<BMMineMapComponent>(map))
                {
                    shell.WriteError("Вы не в шахте.");
                    return;
                }

                float? radius = null;
                if (args.Length > 1 && float.TryParse(args[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var r))
                    radius = Math.Clamp(r, 1f, 10f);

                var tile = maps.TileIndicesFor(map, grid, xform.Coordinates);
                mineSys.ForceCollapse(map, tile, radius);
                shell.WriteLine($"Обвал в {tile} через пару секунд. Бегите.");
                return;
            }
            default:
                shell.WriteLine(Help);
                return;
        }
    }
}

public sealed partial class BMMineSystem
{
    [Dependency] private MapLoaderSystem _loader = default!;

    private static readonly Vector2i[] Neighbours4 = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private EntityUid? GenerateMine(Entity<BMMineStationComponent> station, int seed)
    {
        var cfg = station.Comp;
        var w = Math.Clamp(cfg.Width, 24, 256);
        var h = Math.Clamp(cfg.Height, 24, 256);
        var rand = new System.Random(seed);

        if (!_tiles.TryGetDefinition(cfg.FloorTile, out var floorDef))
        {
            Log.Error($"Mine floor tile '{cfg.FloorTile}' not found (tileAlias не подходит, нужен type: tile); mine was not generated.");
            return null;
        }

        if (!_loader.TryLoadMap(cfg.LandingMap, out var map, out var grids))
        {
            Log.Error($"Could not load mine landing map '{cfg.LandingMap}'.");
            return null;
        }

        var mapUid = map.Value.Owner;
        var success = false;
        try
        {
            if (grids.Count != 1 || !TryComp<MapGridComponent>(mapUid, out var grid) ||
                !TryComp<BMMineLandingLayoutComponent>(mapUid, out var layout))
            {
                Log.Error($"Mine landing '{cfg.LandingMap}' requires a single map-grid with BMMineLandingLayout.");
                return null;
            }

            success = PopulateMine(station, seed, w, h, rand, floorDef.TileId, mapUid, grid, layout);
            return success ? mapUid : null;
        }
        finally
        {
            if (!success)
                Del(mapUid);
        }
    }

    private bool PopulateMine(Entity<BMMineStationComponent> station, int seed, int w, int h, System.Random rand,
        ushort floorId, EntityUid mapUid, MapGridComponent grid, BMMineLandingLayoutComponent layout)
    {
        var cfg = station.Comp;
        var landingRadius = layout.Radius;
        if (landingRadius < 1 || landingRadius + 2L >= Math.Min(w, h) / 2)
        {
            Log.Error($"Invalid mine landing radius {landingRadius} for a {w}x{h} mine.");
            return false;
        }

        var landing = new Vector2i(w / 2, h / 2);
        var origin = layout.Center - landing;

        _meta.SetEntityName(mapUid, Loc.GetString("bm-mine-map-name"));

        var mine = EnsureComp<BMMineMapComponent>(mapUid);
        mine.Station = station.Owner;
        mine.Width = w;
        mine.Height = h;
        mine.Seed = seed;
        mine.LandingRadius = landingRadius;
        mine.Collapse = cfg.Collapse;
        mine.Rock = cfg.Rock;
        mine.Threshold = RollThreshold(mine.Collapse);

        mine.Origin = origin;
        mine.Landing = layout.Center;

        var children = Transform(mapUid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<BMMineEntranceComponent>(child, out var exit) || exit.Down)
                continue;

            var tile = _maps.TileIndicesFor(mapUid, grid, Transform(child).Coordinates);
            if (mine.Exit != null || Math.Abs(tile.X - layout.Center.X) > landingRadius ||
                Math.Abs(tile.Y - layout.Center.Y) > landingRadius || !HasComp<BMMineCageComponent>(child))
            {
                Log.Error($"Mine landing '{cfg.LandingMap}' requires at most one lower cage on the landing.");
                return false;
            }

            mine.Exit = child;
            mine.Landing = tile;
            exit.Mine = mapUid;
        }

        if (mine.Exit == null)
            Log.Warning($"Mine landing '{cfg.LandingMap}' has no lower cage; lift travel is disabled.");

        var parallax = EnsureComp<ParallaxComponent>(mapUid);
        parallax.Parallax = "BlackM";
        Dirty(mapUid, parallax);

        var gravity = EnsureComp<GravityComponent>(mapUid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(mapUid, gravity);

        var atmosphere = EnsureComp<MapAtmosphereComponent>(mapUid);
        var gas = new float[Atmospherics.AdjustedNumberOfGases];
        gas[0] = 21.824779f;
        gas[1] = 82.10312f;
        _atmosphere.SetMapSpace(mapUid, false, atmosphere);
        _atmosphere.SetMapGasMixture(mapUid, new GasMixture(gas, Atmospherics.T20C - 8f), atmosphere);

        if (!_maps.IsInitialized(mapUid))
            _maps.InitializeMap(mapUid);
        else
            _maps.SetPaused(mapUid, false);

        var open = new bool[w, h];
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                open[x, y] = !IsBorder(x, y, w, h, 2) && rand.NextDouble() < cfg.OpenChance;
            }
        }

        for (var i = 0; i < Math.Clamp(cfg.SmoothIterations, 0, 12); i++)
        {
            var next = new bool[w, h];
            for (var x = 0; x < w; x++)
            {
                for (var y = 0; y < h; y++)
                {
                    if (IsBorder(x, y, w, h, 2))
                        continue;

                    var walls = 0;
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            var nx = x + dx;
                            var ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h || !open[nx, ny])
                                walls++;
                        }
                    }

                    next[x, y] = walls < 5;
                }
            }

            open = next;
        }

        for (var x = landing.X - landingRadius - 2; x <= landing.X + landingRadius + 2; x++)
        {
            for (var y = landing.Y - landingRadius - 2; y <= landing.Y + landingRadius + 2; y++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h)
                    continue;

                var inside = Math.Abs(x - landing.X) <= landingRadius && Math.Abs(y - landing.Y) <= landingRadius;
                open[x, y] = inside;
            }
        }

        FillSmallCaves(open, w, h, Math.Max(1, cfg.MinCaveSize), landing);

        var maxDist = 1f;
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                maxDist = MathF.Max(maxDist, (new Vector2i(x, y) - landing).Length);
            }
        }

        float Depth(int x, int y) => Math.Clamp((new Vector2i(x, y) - landing).Length / maxDist, 0f, 1f);

        var ore = new string?[w, h];
        var rockCells = new List<Vector2i>();
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                if (!open[x, y] && !IsBorder(x, y, w, h, 1))
                    rockCells.Add(new Vector2i(x, y));
            }
        }

        var veins = (int) (rockCells.Count * Math.Clamp(cfg.VeinDensity, 0f, 0.5f));
        var candidates = new List<BMMineOreEntry>();
        for (var v = 0; v < veins && rockCells.Count > 0; v++)
        {
            var start = rockCells[rand.Next(rockCells.Count)];
            var depth = Depth(start.X, start.Y);

            candidates.Clear();
            var total = 0f;
            foreach (var entry in cfg.Ores)
            {
                if (depth < entry.MinDepth || depth > entry.MaxDepth || entry.Weight <= 0f || !_proto.HasIndex(entry.Rock))
                    continue;

                candidates.Add(entry);
                total += entry.Weight;
            }

            if (candidates.Count == 0)
                continue;

            var roll = rand.NextDouble() * total;
            var chosen = candidates[^1];
            foreach (var entry in candidates)
            {
                roll -= entry.Weight;
                if (roll <= 0)
                {
                    chosen = entry;
                    break;
                }
            }

            var size = rand.Next(Math.Max(1, chosen.MinSize), Math.Max(chosen.MinSize, chosen.MaxSize) + 1);
            GrowVein(ore, open, w, h, start, size, chosen.Rock, rand);
        }

        var tiles = new List<(Vector2i, Tile)>(w * h);
        var floor = new Tile(floorId);
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                var onLanding = Math.Abs(x - landing.X) <= landingRadius && Math.Abs(y - landing.Y) <= landingRadius;
                if (!onLanding)
                    tiles.Add((origin + new Vector2i(x, y), floor));
            }
        }

        _maps.SetTiles(mapUid, grid, tiles);

        var rockProto = cfg.Rock.Id;
        var bedrockProto = cfg.Bedrock.Id;
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                if (open[x, y])
                    continue;

                var coords = _maps.GridTileToLocal(mapUid, grid, origin + new Vector2i(x, y));
                if (IsBorder(x, y, w, h, 1))
                {
                    SpawnAtPosition(bedrockProto, coords);
                    continue;
                }

                var rock = SpawnAtPosition(ore[x, y] ?? rockProto, coords);
                EnsureComp<BMMineRockComponent>(rock);
            }
        }

        var deepOpen = new List<(Vector2i Tile, float Depth)>();
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                if (open[x, y] && !(Math.Abs(x - landing.X) <= landingRadius + 2 && Math.Abs(y - landing.Y) <= landingRadius + 2))
                    deepOpen.Add((new Vector2i(x, y), Depth(x, y)));
            }
        }

        var usedTiles = new HashSet<Vector2i>();

        if (cfg.GeyserCount > 0 && _proto.HasIndex(cfg.Geyser) && deepOpen.Count > 0)
        {
            var geysers = new List<Vector2i>();
            var byDistance = deepOpen.OrderBy(t => (t.Tile - landing).Length).ToList();
            var first = byDistance[rand.Next(Math.Min(8, byDistance.Count))].Tile;
            geysers.Add(first);

            var pool = deepOpen.Select(t => t.Tile).ToList();
            var tries = 0;
            while (geysers.Count < cfg.GeyserCount && pool.Count > 0 && tries++ < 400)
            {
                var candidate = pool[rand.Next(pool.Count)];
                if (geysers.Any(g => (g - candidate).Length < cfg.GeyserSpacing))
                    continue;

                geysers.Add(candidate);
            }

            foreach (var tile in geysers)
            {
                usedTiles.Add(tile);
                SpawnAtPosition(cfg.Geyser, _maps.GridTileToLocal(mapUid, grid, origin + tile));
            }
        }

        PlaceColony(mapUid, grid, mine, origin, deepOpen, usedTiles, rand);

        foreach (var mob in cfg.Mobs)
        {
            if (!_proto.HasIndex(mob.Proto))
                continue;

            var spots = deepOpen.FindAll(t => t.Depth >= mob.MinDepth);
            for (var i = 0; i < mob.Count; i++)
            {
                spots.RemoveAll(t => usedTiles.Contains(t.Tile));
                if (spots.Count == 0)
                    break;

                var center = spots[rand.Next(spots.Count)].Tile;
                var groupMin = Math.Max(1, mob.GroupMin);
                var size = rand.Next(groupMin, Math.Max(groupMin, mob.GroupMax) + 1);

                var near = spots.FindAll(t => t.Tile != center
                    && Math.Abs(t.Tile.X - center.X) <= mob.GroupRadius
                    && Math.Abs(t.Tile.Y - center.Y) <= mob.GroupRadius);
                var group = new List<Vector2i> { center };
                while (group.Count < size && near.Count > 0)
                {
                    var k = rand.Next(near.Count);
                    group.Add(near[k].Tile);
                    near.RemoveAt(k);
                }

                foreach (var tile in group)
                {
                    usedTiles.Add(tile);
                    SpawnAtPosition(mob.Proto, _maps.GridTileToLocal(mapUid, grid, origin + tile));
                }
            }
        }

        Log.Info($"Generated mine {ToPrettyString(mapUid)} {w}x{h}, seed {seed}, {veins} veins, collapse threshold {mine.Threshold}.");
        return true;
    }

    private static bool IsBorder(int x, int y, int w, int h, int thickness)
    {
        return x < thickness || y < thickness || x >= w - thickness || y >= h - thickness;
    }

    private static void FillSmallCaves(bool[,] open, int w, int h, int minSize, Vector2i landing)
    {
        var seen = new bool[w, h];
        var region = new List<Vector2i>();
        var queue = new Queue<Vector2i>();

        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                if (!open[x, y] || seen[x, y])
                    continue;

                region.Clear();
                queue.Enqueue(new Vector2i(x, y));
                seen[x, y] = true;
                var hasLanding = false;

                while (queue.TryDequeue(out var cell))
                {
                    region.Add(cell);
                    if (cell == landing)
                        hasLanding = true;

                    foreach (var dir in Neighbours4)
                    {
                        var n = cell + dir;
                        if (n.X < 0 || n.Y < 0 || n.X >= w || n.Y >= h || seen[n.X, n.Y] || !open[n.X, n.Y])
                            continue;

                        seen[n.X, n.Y] = true;
                        queue.Enqueue(n);
                    }
                }

                if (hasLanding || region.Count >= minSize)
                    continue;

                foreach (var cell in region)
                {
                    open[cell.X, cell.Y] = false;
                }
            }
        }
    }

    private static void GrowVein(string?[,] ore, bool[,] open, int w, int h, Vector2i start, int size, string proto, System.Random rand)
    {
        var frontier = new List<Vector2i> { start };
        var placed = 0;
        var guard = size * 12;

        while (placed < size && frontier.Count > 0 && guard-- > 0)
        {
            var idx = rand.Next(frontier.Count);
            var cell = frontier[idx];

            if (cell.X < 1 || cell.Y < 1 || cell.X >= w - 1 || cell.Y >= h - 1 || open[cell.X, cell.Y])
            {
                frontier.RemoveAt(idx);
                continue;
            }

            if (ore[cell.X, cell.Y] == null)
            {
                ore[cell.X, cell.Y] = proto;
                placed++;
            }

            var next = cell + Neighbours4[rand.Next(Neighbours4.Length)];
            frontier.Add(next);
            if (frontier.Count > size * 3)
                frontier.RemoveAt(0);
        }
    }

    private int RollThreshold(BMMineCollapseSettings settings)
    {
        var min = Math.Max(1, settings.ThresholdMin);
        var max = Math.Max(min, settings.ThresholdMax);
        return _random.Next(min, max + 1);
    }
}

public sealed partial class BMMineSystem
{
    private const float MaxSupportSearch = 8.5f;

    private static readonly ProtoId<DamageTypePrototype> BluntDamage = "Blunt";
    private static readonly TimeSpan RumbleLead = TimeSpan.FromSeconds(1.2);

    private void InitializeCollapse()
    {
        SubscribeLocalEvent<BMMineRockComponent, DestructionEventArgs>(OnRockDestroyed);

        SubscribeLocalEvent<BMMineSupportComponent, MapInitEvent>(OnSupportMapInit);
        SubscribeLocalEvent<BMMineSupportComponent, AnchorStateChangedEvent>(OnSupportAnchorChanged);
    }

    private void OnRockDestroyed(Entity<BMMineRockComponent> ent, ref DestructionEventArgs args)
    {
        if (HasComp<BMMineDrillCutComponent>(ent))
            return;

        if (!TryGetMine(ent, out var mapUid, out var mine, out var grid, out var tile))
            return;

        if (FindSupport(mapUid, grid, tile) is { } support)
        {
            LoadSupport(support, 1);
            return;
        }

        AddStress(mapUid, mine, grid, tile, 1);
    }

    public void AddDrillStress(EntityUid drill, int weight)
    {
        if (weight <= 0 || !TryGetMine(drill, out var mapUid, out var mine, out var grid, out var tile))
            return;

        if (FindSupport(mapUid, grid, tile) is { } support)
        {
            LoadSupport(support, weight);
            return;
        }

        AddStress(mapUid, mine, grid, tile, weight);
    }

    private void AddStress(EntityUid mapUid, BMMineMapComponent mine, MapGridComponent grid, Vector2i tile, int weight)
    {
        var now = _timing.CurTime;
        var cfg = mine.Collapse;
        var decay = TimeSpan.FromMinutes(Math.Max(0.5f, cfg.StressDecayMinutes));

        mine.Stress.RemoveAll(p => p.Time + decay < now);
        mine.Stress.Add(new BMMineStressPoint(tile, now, weight));

        var radius = Math.Max(1f, cfg.StressRadius);
        var nearby = new List<BMMineStressPoint>();
        var sum = 0;
        foreach (var point in mine.Stress)
        {
            if ((point.Tile - tile).Length > radius)
                continue;

            nearby.Add(point);
            sum += point.Weight;
        }

        var coords = _maps.GridTileToLocal(mapUid, grid, tile);

        if (sum >= mine.Threshold)
        {
            ScheduleCollapse(mapUid, mine, grid, nearby, sum);
            return;
        }

        if (sum >= mine.Threshold - cfg.CreakWarning)
        {
            _audio.PlayPvs(cfg.CreakSound, coords);
            foreach (var player in PlayersNear(coords, radius + 3))
            {
                _recoil.KickCamera(player, _random.NextVector2(0.4f));
            }

            return;
        }

        if (sum >= mine.Threshold - cfg.DustWarning)
        {
            _audio.PlayPvs(cfg.DustSound, coords);
        }
    }

    private void ScheduleCollapse(EntityUid mapUid, BMMineMapComponent mine, MapGridComponent grid, List<BMMineStressPoint> points, int sum)
    {
        var cfg = mine.Collapse;

        var centroid = Vector2.Zero;
        var weights = 0f;
        foreach (var p in points)
        {
            centroid += new Vector2(p.Tile.X, p.Tile.Y) * p.Weight;
            weights += p.Weight;
        }

        centroid /= Math.Max(1f, weights);
        var center = new Vector2i((int) MathF.Round(centroid.X), (int) MathF.Round(centroid.Y));
        var radius = Math.Clamp(cfg.RadiusMin + sum / 6f, cfg.RadiusMin, Math.Max(cfg.RadiusMin, cfg.RadiusMax));

        foreach (var p in points)
        {
            mine.Stress.Remove(p);
        }

        mine.Threshold = RollThreshold(cfg);

        for (var i = 0; i < mine.Pending.Count; i++)
        {
            var pending = mine.Pending[i];
            if ((pending.Center - center).Length > pending.Radius + 1f)
                continue;

            pending.Radius = Math.Min(cfg.RadiusMax + 1f, Math.Max(pending.Radius, radius) + 0.5f);
            mine.Pending[i] = pending;
            return;
        }

        var delay = TimeSpan.FromSeconds(_random.NextFloat(cfg.DelayMin, Math.Max(cfg.DelayMin, cfg.DelayMax)));
        mine.Pending.Add(new BMMinePendingCollapse(center, radius, _timing.CurTime + delay));

        var coords = _maps.GridTileToLocal(mapUid, grid, center);
        _audio.PlayPvs(cfg.CreakSound, coords);
        foreach (var player in PlayersNear(coords, radius + 5))
        {
            _recoil.KickCamera(player, _random.NextVector2(0.8f));
        }

        Log.Info($"Mine collapse scheduled at {center} r={radius:F1} (stress {sum}) on {ToPrettyString(mapUid)}.");
    }

    public bool ForceCollapse(EntityUid mapUid, Vector2i center, float? radius = null)
    {
        if (!TryComp<BMMineMapComponent>(mapUid, out var mine))
            return false;

        var cfg = mine.Collapse;
        var r = radius ?? (cfg.RadiusMin + cfg.RadiusMax) / 2f;
        mine.Pending.Add(new BMMinePendingCollapse(center, r, _timing.CurTime + TimeSpan.FromSeconds(cfg.DelayMin)));
        return true;
    }

    private void OnSupportMapInit(Entity<BMMineSupportComponent> ent, ref MapInitEvent args)
    {
        RelieveStress(ent);
    }

    private void OnSupportAnchorChanged(Entity<BMMineSupportComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            RelieveStress(ent);
    }

    private void RelieveStress(Entity<BMMineSupportComponent> ent)
    {
        if (!Transform(ent).Anchored || !TryGetMine(ent, out _, out var mine, out _, out var tile))
            return;

        mine.Stress.RemoveAll(p => (p.Tile - tile).Length <= ent.Comp.Radius);
        mine.Pending.RemoveAll(p => (p.Center - tile).Length <= ent.Comp.Radius);
    }

    private Entity<BMMineSupportComponent>? FindSupport(EntityUid mapUid, MapGridComponent grid, Vector2i tile)
    {
        var coords = _maps.GridTileToLocal(mapUid, grid, tile);
        Entity<BMMineSupportComponent>? best = null;
        var bestDist = float.MaxValue;

        foreach (var support in _lookup.GetEntitiesInRange<BMMineSupportComponent>(coords, MaxSupportSearch))
        {
            var xform = Transform(support);
            if (!xform.Anchored || xform.MapUid != mapUid || TerminatingOrDeleted(support))
                continue;

            var supportTile = _maps.TileIndicesFor(mapUid, grid, xform.Coordinates);
            var dist = (supportTile - tile).Length;
            if (dist > support.Comp.Radius || dist >= bestDist)
                continue;

            best = support;
            bestDist = dist;
        }

        return best;
    }

    public bool GnawSupport(EntityUid uid, int amount)
    {
        if (!TryComp<BMMineSupportComponent>(uid, out var comp) || TerminatingOrDeleted(uid))
            return false;

        var hasMine = TryGetMine(uid, out var mapUid, out var mine, out _, out var tile);
        LoadSupport((uid, comp), Math.Max(1, amount));

        if (comp.Load < comp.MaxLoad)
            return false;

        if (hasMine)
        {
            var cfg = mine.Collapse;
            var radius = Math.Clamp(comp.Radius, cfg.RadiusMin, Math.Max(cfg.RadiusMin, cfg.RadiusMax));
            var merged = false;
            for (var i = 0; i < mine.Pending.Count; i++)
            {
                var pending = mine.Pending[i];
                if ((pending.Center - tile).Length > pending.Radius + 1f)
                    continue;

                pending.Radius = Math.Min(cfg.RadiusMax + 1f, Math.Max(pending.Radius, radius));
                mine.Pending[i] = pending;
                merged = true;
                break;
            }

            if (!merged)
            {
                var delay = TimeSpan.FromSeconds(_random.NextFloat(cfg.DelayMin, Math.Max(cfg.DelayMin, cfg.DelayMax)));
                mine.Pending.Add(new BMMinePendingCollapse(tile, radius, _timing.CurTime + delay));
            }

            Log.Info($"Support {ToPrettyString(uid)} gnawed through, collapse at {tile} r={radius:F1} on {ToPrettyString(mapUid)}.");
        }

        return true;
    }

    private void LoadSupport(Entity<BMMineSupportComponent> support, int amount)
    {
        var before = support.Comp.Load;
        support.Comp.Load += amount;

        if (support.Comp.Load >= support.Comp.MaxLoad)
        {
            BreakSupport(support);
            return;
        }

        if (support.Comp.MaxLoad - support.Comp.Load <= support.Comp.MaxLoad / 5)
            _appearance.SetData(support, BMMineSupportVisuals.Damaged, true);

        var warnAt = support.Comp.MaxLoad - 3;
        if (before < warnAt && support.Comp.Load >= warnAt)
        {
            _audio.PlayPvs(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg",
                Robust.Shared.Audio.AudioParams.Default.WithVolume(-4f).WithPitchScale(0.75f)), support);
        }
    }

    private void BreakSupport(Entity<BMMineSupportComponent> support)
    {
        var xform = Transform(support);
        var coords = xform.Coordinates;

        _audio.PlayPvs(support.Comp.BreakSound, coords);

        if (support.Comp.BrokenSpawn is { } broken)
        {
            for (var i = 0; i < Math.Max(1, support.Comp.BrokenSpawnCount); i++)
            {
                SpawnAtPosition(broken, coords.Offset(_random.NextVector2(0.3f)));
            }
        }

        if (support.Comp.WreckSpawn is { } wreck)
            SpawnAtPosition(wreck, coords);

        if (TryGetMine(support, out var mapUid, out var mine, out var grid, out var tile))
            AddStress(mapUid, mine, grid, tile, Math.Max(0, mine.Collapse.BrokenSupportStress));

        QueueDel(support);
    }

    private void UpdateCollapse()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMMineMapComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var mine, out var grid))
        {
            if (mine.Pending.Count == 0)
                continue;

            for (var i = mine.Pending.Count - 1; i >= 0; i--)
            {
                var pending = mine.Pending[i];

                if (!pending.Rumbled && now >= pending.At - RumbleLead)
                {
                    pending.Rumbled = true;
                    mine.Pending[i] = pending;
                    Rumble(uid, grid, pending);
                }

                if (now < pending.At)
                    continue;

                mine.Pending.RemoveAt(i);
                ExecuteCollapse(uid, mine, grid, pending);
            }
        }
    }

    private void Rumble(EntityUid mapUid, MapGridComponent grid, BMMinePendingCollapse pending)
    {
        var coords = _maps.GridTileToLocal(mapUid, grid, pending.Center);
        _audio.PlayPvs(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/Effects/break_stone.ogg",
            Robust.Shared.Audio.AudioParams.Default.WithVolume(-2f).WithPitchScale(0.45f)), coords);

        foreach (var player in PlayersNear(coords, pending.Radius + 6))
        {
            _recoil.KickCamera(player, _random.NextVector2(1.2f));
        }
    }

    private void ExecuteCollapse(EntityUid mapUid, BMMineMapComponent mine, MapGridComponent grid, BMMinePendingCollapse pending)
    {
        var cfg = mine.Collapse;
        var center = pending.Center;
        var radius = pending.Radius;
        var centerCoords = _maps.GridTileToLocal(mapUid, grid, center);

        var mobsByTile = new Dictionary<Vector2i, List<EntityUid>>();
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(centerCoords, radius + 1f))
        {
            var mobXform = Transform(mob);
            if (mobXform.MapUid != mapUid)
                continue;

            var mobTile = _maps.TileIndicesFor(mapUid, grid, mobXform.Coordinates);
            if (!mobsByTile.TryGetValue(mobTile, out var list))
                mobsByTile[mobTile] = list = new List<EntityUid>();
            list.Add(mob);
        }

        var hit = new HashSet<EntityUid>();
        var blunt = _proto.Index(BluntDamage);
        var r = (int) MathF.Ceiling(radius);
        var filled = 0;

        for (var dx = -r; dx <= r; dx++)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                var tile = center + new Vector2i(dx, dy);
                var dist = new Vector2(dx, dy).Length();
                if (dist > radius)
                    continue;

                var local = tile - mine.Origin;
                if (local.X < 1 || local.Y < 1 || local.X >= mine.Width - 1 || local.Y >= mine.Height - 1)
                    continue;

                if (tile == mine.Landing || FindSupport(mapUid, grid, tile) != null)
                    continue;

                if (!IsTileFree(mapUid, grid, tile))
                    continue;

                var chance = dist <= radius * 0.5f ? cfg.FillChanceCore : cfg.FillChanceEdge;
                var coords = _maps.GridTileToLocal(mapUid, grid, tile);

                if (mobsByTile.TryGetValue(tile, out var victims))
                {
                    if (_random.Prob(Math.Max(chance, 0.75f)))
                    {
                        var scale = 1f - Math.Clamp(dist / Math.Max(radius, 0.01f), 0f, 1f);
                        var amount = cfg.DirectHitDamageMin + (cfg.DirectHitDamageMax - cfg.DirectHitDamageMin) * scale;
                        foreach (var victim in victims)
                        {
                            if (!hit.Add(victim))
                                continue;

                            Crush(victim, blunt, amount, cfg.KnockdownSeconds);
                        }

                        SpawnAtPosition(cfg.Rubble, coords);
                    }

                    continue;
                }

                if (_random.Prob(chance))
                {
                    var rock = SpawnAtPosition(mine.Rock, coords);
                    EnsureComp<BMMineRockComponent>(rock);
                    filled++;
                }
                else if (_random.Prob(0.5f))
                {
                    SpawnAtPosition(cfg.Rubble, coords);
                }
            }
        }

        foreach (var (tile, mobs) in mobsByTile)
        {
            if ((tile - center).Length > radius || FindSupport(mapUid, grid, tile) != null)
                continue;

            foreach (var mob in mobs)
            {
                if (hit.Contains(mob) || !_random.Prob(cfg.GrazeChance))
                    continue;

                hit.Add(mob);
                Crush(mob, blunt, cfg.GrazeDamage, cfg.KnockdownSeconds / 3f);
            }
        }

        foreach (var support in _lookup.GetEntitiesInRange<BMMineSupportComponent>(centerCoords, radius + 1f).ToList())
        {
            if (Transform(support).Anchored)
                LoadSupport(support, Math.Max(0, cfg.CollapseSupportLoad));
        }

        SpawnAtPosition(cfg.GasCloud, centerCoords);
        _audio.PlayPvs(cfg.CollapseSound, centerCoords);
        foreach (var player in PlayersNear(centerCoords, radius + 6))
        {
            if (!hit.Contains(player))
                _recoil.KickCamera(player, _random.NextVector2(2f));
        }

        mine.Collapses++;
        Log.Info($"Mine collapse at {center} r={radius:F1}: {filled} tiles filled, {hit.Count} mobs hit, map {ToPrettyString(mapUid)}.");
    }

    private void Crush(EntityUid victim, DamageTypePrototype type, float amount, float knockdown)
    {
        _damageable.TryChangeDamage(victim, new DamageSpecifier(type, amount), interruptsDoAfters: true);
        if (knockdown > 0f)
            _stun.TryKnockdown(victim, TimeSpan.FromSeconds(knockdown), force: true);

        _recoil.KickCamera(victim, _random.NextVector2(3f));
    }

    public float GetStressRatio(EntityUid uid, out bool pending)
    {
        pending = false;

        var xform = Transform(uid);
        if (xform.MapUid is not { } mapUid
            || !TryComp(mapUid, out BMMineMapComponent? mine)
            || !TryComp(mapUid, out MapGridComponent? grid))
            return 0f;

        var tile = _maps.WorldToTile(mapUid, grid, _transforms.GetWorldPosition(uid));

        var cfg = mine.Collapse;
        var radius = Math.Max(1f, cfg.StressRadius);

        foreach (var p in mine.Pending)
        {
            if ((p.Center - tile).Length <= p.Radius + 3f)
            {
                pending = true;
                return 1f;
            }
        }

        if (FindSupport(mapUid, grid, tile) != null)
            return 0f;

        var decay = TimeSpan.FromMinutes(Math.Max(0.5f, cfg.StressDecayMinutes));
        var now = _timing.CurTime;
        var sum = 0;
        foreach (var point in mine.Stress)
        {
            if (point.Time + decay < now || (point.Tile - tile).Length > radius)
                continue;

            sum += point.Weight;
        }

        return mine.Threshold <= 0 ? 0f : Math.Clamp(sum / (float) mine.Threshold, 0f, 1f);
    }

    private bool TryGetMine(EntityUid uid, out EntityUid mapUid, out BMMineMapComponent mine, out MapGridComponent grid, out Vector2i tile)
    {
        mapUid = default;
        mine = default!;
        grid = default!;
        tile = default;

        var xform = Transform(uid);
        if (xform.MapUid is not { } map || xform.GridUid != map ||
            !TryComp(map, out BMMineMapComponent? mineComp) || !TryComp(map, out MapGridComponent? gridComp))
            return false;

        mapUid = map;
        mine = mineComp;
        grid = gridComp;
        tile = _maps.TileIndicesFor(map, gridComp, xform.Coordinates);
        return true;
    }

    private IEnumerable<EntityUid> PlayersNear(EntityCoordinates coords, float range)
    {
        foreach (var actor in _lookup.GetEntitiesInRange<ActorComponent>(coords, range))
        {
            yield return actor.Owner;
        }
    }
}

public sealed partial class BMMineSystem
{
    private void PlaceColony(EntityUid map, MapGridComponent grid, BMMineMapComponent mine, Vector2i origin,
        List<(Vector2i Tile, float Depth)> open, HashSet<Vector2i> used, System.Random rand)
    {
        bool Available(Vector2i t) =>
            t.X > 1 && t.Y > 1 && t.X < mine.Width - 2 && t.Y < mine.Height - 2 && !used.Contains(t);
        var pool = open.Where(t => Available(t.Tile) && Neighbours4.Any(d => Available(t.Tile + d)))
            .OrderByDescending(t => t.Depth).ToList();
        var room = pool.Count > 0
            ? pool[rand.Next(0, Math.Max(1, (pool.Count + 2) / 3))].Tile
            : new Vector2i(3, 3);
        var adjacent = Neighbours4.Select(d => room + d)
            .Where(Available)
            .OrderByDescending(t => IsTileFree(map, grid, origin + t))
            .ToList();
        if (adjacent.Count == 0)
            return;

        var workerTile = adjacent[0];
        foreach (var cell in new[] { room, workerTile })
        {
            used.Add(cell);
            var occupants = _maps.GetAnchoredEntities(map, grid, origin + cell).ToList();
            foreach (var occupant in occupants)
            {
                if (HasComp<BMMineRockComponent>(occupant))
                    Del(occupant);
            }
        }

        var activity = EnsureComp<BMMineActivityComponent>(map);
        var center = _maps.GridTileToLocal(map, grid, origin + room);
        var workerSpot = _maps.GridTileToLocal(map, grid, origin + workerTile);
        var core = SpawnAtPosition("BMAntlionCore", center);
        activity.Core = core;
        var worker = SpawnAtPosition("MobBMAntlionExcavator", workerSpot);
        Comp<BMAntlionCoreComponent>(core).Worker = worker;
        var digger = Comp<BMAntlionExcavatorComponent>(worker);
        digger.Core = core;
        digger.NextDig = _timing.CurTime + digger.StartDelay;
        SpawnAtPosition("BMAntlionResin", workerSpot);
        var nest = Comp<BMAntlionCoreComponent>(core);
        nest.Tunnel.Add(origin + room);
        nest.Tunnel.Add(origin + workerTile);
    }

    public bool WithinColony(EntityUid worker, EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (!TryComp<BMAntlionExcavatorComponent>(worker, out var excavator) || excavator.Core is not {} core ||
            TerminatingOrDeleted(core) || !TryComp<BMAntlionCoreComponent>(core, out var nest) ||
            nest.Worker != worker || Transform(core).GridUid != gridUid)
            return false;

        var origin = _maps.TileIndicesFor(gridUid, grid, Transform(core).Coordinates);
        if ((tile - origin).LengthSquared <= nest.TerritoryRadius * nest.TerritoryRadius)
            return true;

        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (nest.Tunnel.Contains(tile + new Vector2i(x, y)))
                return true;
        }

        return false;
    }

    public List<(Vector2i Stand, Vector2i Target)> GetDigPlan(EntityUid worker)
    {
        var result = new List<(Vector2i Stand, Vector2i Target)>();
        if (!TryGetNest(worker, out var excavator, out var nest, out var map, out var mine, out var grid, out var coreTile))
            return result;

        nest.Tunnel.Add(coreTile);
        if (nest.Tunnel.Count >= excavator.MaxTunnel || _timing.CurTime < excavator.NextDig)
            return result;

        var stop = mine.LandingRadius + excavator.StopDistance;
        var options = new List<(Vector2i Stand, Vector2i Target, float Score)>();
        var absorbed = new List<Vector2i>();
        foreach (var stand in nest.Tunnel)
        {
            if (!IsTileFree(map, grid, stand))
                continue;

            foreach (var offset in Neighbours4)
            {
                var target = stand + offset;
                if (nest.Tunnel.Contains(target))
                    continue;

                switch (GetTunnelTile(map, grid, mine, target, stop))
                {
                    case TunnelTile.Resin:
                        absorbed.Add(target);
                        continue;
                    case TunnelTile.Blocked:
                        continue;
                }

                var score = (target - mine.Landing).Length + _random.NextFloat(0f, excavator.Wander);
                options.Add((stand, target, score));
            }
        }

        foreach (var tile in absorbed)
        {
            nest.Tunnel.Add(tile);
        }

        foreach (var option in options.OrderBy(o => o.Score))
        {
            if (result.Any(r => r.Stand == option.Stand))
                continue;

            result.Add((option.Stand, option.Target));
            if (result.Count >= excavator.PlanSize)
                break;
        }

        return result;
    }

    public bool IsTunnelRock(EntityUid worker, Vector2i tile)
    {
        return TryGetNest(worker, out var excavator, out _, out var map, out var mine, out var grid, out _) &&
               GetTunnelTile(map, grid, mine, tile, mine.LandingRadius + excavator.StopDistance) == TunnelTile.Rock;
    }

    public bool Excavate(EntityUid worker, Vector2i tile, EntProtoId resin)
    {
        if (!TryGetNest(worker, out var excavator, out var nest, out var map, out var mine, out var grid, out _))
            return false;

        var kind = GetTunnelTile(map, grid, mine, tile, mine.LandingRadius + excavator.StopDistance);
        if (kind == TunnelTile.Blocked)
            return false;

        var spot = _maps.GridTileToLocal(map, grid, tile);
        if (kind == TunnelTile.Rock)
        {
            foreach (var rock in _maps.GetAnchoredEntities(map, grid, tile).ToList())
            {
                Del(rock);
            }

            _audio.PlayPvs(excavator.DigSound, spot);
        }

        if (kind != TunnelTile.Resin)
            SpawnAtPosition(resin, spot);

        nest.Tunnel.Add(tile);

        var rest = kind == TunnelTile.Rock ? excavator.DigCooldown : excavator.ClaimCooldown;
        var landing = mine.Landing;
        var distance = (tile - landing).Length - mine.LandingRadius;
        if (distance < excavator.SlowdownDistance)
        {
            var closeness = 1f - Math.Clamp(distance / Math.Max(1f, excavator.SlowdownDistance), 0f, 1f);
            rest *= 1f + (excavator.BaseSlowdown - 1f) * closeness;
        }

        excavator.NextDig = _timing.CurTime + rest;
        return true;
    }

    public bool TryGetDragGrid(EntityUid core, out EntityUid gridUid, out MapGridComponent grid, out Vector2i coreTile)
    {
        return TryGetMine(core, out gridUid, out _, out grid, out coreTile);
    }

    public BMDragTile GetDragTile(EntityUid core, Vector2i tile)
    {
        if (!TryGetMine(core, out var map, out var mine, out var grid, out _))
            return BMDragTile.Blocked;

        switch (GetTunnelTile(map, grid, mine, tile, mine.LandingRadius))
        {
            case TunnelTile.Open:
            case TunnelTile.Resin:
                return BMDragTile.Open;
            case TunnelTile.Rock:
                return BMDragTile.Rock;
        }

        return IsTileFree(map, grid, tile) ? BMDragTile.Open : BMDragTile.Blocked;
    }

    public bool DragDig(EntityUid core, Vector2i tile, SoundSpecifier? sound)
    {
        if (!TryGetMine(core, out var map, out var mine, out var grid, out _) ||
            GetTunnelTile(map, grid, mine, tile, mine.LandingRadius) != TunnelTile.Rock)
            return false;

        foreach (var rock in _maps.GetAnchoredEntities(map, grid, tile).ToList())
        {
            Del(rock);
        }

        _audio.PlayPvs(sound, _maps.GridTileToLocal(map, grid, tile));
        return true;
    }

    public void AddToColony(EntityUid worker, Vector2i tile)
    {
        if (TryGetNest(worker, out _, out var nest, out _, out _, out _, out _))
            nest.Tunnel.Add(tile);
    }

    private bool TryGetNest(EntityUid worker, out BMAntlionExcavatorComponent excavator, out BMAntlionCoreComponent nest,
        out EntityUid map, out BMMineMapComponent mine, out MapGridComponent grid, out Vector2i coreTile)
    {
        excavator = default!;
        nest = default!;
        map = default;
        mine = default!;
        grid = default!;
        coreTile = default;
        if (!TryComp(worker, out BMAntlionExcavatorComponent? digger) || digger.Core is not { } core ||
            TerminatingOrDeleted(core) || !TryComp(core, out BMAntlionCoreComponent? found) || found.Worker != worker)
            return false;

        excavator = digger;
        nest = found;
        return TryGetMine(core, out map, out mine, out grid, out coreTile);
    }

    private enum TunnelTile : byte
    {
        Blocked,
        Open,
        Rock,
        Resin,
    }

    private TunnelTile GetTunnelTile(EntityUid map, MapGridComponent grid, BMMineMapComponent mine, Vector2i tile, int stop)
    {
        var local = tile - mine.Origin;
        if (local.X < 1 || local.Y < 1 || local.X >= mine.Width - 1 || local.Y >= mine.Height - 1 ||
            Math.Max(Math.Abs(tile.X - mine.Landing.X), Math.Abs(tile.Y - mine.Landing.Y)) <= stop ||
            !_maps.TryGetTileRef(map, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return TunnelTile.Blocked;

        var occupants = _maps.GetAnchoredEntities(map, grid, tile);
        if (!occupants.MoveNext())
            return IsTileFree(map, grid, tile) ? TunnelTile.Open : TunnelTile.Blocked;

        var first = occupants.Current;
        if (occupants.MoveNext() || TerminatingOrDeleted(first))
            return TunnelTile.Blocked;

        if (HasComp<BMAntlionResinComponent>(first))
            return TunnelTile.Resin;

        return HasComp<BMMineRockComponent>(first) && !HasComp<GodmodeComponent>(first)
            ? TunnelTile.Rock
            : TunnelTile.Blocked;
    }
}

public enum BMDragTile : byte
{
    Blocked,
    Open,
    Rock,
}
