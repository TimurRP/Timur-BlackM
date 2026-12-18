using System.Linq;
using System.Numerics;
using Content.Server._BlackM.Ams;
using Content.Server._BlackM.ZenRift;
using Content.Server.Chat.Systems;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.ZenIntervention;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Server.GameStates;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.ZenIntervention;

public sealed partial class ZenInterventionSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ChatSystem _chatSystem = default!;
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private ZenRiftRuleSystem _riftRules = default!;
    [Dependency] private GameTicker _gameTicker = default!;

    private const float SyncInterval = 1f;
    private static readonly TimeSpan AmsSurgeDuration = TimeSpan.FromMinutes(1);

    private EntityUid? _singleton;
    private bool _roundWasActive;
    private float _syncAccumulator;
    private readonly Queue<EntProtoId> _amsSpawns = new();
    private EntityUid? _amsStation;
    private TimeSpan _amsSpawnInterval;
    private TimeSpan _nextAmsSpawn;
    private int _surgeSpawnReduction;
    private bool _maxReported;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnGameRunLevelChanged);
    }

    private void OnGameRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.PostRound)
            ClearAmsHud();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _singleton = null;
        _roundWasActive = false;
        _syncAccumulator = 0f;
        _amsSpawns.Clear();
        _amsStation = null;
        _surgeSpawnReduction = 0;
        _maxReported = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_gameTicker.RunLevel != GameRunLevel.InRound)
        {
            _roundWasActive = false;
            return;
        }

        if (!_roundWasActive)
        {
            _roundWasActive = true;
            ResetState();
        }

        EnsureSingleton();

        if (_singleton is not { } uid || !TryComp<ZenInterventionComponent>(uid, out var comp))
            return;

        if (!comp.Enabled)
            return;

        Grow(uid, comp, frameTime);
        if (FindTargetStation(comp) is { } station)
        {
            if (!_maxReported && comp.Level >= comp.MaxLevel)
            {
                _maxReported = true;
                RaiseLocalEvent(new AmsInterventionReachedMaxEvent(station));
            }

            CheckBreach(comp, station);
            CheckWave(comp, station);
        }
        UpdateAmsSurge(comp);
    }

    private void Grow(EntityUid uid, ZenInterventionComponent comp, float frameTime)
    {
        if (comp.Level >= comp.MaxLevel)
            return;

        var gainPerSecond = comp.GainPerMinute / 60f;
        var newLevel = comp.Level + gainPerSecond * frameTime;

        comp.Level = newLevel >= comp.MaxLevel ? comp.MaxLevel : newLevel;

        _syncAccumulator += frameTime;
        if (_syncAccumulator >= SyncInterval || comp.Level >= comp.MaxLevel)
        {
            _syncAccumulator = 0f;
            Dirty(uid, comp);
        }
    }

    private void CheckBreach(ZenInterventionComponent comp, EntityUid station, bool gradual = false)
    {
        foreach (var threshold in comp.IntermediateBreachThresholds)
        {
            if (threshold <= 0f || threshold >= comp.BreachThreshold)
                continue;

            if (comp.Level < threshold)
            {
                comp.TriggeredIntermediateBreaches.Remove(threshold);
                continue;
            }

            if (comp.TriggeredIntermediateBreaches.Add(threshold))
                TriggerBreach(comp, station, comp.IntermediateBreachSpawnAmount, intermediate: true, gradual: gradual);
        }

        if (comp.Level < comp.BreachThreshold)
        {
            if (comp.BreachTriggered)
            {
                comp.BreachTriggered = false;
                Dirty(_singleton!.Value, comp);
            }

            return;
        }

        if (comp.BreachTriggered)
            return;

        comp.BreachTriggered = true;
        Dirty(_singleton!.Value, comp);

        TriggerBreach(comp, station, gradual: gradual);
    }

    private void CheckWave(ZenInterventionComponent comp, EntityUid station, bool gradual = false)
    {
        if (comp.Level < comp.MaxLevel)
        {
            if (comp.WaveActive)
            {
                comp.WaveActive = false;
                Dirty(_singleton!.Value, comp);
            }

            return;
        }

        var curTime = _timing.CurTime;

        if (!comp.WaveActive)
        {
            comp.WaveActive = true;
            comp.NextWaveTime = curTime + comp.WaveInterval;
            Dirty(_singleton!.Value, comp);
            SpawnWave(comp, station, comp.InitialWaveSpawnAmount, gradual);
            return;
        }

        if (curTime < comp.NextWaveTime)
            return;

        comp.NextWaveTime = curTime + comp.WaveInterval;
        Dirty(_singleton!.Value, comp);

        SpawnWave(comp, station, gradual: gradual);
    }

    public void SetAmsHud(TimeSpan? powerAt, string? location)
    {
        if (!TryGetComponent(out var comp) || _singleton is not { } uid)
            return;

        comp.AmsPowerAt = powerAt;
        comp.AmsEvacuationLocation = location;
        Dirty(uid, comp);
    }

    public void ClearAmsHud()
    {
        if (_singleton is not { } uid || TerminatingOrDeleted(uid) ||
            !TryComp<ZenInterventionComponent>(uid, out var state) ||
            (state.AmsPowerAt == null && state.AmsEvacuationLocation == null))
            return;

        state.AmsPowerAt = null;
        state.AmsEvacuationLocation = null;
        Dirty(uid, state);
    }

    public bool StartAmsSurge(EntityUid source, int spawnReduction)
    {
        if (!TryGetComponent(out var comp) || !comp.Enabled || FindTargetStation(comp, source) is not { } station)
            return false;

        _maxReported = true;
        SetLevel(comp.MaxLevel);
        if (_amsStation != station)
            _amsSpawns.Clear();

        var now = _timing.CurTime;
        var previousCount = _amsSpawns.Count;
        _surgeSpawnReduction = Math.Max(0, spawnReduction);
        try
        {
            CheckBreach(comp, station, gradual: true);
            if (comp.WaveActive && comp.NextWaveTime > now && comp.NextWaveTime <= now + AmsSurgeDuration)
                SpawnWave(comp, station, gradual: true);
            else
                CheckWave(comp, station, gradual: true);
        }
        finally
        {
            _surgeSpawnReduction = 0;
        }

        if (_amsSpawns.Count == previousCount)
        {
            comp.NextWaveTime = now + AmsSurgeDuration + comp.WaveInterval;
            Dirty(_singleton!.Value, comp);
            return false;
        }

        _amsStation = station;
        _amsSpawnInterval = AmsSurgeDuration / _amsSpawns.Count;
        _nextAmsSpawn = now + _amsSpawnInterval;
        comp.NextWaveTime = now + AmsSurgeDuration + comp.WaveInterval;
        Dirty(_singleton!.Value, comp);

        _chatSystem.DispatchGlobalAnnouncement(
            Loc.GetString("zen-intervention-announce-ams-surge"),
            sender: Loc.GetString("zen-intervention-announcer-sender"),
            announcementSound: comp.WaveSound,
            colorOverride: comp.AnnouncementColor ?? Color.Red);
        return true;
    }

    private void UpdateAmsSurge(ZenInterventionComponent comp)
    {
        if (_amsSpawns.Count == 0 || _timing.CurTime < _nextAmsSpawn)
            return;

        _nextAmsSpawn += _amsSpawnInterval;
        var prototype = _amsSpawns.Dequeue();
        if (_amsStation is { } station && TryGetRandomStationCoordinates(station, comp, out var coords))
            Spawn(prototype, coords);
    }

    private bool QueueAmsSpawns(List<EntProtoId> prototypes, int count)
    {
        if (prototypes.Count == 0 || count <= 0)
            return false;

        // The reduction applies only to the AMS wave; other waves keep their configured size.
        var skipped = Math.Min(count, _surgeSpawnReduction);
        _surgeSpawnReduction -= skipped;
        for (var i = skipped; i < count; i++)
            _amsSpawns.Enqueue(_random.Pick(prototypes));
        return skipped < count;
    }

    private bool TriggerBreach(ZenInterventionComponent comp, EntityUid station, int? spawnAmount = null, bool intermediate = false, bool gradual = false)
    {
        var count = spawnAmount ?? comp.BreachSpawnAmount;
        if (gradual)
            return QueueAmsSpawns(comp.BreachMobPrototypes, count);

        var riftRule = intermediate ? comp.IntermediateBreachRiftRule : comp.BreachRiftRule;
        if (riftRule is { } rule && _riftRules.TryStartIntervention(rule, station))
            return true;

        if (!SpawnMobs(comp, station, comp.BreachMobPrototypes, count))
            return false;

        _chatSystem.DispatchStationAnnouncement(
            station,
            Loc.GetString(intermediate ? "zen-intervention-announce-minor-breach" : "zen-intervention-announce-breach"),
            Loc.GetString("zen-intervention-announcer-sender"),
            playDefaultSound: !intermediate,
            announcementSound: comp.BreachSound,
            colorOverride: comp.AnnouncementColor);
        return true;
    }

    private bool SpawnWave(ZenInterventionComponent comp, EntityUid station, int? spawnAmount = null, bool gradual = false)
    {
        var count = spawnAmount ?? comp.WaveSpawnAmount;
        if (gradual)
            return QueueAmsSpawns(comp.WaveMobPrototypes, count);

        if (!SpawnMobs(comp, station, comp.WaveMobPrototypes, count))
            return false;

        _chatSystem.DispatchStationAnnouncement(
            station,
            Loc.GetString("zen-intervention-announce-wave"),
            Loc.GetString("zen-intervention-announcer-sender"),
            playDefaultSound: true,
            announcementSound: comp.WaveSound,
            colorOverride: comp.AnnouncementColor);
        return true;
    }

    private bool SpawnMobs(ZenInterventionComponent comp, EntityUid station, List<EntProtoId> prototypes, int count)
    {
        if (prototypes.Count == 0)
            return false;

        var spawned = false;
        for (var i = 0; i < count; i++)
        {
            if (!TryGetRandomStationCoordinates(station, comp, out var coords))
                continue;

            Spawn(_random.Pick(prototypes), coords);
            spawned = true;
        }

        return spawned;
    }

    private void EnsureSingleton()
    {
        if (_singleton is { } uid && Exists(uid))
            return;

        _singleton = Spawn("ZenInterventionSingletonBlackM", MapCoordinates.Nullspace);

        _pvsOverride.AddGlobalOverride(_singleton.Value);
    }

    private EntityUid? FindTargetStation(ZenInterventionComponent comp, EntityUid? source = null, bool anyStation = false)
    {
        if (source is { } origin && !TerminatingOrDeleted(origin)
            && _station.GetOwningStation(origin) is { } owning && HasStationGrids(owning))
            return owning;

        EntityUid? namedStation = null;
        var query = AllEntityQuery<StationDataComponent>();
        while (query.MoveNext(out var uid, out var data))
        {
            if (data.Grids.Count == 0 || TerminatingOrDeleted(uid))
                continue;
            if (HasComp<ZenInterventionStationComponent>(uid))
                return uid;
            if (!string.IsNullOrWhiteSpace(comp.TargetStationName)
                && Name(uid).Contains(comp.TargetStationName, StringComparison.OrdinalIgnoreCase))
                namedStation ??= uid;
        }

        if (namedStation == null && anyStation && _station.TryGetRandomStation(out var eligible, HasStationGrids))
            return eligible.Value.Owner;

        return namedStation;
    }

    private bool HasStationGrids(EntityUid station) =>
        TryComp<StationDataComponent>(station, out var data) && data.Grids.Count > 0 && !TerminatingOrDeleted(station);

    private bool TryGetRandomStationCoordinates(EntityUid stationUid, ZenInterventionComponent comp, out EntityCoordinates coords)
    {
        coords = default;

        if (!TryComp<StationDataComponent>(stationUid, out var stationData))
            return false;

        var grids = stationData.Grids.ToList();
        if (grids.Count == 0)
            return false;

        for (var attempt = 0; attempt < comp.MaxPlacementAttempts; attempt++)
        {
            var gridUid = _random.Pick(grids);

            if (!TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            var bounds = grid.LocalAABB;
            if (bounds.IsEmpty())
                continue;

            var randomLocal = new Vector2(
                _random.NextFloat(bounds.Left, bounds.Right),
                _random.NextFloat(bounds.Bottom, bounds.Top));

            var candidate = new EntityCoordinates(gridUid, randomLocal);

            var tileRef = _map.GetTileRef(gridUid, grid, candidate);
            if (tileRef.Tile.IsEmpty)
                continue;

            if (_lookup.AnyEntitiesIntersecting(candidate, LookupFlags.Static))
                continue;

            coords = candidate;
            return true;
        }

        return false;
    }

    public float GetLevel()
    {
        if (_singleton is { } uid && TryComp<ZenInterventionComponent>(uid, out var comp))
            return comp.Level;

        return 0f;
    }

    public void SetLevel(float value)
    {
        EnsureSingleton();

        if (_singleton is not { } uid || !TryComp<ZenInterventionComponent>(uid, out var comp))
            return;

        comp.Level = value < 0f ? 0f : value > comp.MaxLevel ? comp.MaxLevel : value;
        Dirty(uid, comp);
    }

    public void AdjustLevel(float delta)
    {
        EnsureSingleton();

        if (_singleton is not { } uid || !TryComp<ZenInterventionComponent>(uid, out var comp))
            return;

        SetLevel(comp.Level + delta);
    }

    public bool TryGetComponent(out ZenInterventionComponent comp)
    {
        EnsureSingleton();

        if (_singleton is { } uid && TryComp(uid, out comp!))
            return true;

        comp = default!;
        return false;
    }

    public bool ForceTriggerBreach(EntityUid? source = null)
    {
        if (!TryGetComponent(out var comp) || FindTargetStation(comp, source, anyStation: true) is not { } station
            || !TriggerBreach(comp, station))
            return false;

        comp.BreachTriggered = true;
        Dirty(_singleton!.Value, comp);
        return true;
    }

    public bool ForceSpawnWave(EntityUid? source = null)
    {
        return TryGetComponent(out var comp) && FindTargetStation(comp, source, anyStation: true) is { } station
            && SpawnWave(comp, station);
    }

    public void ResetState()
    {
        if (!TryGetComponent(out var comp))
            return;

        _maxReported = false;
        _surgeSpawnReduction = 0;
        comp.AmsPowerAt = null;
        comp.AmsEvacuationLocation = null;
        comp.Level = 0f;
        comp.TriggeredIntermediateBreaches.Clear();
        comp.BreachTriggered = false;
        comp.WaveActive = false;
        comp.NextWaveTime = TimeSpan.Zero;
        _amsSpawns.Clear();
        _amsStation = null;
        _syncAccumulator = 0f;
        Dirty(_singleton!.Value, comp);
    }
}
