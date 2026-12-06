#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Doors.Systems;
using Content.Server._BlackM.Elevator;
using Content.Server._BlackM.Passport;
using Content.Shared._BlackM.Elevator;
using Content.Shared.Doors.Components;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class ElevatorTest : GameTest
{
    [SidedDependency(Side.Server)] private StationSpawningSystem _spawning = null!;
    [SidedDependency(Side.Server)] private IGameTiming _timing = null!;
    [SidedDependency(Side.Server)] private PassportSystem _passport = null!;
    [SidedDependency(Side.Server)] private DoorSystem _doors = null!;
    [SidedDependency(Side.Server)] private OccluderSystem _occluders = null!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = null!;

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string ElevatorStation = """
        - type: entity
          id: TestBlackMElevatorStation
          parent: [BaseStation, BaseStationJobsSpawning]
          components:
          - type: BlackMElevatorStation
            elevatorMap: /Maps/_BlackM/Elevator/elevator.yml
            arrivalDrive: false
        """;

    [Test]
    public async Task WideDoorBlocksSightAcrossAllFiveTilesWhenClosed()
    {
        var map = await CreateTestMap();
        var center = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
        EntityUid door = default;

        await Server.WaitAssertion(() =>
        {
            for (var column = -2; column <= 2; column++)
            {
                _maps.SetTile(map.Grid, new Vector2i(column, 0), map.Tile.Tile);
            }

            door = SSpawnAtPosition("BlackMWideElevatorDoor", center);
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
            AssertSightAcrossDoor(false);
            Assert.That(_doors.TryOpen(door, quiet: true), Is.True);
        });

        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
            AssertSightAcrossDoor(true);
        });

        void AssertSightAcrossDoor(bool expectedVisible)
        {
            for (var column = -2; column <= 2; column++)
            {
                var from = _transform.ToMapCoordinates(center.Offset(new Vector2(column, -1)));
                var to = _transform.ToMapCoordinates(center.Offset(new Vector2(column, 1)));
                var visible = _occluders.InRangeUnoccluded(from, to, 3f, ignoreTouching: false);
                Assert.That(visible, Is.EqualTo(expectedVisible), $"Door tile offset {column}");
            }
        }
    }

    [Test]
    public async Task StationSpawnsPassengersInCabinAndDeliversThemToDestination()
    {
        await CreateTestMap();

        EntityUid passenger = default;
        EntityUid destination = default;
        await Server.WaitAssertion(() =>
        {
            var station = SSpawn("TestBlackMElevatorStation");
            var elevator = SComp<BlackMElevatorStationComponent>(station);
            destination = SSpawnAtPosition("BlackMElevatorDestination", TestMap!.GridCoords);

            var spawned = _spawning.SpawnPlayerCharacterOnStation(station, "Passenger", new HumanoidCharacterProfile());
            Assert.That(spawned, Is.Not.Null);
            Assert.That(elevator.Elevator, Is.Not.Null);
            passenger = spawned!.Value;

            var controller = SComp<BlackMElevatorComponent>(elevator.Elevator!.Value);
            Assert.That(controller.State, Is.EqualTo(BlackMElevatorState.Boarding));
            Assert.That(controller.Passengers, Does.Contain(passenger));
            Assert.That(SComp<TransformComponent>(passenger).MapID, Is.EqualTo(elevator.ElevatorMapId));
            Assert.That(SComp<TransformComponent>(passenger).MapID, Is.Not.EqualTo(SComp<TransformComponent>(destination).MapID));

            controller.BoardingEnd = TimeSpan.Zero;
            controller.DescentTime = 0f;
        });

        await Pair.RunTicksSync(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(passenger).Coordinates, Is.EqualTo(SComp<TransformComponent>(destination).Coordinates));
        });
    }

    [Test]
    public async Task ArrivalDriveStopsAtCheckpointAndTransfersPassengerToCabin()
    {
        await CreateTestMap();

        EntityUid passenger = default;
        EntityUid car = default;
        EntityUid cabin = default;
        EntityUid sceneMap = default;
        EntityUid destination = default;
        await Server.WaitAssertion(() =>
        {
            destination = SSpawnAtPosition("BlackMElevatorDestination", TestMap!.GridCoords);
            var station = SSpawn("TestBlackMElevatorStation");
            var config = SComp<BlackMElevatorStationComponent>(station);
            config.ArrivalDrive = true;
            config.ArrivalDriveDuration = 20f;
            config.ArrivalDriveGManChance = 0f;
            var spawned = _spawning.SpawnPlayerCharacterOnStation(station, "Passenger", new HumanoidCharacterProfile());
            Assert.That(spawned, Is.Not.Null);
            passenger = spawned!.Value;
            cabin = config.Elevator!.Value;
            _passport.SpawnAndGivePassport(passenger, "Гордон", "Фримен", "Пассажир");

            car = SComp<TransformComponent>(passenger).ParentUid;
            var state = SComp<BlackMArrivalDriveStateComponent>(car);
            sceneMap = state.SceneMap;
            Assert.That(state.Rider, Is.EqualTo(passenger));
            Assert.That(state.Guards, Has.Count.EqualTo(2));
            Assert.That(SComp<TransformComponent>(passenger).MapUid, Is.EqualTo(sceneMap));
            Assert.That(SComp<BlackMElevatorComponent>(cabin).Passengers, Does.Not.Contain(passenger));
            state.Spawned = _timing.CurTime - TimeSpan.FromSeconds(5);
        });

        await Pair.RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var state = SComp<BlackMArrivalDriveStateComponent>(car);
            Assert.That(state.Started, Is.True);
            state.Start = _timing.CurTime - TimeSpan.FromSeconds(state.Duration);
        });

        await Pair.RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var state = SComp<BlackMArrivalDriveStateComponent>(car);
            Assert.That(state.Phase, Is.EqualTo(1));
            Assert.That(state.Steps.Exists(step => step.Kind == BlackMArrivalDriveStepKind.HandOver), Is.True);
            Assert.That(SComp<BlackMArrivalDriveCarComponent>(car).FakeSpeed, Is.Zero);
            state.PhaseStart = _timing.CurTime - TimeSpan.FromSeconds(121);
        });

        await Pair.RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var state = SComp<BlackMArrivalDriveStateComponent>(car);
            Assert.That(state.Phase, Is.EqualTo(2));
            state.PhaseStart = _timing.CurTime - TimeSpan.FromSeconds(5);
        });

        await Pair.RunTicksSync(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(sceneMap), Is.False);
            Assert.That(SEntMan.HasComponent<BlackMArrivalDriveRiderComponent>(passenger), Is.False);
            var controller = SComp<BlackMElevatorComponent>(cabin);
            Assert.That(controller.Passengers, Does.Contain(passenger));
            Assert.That(SComp<TransformComponent>(passenger).MapUid, Is.EqualTo(SComp<TransformComponent>(cabin).MapUid));
            controller.BoardingEnd = TimeSpan.Zero;
            controller.DescentTime = 0f;
        });

        await Pair.RunTicksSync(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(passenger).Coordinates, Is.EqualTo(SComp<TransformComponent>(destination).Coordinates));
        });
    }
}
