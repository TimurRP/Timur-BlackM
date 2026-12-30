using Content.Server.StationEvents.Events;
using Content.Server._BlackM.SpawnEffects;
using Content.Shared.Audio;
using Content.Shared.GameTicking.Components;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.RiftHotspot;

public sealed partial class RiftHotspotSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAmbientSoundSystem _ambience = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<EntityUid, float> _affected = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly List<EntityUid> _remove = new();
    private readonly List<EntityCoordinates> _candidates = new();
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftHotspotComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<RiftHotspotComponent> ent, ref MapInitEvent args)
    {
        var now = _timing.CurTime;
        ent.Comp.OpenStart = now;
        Dirty(ent);

        if (!TryComp<RiftHotspotSpawnerComponent>(ent, out var spawner))
            return;

        spawner.NextSpawn = now + spawner.FirstSpawnDelay;
        _audio.PlayPvs(spawner.OpenSound, ent);
    }

    public void Configure(EntityUid uid, EntityUid rule)
    {
        if (TryComp<RiftHotspotSpawnerComponent>(uid, out var spawner))
            spawner.Rule = rule;
    }

    public void Collapse(EntityUid uid, RiftHotspotComponent? hotspot = null)
    {
        if (!Resolve(uid, ref hotspot, false) || hotspot.CollapseStart != null)
            return;

        _ambience.SetAmbience(uid, false);
        hotspot.CollapseStart = _timing.CurTime;
        Dirty(uid, hotspot);

        if (TryComp<RiftHotspotSpawnerComponent>(uid, out var spawner))
            _audio.PlayPvs(spawner.CollapseSound, Transform(uid).Coordinates);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        var now = _timing.CurTime;
        _nextUpdate = now + Interval;
        _affected.Clear();

        var query = EntityQueryEnumerator<RiftHotspotComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var hotspot, out var xform))
        {
            if (hotspot.CollapseStart is { } collapse)
            {
                if (now >= collapse + hotspot.CollapseDuration)
                    Finish(uid);

                continue;
            }

            if (TryComp<RiftHotspotSpawnerComponent>(uid, out var spawner))
                UpdateSpawner(uid, hotspot, spawner, xform, now);

            _mobs.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, hotspot.Radius, _mobs, LookupFlags.Dynamic);

            foreach (var mob in _mobs)
            {
                if (!HasComp<HumanoidProfileComponent>(mob) || !_mobState.IsAlive(mob, mob.Comp))
                    continue;

                if (!_affected.TryGetValue(mob, out var current) || hotspot.SpeedModifier < current)
                    _affected[mob] = hotspot.SpeedModifier;
            }
        }

        UpdateFear();
    }

    private void UpdateSpawner(EntityUid uid, RiftHotspotComponent hotspot, RiftHotspotSpawnerComponent spawner, TransformComponent xform, TimeSpan now)
    {
        spawner.Alive.RemoveWhere(mob => TerminatingOrDeleted(mob) || !_mobState.IsAlive(mob));

        if (hotspot.Breached || hotspot.Sealed)
            return;

        if (spawner.Spawned >= spawner.SpawnBudget)
        {
            if (spawner.Alive.Count == 0)
                Collapse(uid, hotspot);

            return;
        }

        if (now < spawner.NextSpawn)
            return;

        var min = spawner.MinSpawnInterval.TotalSeconds;
        var max = Math.Max(min, spawner.MaxSpawnInterval.TotalSeconds);
        spawner.NextSpawn = now + TimeSpan.FromSeconds(_random.NextDouble(min, max));
        SpawnBatch(uid, spawner, xform);
    }

    private void SpawnBatch(EntityUid uid, RiftHotspotSpawnerComponent spawner, TransformComponent xform)
    {
        if (spawner.Mobs.Count == 0 || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var count = _random.Next(spawner.MinBatch, spawner.MaxBatch + 1);
        count = Math.Min(count, spawner.SpawnBudget - spawner.Spawned);
        count = Math.Min(count, spawner.MaxAlive - spawner.Alive.Count);
        if (count <= 0)
            return;

        CollectCandidates(uid, spawner, (gridUid, grid), xform);
        var spawnedAny = false;

        for (var i = 0; i < count && _candidates.Count > 0; i++)
        {
            var index = _random.Next(_candidates.Count);
            var coords = _candidates[index];
            _candidates.RemoveAt(index);

            var mob = SpawnMob(spawner.Mobs, coords);

            spawner.Spawned++;
            spawner.Alive.Add(mob);
            spawnedAny = true;
        }

        if (spawnedAny)
            _audio.PlayPvs(spawner.SpawnSound, uid);
    }

    private void CollectCandidates(EntityUid uid, RiftHotspotSpawnerComponent spawner, Entity<MapGridComponent> grid, TransformComponent xform)
    {
        _candidates.Clear();
        var origin = _map.LocalToTile(grid, grid.Comp, xform.Coordinates);
        var radius = Math.Max(1, spawner.SpawnRadius);

        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                if (dx * dx + dy * dy > radius * radius)
                    continue;

                var tile = origin + new Vector2i(dx, dy);
                if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
                    continue;

                var coords = _map.GridTileToLocal(grid, grid.Comp, tile);
                if (_lookup.AnyEntitiesIntersecting(coords, LookupFlags.Static) ||
                    _lookup.GetEntitiesInRange<MobStateComponent>(coords, 0.55f, LookupFlags.Uncontained).Count > 0 ||
                    !_interaction.InRangeUnobstructed(uid, coords, range: radius * 1.5f + 1f))
                    continue;

                _candidates.Add(coords);
            }
        }
    }

    public EntityUid SpawnMob(Dictionary<EntProtoId, float> table, EntityCoordinates coords)
    {
        var overrides = new ComponentRegistry
        {
            ["MobSpawnZap"] = new(new MobSpawnZapComponent { Suppressed = true }),
        };

        return SpawnAttachedTo(_random.Pick(table).Id, coords, overrides);
    }

    private void Finish(EntityUid uid)
    {
        if (TryComp<RiftHotspotSpawnerComponent>(uid, out var spawner) && spawner.Rule is { } rule && Exists(rule))
        {
            var ev = new RiftHotspotCollapsedEvent(uid);
            RaiseLocalEvent(rule, ref ev);
        }

        QueueDel(uid);
    }

    private void UpdateFear()
    {
        _remove.Clear();
        var fearQuery = EntityQueryEnumerator<RiftFearComponent>();
        while (fearQuery.MoveNext(out var uid, out _))
        {
            if (!_affected.ContainsKey(uid))
                _remove.Add(uid);
        }

        foreach (var uid in _remove)
        {
            RemComp<RiftFearComponent>(uid);
            _popup.PopupEntity(Loc.GetString("rift-hotspot-fear-leave"), uid, uid);
        }

        foreach (var (uid, modifier) in _affected)
        {
            if (!TryComp<RiftFearComponent>(uid, out var fear))
            {
                fear = AddComp<RiftFearComponent>(uid);
                fear.SpeedModifier = modifier;
                Dirty(uid, fear);
                _popup.PopupEntity(Loc.GetString("rift-hotspot-fear-enter"), uid, uid, PopupType.MediumCaution);
            }
            else if (!MathHelper.CloseTo(fear.SpeedModifier, modifier))
            {
                fear.SpeedModifier = modifier;
                Dirty(uid, fear);
            }

            if (_random.Prob(0.15f))
                _jitter.DoJitter(uid, TimeSpan.FromSeconds(1.5), true, 3f, 4f);
        }
    }
}

