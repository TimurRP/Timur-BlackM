using System.Linq;
using System.Numerics;
using System.Text;
using Content.Server.Cargo.Systems;
using Content.Shared.Pinpointer;
using Content.Server.StationEvents.Events;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._BlackM.ZenRift;

public sealed partial class ZenRiftRuleSystem : StationEventSystem<ZenRiftRuleComponent>
{
    [Dependency] private ZenRiftSystem _rift = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private readonly List<EntityCoordinates> _pendingRiftPositions = new();

    private readonly record struct PlayerLocation(EntityUid? Grid, EntityUid? Station, MapCoordinates Coordinates);
    private readonly record struct SpawnAnchor(EntityUid Grid, EntityUid Station, MapCoordinates Coordinates, int Nearby);

    private const string KeyStart = "start";
    private const string KeyBreach = "breach";
    private const string KeyCalm = "calm";
    private const string KeyResult = "result";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZenRiftRuleComponent, ZenRiftClosedEvent>(OnRiftClosed);
        SubscribeLocalEvent<ZenRiftRuleComponent, ZenRiftMobSpawnedEvent>(OnMobSpawned);
        SubscribeLocalEvent<ZenRiftRuleComponent, ZenRiftMobNeutralizedEvent>(OnMobNeutralized);
        SubscribeLocalEvent<ZenRiftRuleComponent, ZenRiftActivatedEvent>(OnRiftActivated);
    }

    public bool TryStartIntervention(EntProtoId prototype, EntityUid station)
    {
        if (GameTicker.AddGameRule(prototype) is not { } rule)
            return false;

        if (TryComp<ZenRiftRuleComponent>(rule, out var rift))
        {
            rift.Station = station;
            if (GameTicker.StartGameRule(rule.AsNullable()) && rift.Placed)
                return true;
        }

        GameTicker.EndGameRule(rule.Owner);
        return false;
    }

    protected override void Started(Entity<ZenRiftRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);
        var (uid, comp, gameRule) = rule;

        var players = CollectPlayerLocations();
        var anchors = CollectSpawnAnchors(players, comp);
        if (comp.Station is not { } station && !TryPickStation(comp, anchors, out station))
        {
            Sawmill.Warning("ZenRift: no occupied eligible station found, ending rule.");
            ForceEndSelf(uid, gameRule);
            return;
        }

        comp.Station = station;
        var stationAnchors = anchors.Where(anchor => anchor.Station == station).ToList();
        if (stationAnchors.Count == 0)
        {
            Sawmill.Warning("ZenRift: no active players on the target station, ending rule.");
            ForceEndSelf(uid, gameRule);
            return;
        }

        var minGroup = Math.Max(comp.MinClusterPlayers, 2);
        var hasClusters = stationAnchors.Any(anchor => anchor.Nearby >= minGroup);
        if (hasClusters)
            stationAnchors.RemoveAll(anchor => anchor.Nearby < minGroup);

        var count = RobustRandom.Next(comp.MinRifts, comp.MaxRifts + 1);
        var placed = new List<EntityCoordinates>();

        for (var i = 0; i < count; i++)
        {
            if (!TryFindRiftCoordinates(comp, players, stationAnchors, hasClusters ? minGroup : 1, placed, out var coords))
                break;

            placed.Add(coords);
            _pendingRiftPositions.Add(coords);
            EntityUid rift;
            try
            {
                rift = Spawn(comp.RiftPrototype.Id, coords);
            }
            finally
            {
                _pendingRiftPositions.Remove(coords);
            }
            var budget = RobustRandom.Next(comp.MinMobsPerRift, comp.MaxMobsPerRift + 1);

            TimeSpan? openDelay = null;
            if (TryComp<ZenRiftComponent>(rift, out var riftComp))
            {
                var baseDelay = comp.OpenDelay ?? riftComp.OpenDuration;
                var stagger = TimeSpan.FromSeconds(RobustRandom.NextDouble(0, comp.OpenStagger.TotalSeconds));
                openDelay = baseDelay + stagger;
            }

            _rift.Configure(rift, uid, budget, openDelay);
            comp.Rifts.Add(rift);
        }

        if (comp.Rifts.Count == 0)
        {
            Sawmill.Warning("ZenRift: failed to place any rift, ending rule.");
            ForceEndSelf(uid, gameRule);
            return;
        }

        comp.Placed = true;
        comp.MaxEndAt = Timing.CurTime + comp.MaxDuration;

        var locations = comp.AnnounceLocations ? BuildLocationList(comp) : string.Empty;
        AnnounceOnce(comp, KeyStart, Loc.GetString(comp.StartAnnouncement, ("locations", locations)),
            comp.StartSound, comp.InfoColor);
    }

    protected override void ActiveTick(EntityUid uid, ZenRiftRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, comp, gameRule, frameTime);

        if (comp.Finished || !comp.Placed)
            return;

        comp.Rifts.RemoveWhere(r => TerminatingOrDeleted(r));
        comp.Mobs.RemoveWhere(m => !IsStationThreat(comp, m));

        var now = Timing.CurTime;

        if (now >= comp.MaxEndAt)
        {
            Finish(uid, comp);
            return;
        }

        if (comp.Rifts.Count > 0)
            return;

        if (comp.Mobs.Count == 0)
        {
            Finish(uid, comp);
            return;
        }

        if (comp.SweepEndAt == null)
        {
            comp.SweepEndAt = now + comp.SweepDuration;
            AnnounceOnce(comp, KeyCalm, Loc.GetString(comp.CalmAnnouncement), comp.CalmSound, comp.InfoColor);
        }

        if (now >= comp.SweepEndAt)
            Finish(uid, comp);
    }

    protected override void Ended(Entity<ZenRiftRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);
        var (uid, comp) = rule;

        if (!comp.Finished && comp.Placed && comp.PayOnForcedEnd)
            Finish(uid, comp, endRule: false);

        foreach (var rift in comp.Rifts.ToArray())
        {
            if (TryComp<ZenRiftComponent>(rift, out var riftComp))
            {
                riftComp.Rule = null;
                _rift.ForceClose(rift, riftComp);
            }
        }

        comp.Rifts.Clear();
        comp.Mobs.Clear();
    }

    private void OnRiftActivated(Entity<ZenRiftRuleComponent> ent, ref ZenRiftActivatedEvent args)
    {
        if (ent.Comp.Finished)
            return;

        AnnounceOnce(ent.Comp, KeyBreach, Loc.GetString(ent.Comp.BreachAnnouncement),
            ent.Comp.BreachSound, ent.Comp.BreachColor);
    }

    private void OnRiftClosed(Entity<ZenRiftRuleComponent> ent, ref ZenRiftClosedEvent args)
    {
        ent.Comp.Rifts.Remove(args.Rift);
    }

    private void OnMobSpawned(Entity<ZenRiftRuleComponent> ent, ref ZenRiftMobSpawnedEvent args)
    {
        ent.Comp.Mobs.Add(args.Mob);
        ent.Comp.TotalSpawned++;
    }

    private void OnMobNeutralized(Entity<ZenRiftRuleComponent> ent, ref ZenRiftMobNeutralizedEvent args)
    {
        if (ent.Comp.Finished)
            return;

        ent.Comp.Neutralized++;
        ent.Comp.Mobs.Remove(args.Mob);
    }

    private bool IsStationThreat(ZenRiftRuleComponent comp, EntityUid mob)
    {
        if (!_rift.IsThreat(mob))
            return false;

        return comp.Station == null || Station.GetOwningStation(mob) == comp.Station;
    }

    private void Finish(EntityUid uid, ZenRiftRuleComponent comp, bool endRule = true)
    {
        if (comp.Finished)
            return;

        comp.Finished = true;
        comp.Mobs.RemoveWhere(m => !IsStationThreat(comp, m));

        var cleared = comp.Mobs.Count == 0;

        var reward = comp.WaveReward + comp.Neutralized * comp.KillBonus;
        if (cleared)
            reward += comp.ClearBonus;

        if (comp.MaxReward > 0)
            reward = Math.Min(reward, comp.MaxReward);

        var paid = PayReward(comp, reward);

        if (cleared)
        {
            AnnounceOnce(comp, KeyResult, Loc.GetString(comp.ClearedAnnouncement, ("reward", paid)),
                comp.ClearedSound, comp.ResultColor);
        }
        else
        {
            AnnounceOnce(comp, KeyResult, Loc.GetString(comp.SurvivedAnnouncement, ("reward", paid)),
                comp.SurvivedSound, comp.ResultColor);
        }

        Sawmill.Info($"Zen rift wave finished: spawned {comp.TotalSpawned}, neutralized {comp.Neutralized}, " +
                     $"left {comp.Mobs.Count}, paid {paid}.");

        if (endRule)
            GameTicker.EndGameRule(uid);
    }

    private int PayReward(ZenRiftRuleComponent comp, int amount)
    {
        if (amount <= 0 || comp.Station is not { } station || !TryComp<StationBankAccountComponent>(station, out var bank))
            return 0;

        IReadOnlyDictionary<ProtoId<CargoAccountPrototype>, int> accounts = bank.Accounts;
        var account = comp.RewardAccount;
        if (!accounts.ContainsKey(account))
            account = bank.PrimaryAccount;

        _cargo.UpdateBankAccount((station, bank), amount, account);
        Sawmill.Info($"Zen rift reward: {amount} credited to {account} on station {ToPrettyString(station)}");
        return amount;
    }

    #region Placement

    private List<PlayerLocation> CollectPlayerLocations()
    {
        var players = new List<PlayerLocation>();
        var actors = EntityQueryEnumerator<ActorComponent, TransformComponent, MobStateComponent>();
        while (actors.MoveNext(out var uid, out var actor, out var xform, out var mobState))
        {
            if (TerminatingOrDeleted(uid) || actor.PlayerSession.Status != SessionStatus.InGame ||
                actor.PlayerSession.AttachedEntity != uid || HasComp<GhostComponent>(uid) ||
                !_mobState.IsAlive(uid, mobState) ||
                !_mind.TryGetMind(uid, out _, out var mind) || mind.OwnedEntity != uid)
                continue;

            var map = _transform.GetMapCoordinates(uid, xform);
            if (map.MapId == MapId.Nullspace)
                continue;

            EntityUid? station = null;
            if (xform.GridUid is { } grid && !TerminatingOrDeleted(grid) && HasComp<MapGridComponent>(grid))
                station = Station.GetOwningStation(grid);

            players.Add(new PlayerLocation(xform.GridUid, station, map));
        }

        return players;
    }

    private List<SpawnAnchor> CollectSpawnAnchors(List<PlayerLocation> players, ZenRiftRuleComponent comp)
    {
        var anchors = new List<SpawnAnchor>();
        var radius = Math.Max(0f, comp.PlayerClusterRadius);
        var radiusSquared = radius * radius;

        foreach (var player in players)
        {
            if (player.Grid is not { } grid || player.Station is not { } station ||
                !TryComp<StationDataComponent>(station, out var data))
                continue;

            var grids = data.Grids;
            if (!grids.Contains(grid))
                continue;

            var nearby = 0;
            foreach (var other in players)
            {
                if (other.Grid == grid && IsNear(player.Coordinates, other.Coordinates, radiusSquared))
                    nearby++;
            }

            anchors.Add(new SpawnAnchor(grid, station, player.Coordinates, nearby));
        }

        return anchors;
    }

    private bool TryPickStation(ZenRiftRuleComponent comp, List<SpawnAnchor> anchors, out EntityUid station)
    {
        station = default;

        if (!string.IsNullOrEmpty(comp.TargetStationName)
            && Station.TryGetRandomStation<StationEventEligibleComponent>(out var named,
                s => MetaData(s).EntityName.Contains(comp.TargetStationName, StringComparison.OrdinalIgnoreCase)))
        {
            station = named.Value.Owner;
            return true;
        }

        var minGroup = Math.Max(comp.MinClusterPlayers, 2);
        if (Station.TryGetRandomStation<StationEventEligibleComponent>(out var clustered,
                s => anchors.Any(anchor => anchor.Station == s && anchor.Nearby >= minGroup)))
        {
            station = clustered.Value.Owner;
            return true;
        }

        if (Station.TryGetRandomStation<StationEventEligibleComponent>(out var occupied,
                s => anchors.Any(anchor => anchor.Station == s)))
        {
            station = occupied.Value.Owner;
            return true;
        }

        return false;
    }

    private SpawnAnchor PickAnchor(List<SpawnAnchor> anchors)
    {
        var weight = RobustRandom.Next(anchors.Sum(anchor => Math.Max(1, anchor.Nearby)));
        foreach (var anchor in anchors)
        {
            weight -= Math.Max(1, anchor.Nearby);
            if (weight < 0)
                return anchor;
        }

        return anchors[^1];
    }

    private bool TryFindRiftCoordinates(ZenRiftRuleComponent comp, List<PlayerLocation> players,
        List<SpawnAnchor> anchors, int requiredNearby, List<EntityCoordinates> placed, out EntityCoordinates coords)
    {
        coords = default;
        var minDistance = Math.Max(1f, comp.MinPlayerDistance);
        var radius = comp.PlayerClusterRadius;
        if (radius <= minDistance || anchors.Count == 0)
            return false;

        var minDistanceSquared = minDistance * minDistance;
        var radiusSquared = radius * radius;
        var separation = Math.Max(1f, comp.MinRiftDistance);
        var separationSquared = separation * separation;

        for (var attempt = 0; attempt < comp.MaxPlacementAttempts; attempt++)
        {
            var anchor = PickAnchor(anchors);
            var gridUid = anchor.Grid;
            if (TerminatingOrDeleted(gridUid) ||
                !TryComp<MapGridComponent>(gridUid, out var grid) ||
                !TryComp<TransformComponent>(gridUid, out var gridXform))
                continue;

            var center = Vector2.Transform(anchor.Coordinates.Position, _transform.GetInvWorldMatrix(gridXform));
            var angle = RobustRandom.NextFloat(0f, MathF.Tau);
            var distance = MathF.Sqrt(RobustRandom.NextFloat(minDistanceSquared, radiusSquared));
            var local = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
            var tile = _map.LocalToTile(gridUid, grid, new EntityCoordinates(gridUid, local));
            if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            var candidate = _map.GridTileToLocal(gridUid, grid, tile);
            if (_lookup.AnyEntitiesIntersecting(candidate, LookupFlags.Static | LookupFlags.Dynamic) ||
                !HasFreeNeighbour(gridUid, grid, tile))
                continue;

            var mapCoords = _transform.ToMapCoordinates(candidate);
            if (mapCoords.MapId != anchor.Coordinates.MapId ||
                !IsNear(mapCoords, anchor.Coordinates, radiusSquared))
                continue;

            var nearby = 0;
            var tooClose = false;
            foreach (var player in players)
            {
                if (IsNear(mapCoords, player.Coordinates, minDistanceSquared))
                {
                    tooClose = true;
                    break;
                }

                if (player.Grid == gridUid && IsNear(mapCoords, player.Coordinates, radiusSquared))
                    nearby++;
            }

            if (tooClose || nearby < requiredNearby || IsNearRift(mapCoords, separationSquared, placed))
                continue;

            coords = candidate;
            return true;
        }

        return false;
    }

    private static bool IsNear(MapCoordinates first, MapCoordinates second, float distanceSquared)
    {
        return first.MapId == second.MapId &&
               Vector2.DistanceSquared(first.Position, second.Position) < distanceSquared;
    }

    private bool IsNearRift(MapCoordinates candidate, float distanceSquared, List<EntityCoordinates> placed)
    {
        foreach (var other in placed)
        {
            if (other.IsValid(EntityManager) &&
                IsNear(candidate, _transform.ToMapCoordinates(other), distanceSquared))
                return true;
        }

        foreach (var other in _pendingRiftPositions)
        {
            if (other.IsValid(EntityManager) &&
                IsNear(candidate, _transform.ToMapCoordinates(other), distanceSquared))
                return true;
        }

        var rifts = AllEntityQuery<ZenRiftComponent, TransformComponent>();
        while (rifts.MoveNext(out var uid, out _, out var xform))
        {
            if (!TerminatingOrDeleted(uid) && IsNear(candidate, _transform.GetMapCoordinates(uid, xform), distanceSquared))
                return true;
        }

        return false;
    }

    private bool HasFreeNeighbour(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var free = 0;
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var n = tile + new Vector2i(dx, dy);
                if (!_map.TryGetTileRef(gridUid, grid, n, out var nRef) || nRef.Tile.IsEmpty)
                    continue;

                if (_lookup.AnyEntitiesIntersecting(_map.GridTileToLocal(gridUid, grid, n), LookupFlags.Static))
                    continue;

                free++;
            }
        }

        return free >= 3;
    }

    #endregion

    #region Announcements

    private string GetLocation(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return Loc.GetString("zen-rift-location-unknown");

        return FormattedMessage.RemoveMarkupPermissive(_navMap.GetNearestBeaconString((uid, Transform(uid))));
    }

    private string BuildLocationList(ZenRiftRuleComponent comp)
    {
        var seen = new HashSet<string>();
        var sb = new StringBuilder();
        foreach (var rift in comp.Rifts)
        {
            if (TerminatingOrDeleted(rift))
                continue;

            var location = GetLocation(rift);
            if (!seen.Add(location))
                continue;

            sb.Append('\n');
            sb.Append(Loc.GetString("zen-rift-list-entry", ("location", location)));
        }

        return sb.ToString();
    }

    private void AnnounceOnce(ZenRiftRuleComponent comp, string key, string message, SoundSpecifier? sound, Color color)
    {
        if (comp.Station is not { } station || TerminatingOrDeleted(station) || !comp.Announced.Add(key))
            return;

        ChatSystem.DispatchStationAnnouncement(station, message,
            sender: Loc.GetString(comp.Sender),
            playDefaultSound: sound != null,
            announcementSound: sound,
            colorOverride: color);
    }

    #endregion
}
