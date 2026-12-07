#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._BlackM.Cargo;
using Content.Server._BlackM.VoidFall;
using Content.Server.Atmos.Components;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.Cargo;
using Content.Shared._BlackM.Cargo.Delivery;
using Content.Shared._BlackM.VoidFall;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Parallax;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.ResourceManagement;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class CargoVoidFallTest : GameTest
{
    [SidedDependency(Side.Server)] private ServerStationSystem _stations = null!;
    [SidedDependency(Side.Server)] private CargoSystem _cargo = null!;
    [SidedDependency(Side.Server)] private CargoLogisticsSystem _logistics = null!;
    [SidedDependency(Side.Server)] private SharedPowerReceiverSystem _power = null!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = null!;
    [SidedDependency(Side.Server)] private BlackMVoidFallSystem _void = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _damage = null!;
    [SidedDependency(Side.Client)] private IResourceCache _resources = null!;

    public override PoolSettings PoolSettings => new() { Dirty = true };

    [Test]
    public async Task StockCargoConsolesBuyAndSellThroughLifts()
    {
        var map = await CreateTestMap();
        EntityUid station = default;
        EntityUid orderConsole = default;
        EntityUid import = default;
        EntityUid saleConsole = default;
        EntityUid export = default;
        EntityUid user = default;
        EntityUid goods = default;
        string account = "Cargo";
        var price = 0;
        var ticks = 0;

        await Server.WaitAssertion(() =>
        {
            for (var x = -5; x <= 20; x++)
            for (var y = -6; y <= 6; y++)
                _maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            var start = map.GridCoords;
            station = InitializeStation(map.Grid.Owner);
            orderConsole = SSpawnAtPosition("ComputerCargoOrders", start.Offset(new Vector2(0, -5)));
            saleConsole = SSpawnAtPosition("ComputerPalletConsole", start.Offset(new Vector2(12, -5)));
            import = SSpawnAtPosition("BlackMHeavyCargoImport", start);
            export = SSpawnAtPosition("BlackMHeavyCargoExport", start.Offset(new Vector2(12, 0)));
            user = SSpawnAtPosition("MobHuman", start.Offset(new Vector2(1, -5)));
            SEntMan.RemoveComponent<AccessReaderComponent>(orderConsole);
            _power.SetNeedsPower(import, false);
            _power.SetNeedsPower(export, false);
            account = SComp<StationBankAccountComponent>(station).PrimaryAccount.Id;
            ticks = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_power.IsPowered(import), Is.True);
            var before = _cargo.GetBalanceFromAccount(station, "Cargo");
            _cargo.UpdateBankAccount(station, 2000, "Cargo");
            SEntMan.EventBus.RaiseLocalEvent(orderConsole,
                new CargoConsoleAddOrderMessage("Test", "Supplies", "ServiceBlankIDCardsBM", 1) { Actor = user });
            var orders = SComp<StationCargoOrderDatabaseComponent>(station).Orders["Cargo"];
            Assert.That(orders, Has.Count.EqualTo(1));
            var order = orders[0];
            SEntMan.EventBus.RaiseLocalEvent(orderConsole, new CargoConsoleApproveOrderMessage(order.OrderId) { Actor = user });
            Assert.That(_cargo.GetBalanceFromAccount(station, "Cargo"), Is.EqualTo(before + 1400));
        });

        await Pair.RunTicksSync(12 * ticks);

        var beforeSale = 0;
        await Server.WaitAssertion(() =>
        {
            var boxes = SEntMan.EntityQuery<MetaDataComponent>()
                .Where(meta => meta.EntityPrototype?.ID == "BoxBlankIDCardBM").ToArray();
            Assert.That(boxes, Has.Length.EqualTo(1), $"Receiving lift state is {SComp<CargoDockComponent>(import).State}");
            goods = boxes[0].Owner;
            Assert.That(SEntMan.HasComponent<CargoTransitComponent>(goods), Is.False);
            Assert.That(SComp<TransformComponent>(goods).LocalPosition.X,
                Is.LessThan(SComp<TransformComponent>(export).LocalPosition.X - 5));
            var coords = SComp<TransformComponent>(export).Coordinates.Offset(new Vector2(0.5f, 0.5f));
            _transform.SetCoordinates(goods, coords);
            Assert.That(_logistics.GetExportQuote(map.Grid.Owner, out price, out var count, out var ready), Is.True);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(ready, Is.True);
            beforeSale = _cargo.GetBalanceFromAccount(station, account);
            SEntMan.EventBus.RaiseLocalEvent(saleConsole, new CargoPalletSellMessage { Actor = user });
            Assert.That(SEntMan.HasComponent<CargoTransitComponent>(goods), Is.True);
        });

        await Pair.RunTicksSync(12 * ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(goods), Is.False, $"Dispatch lift state is {SComp<CargoDockComponent>(export).State}");
            Assert.That(_cargo.GetBalanceFromAccount(station, account), Is.EqualTo(beforeSale + price));
        });
    }

    [Test]
    public async Task DeliveryDroneTakesLoadedCrateToDepartmentAndReturns()
    {
        var map = await CreateTestMap();
        EntityUid station = default;
        EntityUid drone = default;
        EntityUid crate = default;
        EntityUid point = default;
        EntityUid item = default;
        var balance = 0;
        var reward = 0;
        var ticks = 0;

        await Server.WaitAssertion(() =>
        {
            for (var x = -4; x <= 19; x++)
            for (var y = -4; y <= 4; y++)
                _maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            station = InitializeStation(map.Grid.Owner);
            var start = map.GridCoords;
            var terminal = SSpawnAtPosition("ComputerCargoDelivery", start.Offset(new Vector2(0, 2)));
            SEntMan.RemoveComponent<AccessReaderComponent>(terminal);
            var pad = SSpawnAtPosition("CargoDeliveryPad", start);
            drone = SSpawnAtPosition("CargoDeliveryDrone", start.Offset(new Vector2(2, 0)));
            point = SSpawnAtPosition("CargoDeliveryPointEngineering", start.Offset(new Vector2(15, 0)));
            var actor = SSpawnAtPosition("MobHuman", start.Offset(new Vector2(1, 2)));
            crate = SSpawnAtPosition("CrateCargoDelivery", SComp<TransformComponent>(pad).Coordinates);
            item = SSpawnAtPosition("Crowbar", start);
            var contents = _containers.GetContainer(crate, SharedEntityStorageSystem.ContainerName);
            Assert.That(_containers.Insert(item, contents, force: true), Is.True);
            balance = _cargo.GetBalanceFromAccount(station, "Cargo");
            reward = SComp<CargoDeliveryTerminalComponent>(terminal).Reward;

            SEntMan.EventBus.RaiseLocalEvent(terminal, new CargoDeliverySendMessage(SEntMan.GetNetEntity(point)) { Actor = actor });
            Assert.That(SComp<CargoDeliveryDroneComponent>(drone).State, Is.EqualTo(CargoDeliveryDroneState.ToPad));
            ticks = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(15 * ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<CargoDeliveryDroneComponent>(drone).State, Is.EqualTo(CargoDeliveryDroneState.Idle));
            var distance = Vector2.Distance(_transform.GetWorldPosition(crate), _transform.GetWorldPosition(point));
            Assert.That(distance, Is.LessThan(2f));
            Assert.That(_containers.IsEntityInContainer(item), Is.True);
            Assert.That(SEntMan.HasComponent<CargoDeliveryLockComponent>(crate), Is.True);
            Assert.That(_cargo.GetBalanceFromAccount(station, "Cargo"), Is.EqualTo(balance + reward));
        });
    }

    [Test]
    public async Task CaveParallaxEnablesVoidFallAndReturnsMobToFloor()
    {
        var map = await CreateTestMap();
        EntityUid mob = default;
        var ticks = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(_void.IsVoidMap(map.MapUid), Is.False);
            SEntMan.EnsureComponent<ParallaxComponent>(map.MapUid).Parallax = "BlackM";
            SEntMan.EnsureComponent<GravityComponent>(map.MapUid).Enabled = true;
            Assert.That(_void.IsVoidMap(map.MapUid), Is.True);
            mob = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<BarotraumaComponent>(mob);
            ticks = SGameTiming.TickRate;
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(_resources.TryGetResource<TextureResource>(new ResPath("/Textures/_BlackM/Parallaxes/cave_rock.png"), out _), Is.True);
            Assert.That(_resources.TryGetResource<TextureResource>(new ResPath("/Textures/_BlackM/Parallaxes/cave_shade.png"), out _), Is.True);
        });

        await Pair.RunTicksSync(ticks);

        await Server.WaitAssertion(() => _transform.SetCoordinates(mob, map.GridCoords.Offset(new Vector2(2, 0))));
        await Pair.RunTicksSync(ticks);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<BlackMVoidFallingComponent>(mob), Is.True));

        await Pair.RunTicksSync(3 * ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<BlackMVoidFallingComponent>(mob), Is.False);
            Assert.That(SComp<TransformComponent>(mob).Coordinates, Is.EqualTo(map.GridCoords.Offset(new Vector2(0.5f, 0.5f))));
            Assert.That(_damage.GetDamagePerGroup(mob)["Brute"].Float(), Is.EqualTo(10f));
        });
    }

    private EntityUid InitializeStation(EntityUid grid) => _stations.InitializeNewStation(new()
    {
        StationPrototype = "StandardNanotrasenStation",
        StationComponentOverrides = new(),
    }, [grid]);
}
