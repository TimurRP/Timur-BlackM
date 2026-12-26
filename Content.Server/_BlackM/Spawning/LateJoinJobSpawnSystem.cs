using Content.Server._BlackM.Elevator;
using Content.Server.Shuttles.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Spawners.Components;
using Content.Shared.Spawners.EntitySystems;
using Content.Shared.Station.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Spawning;

public sealed partial class LateJoinJobSpawnSystem : EntitySystem
{
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawningEvent>(OnPlayerSpawning,
            before: [typeof(BlackMElevatorSystem), typeof(ServerArrivalsSystem), typeof(ContainerSpawnPointSystem), typeof(SpawnPointSystem)]);
    }

    private void OnPlayerSpawning(PlayerSpawningEvent ev)
    {
        if (ev.SpawnResult != null || _gameTicker.RunLevel != GameRunLevel.InRound)
            return;

        if (ev.Job is not { } job)
            return;

        var positions = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var point, out var xform))
        {
            if (point.SpawnType != SpawnPointType.Job || point.Job != job)
                continue;

            if (ev.Station != null && _station.GetOwningStation(uid, xform) != ev.Station)
                continue;

            positions.Add(xform.Coordinates);
        }

        if (positions.Count == 0)
            return;

        ev.SpawnResult = _stationSpawning.SpawnPlayerMob(_random.Pick(positions), job, ev.HumanoidCharacterProfile, ev.Station);
    }
}