public sealed partial class RiftHotspotRuleSystem : StationEventSystem<RiftHotspotRuleComponent>
{
    [Dependency] private RiftHotspotSystem _hotspot = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftHotspotRuleComponent, RiftHotspotCollapsedEvent>(OnCollapsed);
    }

    protected override void Started(Entity<RiftHotspotRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);
        var (uid, comp, gameRule) = rule;

        if (!TryPickMarker(out var coords))
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        var hotspot = Spawn(comp.Prototype, coords);
        _hotspot.Configure(hotspot, uid);
        comp.Spawned = hotspot;
    }

    private bool TryPickMarker(out EntityCoordinates coords)
    {
        coords = EntityCoordinates.Invalid;

        var busy = new List<MapCoordinates>();
        var hotspots = EntityQueryEnumerator<RiftHotspotComponent, TransformComponent>();
        while (hotspots.MoveNext(out var hotspotUid, out _, out _))
        {
            busy.Add(_transform.GetMapCoordinates(hotspotUid));
        }

        var candidates = new List<EntityCoordinates>();
        var markers = EntityQueryEnumerator<RiftHotspotSpawnMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out var markerUid, out var marker, out var xform))
        {
            if (xform.GridUid == null || TerminatingOrDeleted(markerUid))
                continue;

            var pos = _transform.GetMapCoordinates(markerUid, xform);
            var free = true;
            foreach (var other in busy)
            {
                if (other.MapId == pos.MapId && (other.Position - pos.Position).Length() < marker.BusyRadius)
                {
                    free = false;
                    break;
                }
            }

            if (free)
                candidates.Add(xform.Coordinates);
        }

        if (candidates.Count == 0)
            return false;

        coords = RobustRandom.Pick(candidates);
        return true;
    }

    private void OnCollapsed(Entity<RiftHotspotRuleComponent> ent, ref RiftHotspotCollapsedEvent args)
    {
        ent.Comp.Spawned = null;
        ForceEndSelf(ent.Owner);
    }

    protected override void Ended(Entity<RiftHotspotRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);

        if (rule.Comp.Spawned is { } hotspot && !TerminatingOrDeleted(hotspot))
            _hotspot.Collapse(hotspot);

        rule.Comp.Spawned = null;
    }
}
