#nullable enable
using System;
using System.Numerics;
using Content.Client._BlackM.Underground;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._BlackM.Underground;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.Underground;
using Content.Shared.Cargo.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._BlackM.Underground;

public sealed class UndergroundExpeditionTest : GameTest
{
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private ServerStationSystem _stations = null!;
    [SidedDependency(Side.Server)] private CargoSystem _cargo = null!;
    [SidedDependency(Side.Server)] private IRobustRandom _random = null!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _serverUi = null!;
    [SidedDependency(Side.Client)] private SharedUserInterfaceSystem _clientUi = null!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task ContractGeneratesRoomsAndPaysAfterTheElevatorReturns()
    {
        var map = await CreateTestMap();
        EntityUid console = default;
        EntityUid player = default;
        EntityUid station = default;
        EntityUid siteMap = default;
        EntityUid cabinMap = default;
        NetEntity netConsole = default;
        var balance = 0;
        var ticks = 0;
        await Server.WaitAssertion(() =>
        {
            for (var x = -4; x <= 4; x++)
            for (var y = -4; y <= 4; y++)
                _maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            station = _stations.InitializeNewStation(new()
            {
                StationPrototype = "StandardNanotrasenStation",
                StationComponentOverrides = new(),
            }, [map.Grid.Owner]);
            var account = SComp<StationBankAccountComponent>(station).PrimaryAccount;
            balance = _cargo.GetBalanceFromAccount(station, account);

            var boarding = SSpawnAtPosition("BlackMUndergroundBoardingZone", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            console = SSpawnAtPosition("BlackMUndergroundConsole", map.GridCoords.Offset(new Vector2(0.5f, 2.5f)));
            netConsole = SEntMan.GetNetEntity(console);
            SSpawnAtPosition("BlackMElevatorDispatcher", map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            player = SSpawnAtPosition("MobHuman", SComp<TransformComponent>(boarding).Coordinates);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, player);
            Assert.That(_serverUi.TryOpenUi(console, UndergroundConsoleUiKey.Key, player), Is.True);

            _random.SetSeed(7751);
            SEntMan.EventBus.RaiseLocalEvent(console, new UndergroundMissionSelectMessage(UndergroundMission.LostResearchDisk)
            {
                Actor = player,
                UiKey = UndergroundConsoleUiKey.Key,
            });
            Start(console, player);
            Assert.That(SComp<UndergroundRunComponent>(console).Session.Phase, Is.EqualTo(UndergroundExpeditionPhase.Generating));
            ticks = SGameTiming.TickRate;
        });

        await WaitForPhase(console, UndergroundExpeditionPhase.Ready, ticks, 20);

        await Client.WaitAssertion(() =>
        {
            var clientConsole = CEntMan.GetEntity(netConsole);
            Assert.That(_clientUi.TryGetOpenUi<UndergroundConsoleBoundUserInterface>(clientConsole, UndergroundConsoleUiKey.Key, out _), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var run = SComp<UndergroundRunComponent>(console);
            Assert.That(run.Site!.Dungeons[0].Rooms, Is.Not.Empty);
            siteMap = run.Site.Map;
            cabinMap = run.Cabin!.Map;
            Start(console, player);
            Assert.That(run.OutboundAt, Is.Not.Null);
            run.OutboundAt = SGameTiming.CurTime + TimeSpan.FromSeconds(1);
        });

        await WaitForPhase(console, UndergroundExpeditionPhase.Exploring, ticks, 50);

        await Server.WaitAssertion(() =>
        {
            var run = SComp<UndergroundRunComponent>(console);
            Assert.That(SComp<TransformComponent>(player).MapUid, Is.EqualTo(siteMap));
            var targets = SEntMan.EntityQueryEnumerator<UndergroundMissionSampleComponent>();
            Assert.That(targets.MoveNext(out var disk, out var target), Is.True);
            Assert.That(target.Mission, Is.EqualTo(UndergroundMission.LostResearchDisk));
            Assert.That(SComp<MetaDataComponent>(disk).EntityPrototype?.ID, Is.EqualTo("BlackMUndergroundResearchDisk"));
            _transform.SetCoordinates(disk, SComp<TransformComponent>(player).Coordinates);
            Assert.That(_hands.TryPickupAnyHand(player, disk), Is.True);
            Assert.That(run.Session.TryRequestEarlyReturn(SGameTiming.CurTime, TimeSpan.FromSeconds(1)), Is.True);
        });

        await WaitForPhase(console, UndergroundExpeditionPhase.Idle, ticks, 50);

        await Server.WaitAssertion(() =>
        {
            var run = SComp<UndergroundRunComponent>(console);
            var account = SComp<StationBankAccountComponent>(station).PrimaryAccount;
            Assert.That(SComp<TransformComponent>(player).MapUid, Is.EqualTo(map.MapUid));
            Assert.That(run.MissionReturned, Is.True);
            Assert.That(run.MissionClaimed, Is.True);
            Assert.That(_cargo.GetBalanceFromAccount(station, account), Is.EqualTo(balance + 2500));
            Assert.That(SEntMan.EntityExists(siteMap), Is.False);
            Assert.That(SEntMan.EntityExists(cabinMap), Is.False);
        });
    }

    private void Start(EntityUid console, EntityUid player)
    {
        SEntMan.EventBus.RaiseLocalEvent(console, new UndergroundConsoleStartMessage
        {
            Actor = player,
            UiKey = UndergroundConsoleUiKey.Key,
        });
    }

    private async Task WaitForPhase(EntityUid console, UndergroundExpeditionPhase expected, int ticks, int timeoutSeconds)
    {
        var phase = UndergroundExpeditionPhase.Idle;
        for (var sec = 0; sec < timeoutSeconds; sec++)
        {
            await Pair.RunTicksSync(ticks);
            await Server.WaitAssertion(() => phase = SComp<UndergroundRunComponent>(console).Session.Phase);
            if (phase == expected)
                break;
        }

        Assert.That(phase, Is.EqualTo(expected));
    }
}
