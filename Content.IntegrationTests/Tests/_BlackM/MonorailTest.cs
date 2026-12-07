#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._BlackM.Monorail;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class MonorailTest : GameTest
{
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = null!;
    [SidedDependency(Side.Server)] private FixtureSystem _fixtures = null!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task CarCarriesPassengerBetweenStationsAndReturns()
    {
        var map = await CreateTestMap();
        var start = new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f));
        var destination = start.Offset(new Vector2(0, 12));
        EntityUid firstStop = default;
        EntityUid lastStop = default;
        EntityUid firstBoard = default;
        EntityUid lastBoard = default;
        EntityUid car = default;
        EntityUid passenger = default;
        NetEntity netCar = default;
        NetEntity netBoard = default;
        var ticksPerSecond = 0;

        await Server.WaitAssertion(() =>
        {
            for (var x = -1; x <= 3; x++)
            {
                for (var y = -3; y <= 15; y++)
                    _maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            firstStop = SSpawnAtPosition("BlackMMonorailTrackStation", start);
            SComp<MonorailStopComponent>(firstStop).StopName = "Лаборатория";
            for (var y = 1; y < 12; y++)
                SSpawnAtPosition("BlackMMonorailTrack", start.Offset(new Vector2(0, y)));

            lastStop = SSpawnAtPosition("BlackMMonorailTrackStation", destination);
            SComp<MonorailStopComponent>(lastStop).StopName = "Сектор Ё";
            firstBoard = SSpawnAtPosition("BlackMMonorailArrivalBoard", start.Offset(new Vector2(3, 0)));
            lastBoard = SSpawnAtPosition("BlackMMonorailArrivalBoardWall", destination.Offset(new Vector2(3, 0)));
            car = SSpawnAtPosition("BlackMMonorailCar", start);
            netCar = SEntMan.GetNetEntity(car);
            netBoard = SEntMan.GetNetEntity(lastBoard);
            passenger = SSpawnAtPosition("MobHuman", start);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, passenger);

            var component = SComp<MonorailCarComponent>(car);
            component.MaxSpeed = 6f;
            component.Acceleration = 6f;
            component.DepartureWarning = 0.5f;
            component.DoorCloseTime = 0.25f;
            ticksPerSecond = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(ticksPerSecond);

        await Server.WaitAssertion(() =>
        {
            var component = SComp<MonorailCarComponent>(car);
            Assert.That(component.StopEntities, Is.EqualTo(new[] { firstStop, lastStop }));
            Assert.That(component.State, Is.EqualTo(MonorailCarState.Dwelling));
            Assert.That(SComp<MonorailArrivalBoardComponent>(firstBoard).Status, Is.EqualTo(MonorailBoardStatus.Boarding));
            Assert.That(SComp<MonorailArrivalBoardComponent>(lastBoard).Status, Is.EqualTo(MonorailBoardStatus.Arriving));
            Assert.That(SComp<TransformComponent>(passenger).ParentUid, Is.EqualTo(car));
            Assert.That(_fixtures.GetFixtureOrNull(car, "doorLeft")!.Hard, Is.False);
            component.NextDeparture = SGameTiming.CurTime + TimeSpan.FromSeconds(0.5);
        });

        await Pair.RunTicksSync(ticksPerSecond);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MonorailCarComponent>(car).State, Is.EqualTo(MonorailCarState.Moving));
            Assert.That(_fixtures.GetFixtureOrNull(car, "doorLeft")!.Hard, Is.True);
        });
        await Client.WaitAssertion(() =>
        {
            var clientCar = CEntMan.GetEntity(netCar);
            Assert.That(CComp<SpriteComponent>(clientCar).BaseRSI, Is.Not.Null);
            Assert.That(CComp<MonorailCarComponent>(clientCar).Moving, Is.True);
        });

        await Pair.RunTicksSync(4 * ticksPerSecond);

        await Server.WaitAssertion(() =>
        {
            var component = SComp<MonorailCarComponent>(car);
            Assert.That(component.State, Is.EqualTo(MonorailCarState.Dwelling));
            Assert.That(component.StopEntities[component.StopIndex], Is.EqualTo(lastStop));
            Assert.That(SComp<TransformComponent>(car).Coordinates, Is.EqualTo(destination));
            Assert.That(SComp<TransformComponent>(passenger).ParentUid, Is.EqualTo(car));
            Assert.That(_fixtures.GetFixtureOrNull(car, "doorLeft")!.Hard, Is.False);
            Assert.That(SComp<MonorailArrivalBoardComponent>(lastBoard).Status, Is.EqualTo(MonorailBoardStatus.Boarding));
            component.NextDeparture = SGameTiming.CurTime + TimeSpan.FromSeconds(0.5);
        });
        await Client.WaitAssertion(() =>
        {
            var clientBoard = CEntMan.GetEntity(netBoard);
            Assert.That(CComp<MonorailArrivalBoardComponent>(clientBoard).Status, Is.EqualTo(MonorailBoardStatus.Boarding));
        });

        await Pair.RunTicksSync(5 * ticksPerSecond);

        await Server.WaitAssertion(() =>
        {
            var component = SComp<MonorailCarComponent>(car);
            Assert.That(component.State, Is.EqualTo(MonorailCarState.Dwelling));
            Assert.That(component.StopEntities[component.StopIndex], Is.EqualTo(firstStop));
            Assert.That(SComp<TransformComponent>(car).Coordinates, Is.EqualTo(start));
        });
    }
}
