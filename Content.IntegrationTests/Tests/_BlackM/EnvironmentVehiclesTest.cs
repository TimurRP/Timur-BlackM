#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.Environment;
using Content.Shared._BlackM.Vehicles.Components;
using Content.Shared._BlackM.Vehicles.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Parallax;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class EnvironmentVehiclesTest : GameTest
{
    [SidedDependency(Side.Server)] private ServerStationSystem _stations = null!;
    [SidedDependency(Side.Server)] private AtmosphereSystem _atmos = null!;
    [SidedDependency(Side.Server)] private BMCarSystem _cars = null!;
    [SidedDependency(Side.Server)] private SharedActionsSystem _actions = null!;
    [SidedDependency(Side.Client)] private IResourceCache _resources = null!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string TestStation = """
        - type: entity
          id: TestBlackMNoSpaceStation
          parent: BaseStation
          components:
          - type: NoSpace
            mapLight: "#262E45"
            parallax: BlackMArrivalDriveDesert
        """;

    [Test]
    public async Task StationAppliesNoSpaceToItsMap()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            _stations.InitializeNewStation(new()
            {
                StationPrototype = "TestBlackMNoSpaceStation",
                StationComponentOverrides = new(),
            }, [map.Grid.Owner]);

            var noSpace = SComp<NoSpaceComponent>(map.MapUid);
            var atmosphere = SComp<MapAtmosphereComponent>(map.MapUid);
            var air = _atmos.GetTileMixture(null, map.MapUid, default);
            Assert.That(noSpace.Applied, Is.True);
            Assert.That(SComp<GravityComponent>(map.MapUid).Enabled, Is.True);
            Assert.That(atmosphere.Space, Is.False);
            Assert.That(air!.GetMoles(Gas.Oxygen), Is.EqualTo(noSpace.Oxygen));
            Assert.That(air.GetMoles(Gas.Nitrogen), Is.EqualTo(noSpace.Nitrogen));
            Assert.That(SComp<MapLightComponent>(map.MapUid).AmbientLightColor, Is.EqualTo(noSpace.MapLight));
            Assert.That(SComp<ParallaxComponent>(map.MapUid).Parallax, Is.EqualTo(noSpace.Parallax));
        });
    }

    [Test]
    public async Task SuvSeatsOccupantsStartsMovesAndReleasesThem()
    {
        var map = await CreateTestMap();
        EntityUid car = default;
        EntityUid driver = default;
        EntityUid passenger = default;
        NetEntity netCar = default;
        await Server.WaitAssertion(() =>
        {
            SComp<GravityComponent>(map.Grid.Owner).Enabled = true;
            car = SSpawnAtPosition("BlackMSecuritySUVDrivable", map.GridCoords);
            netCar = SEntMan.GetNetEntity(car);
            driver = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(1, 0)));
            passenger = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(-1, 0)));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, driver);
            var component = SComp<BMCarComponent>(car);

            Assert.That(_cars.TryEnter((car, component), driver, true), Is.True);
            Assert.That(_cars.TryEnter((car, component), passenger, false), Is.True);
            Assert.That(_cars.GetDriver(component), Is.EqualTo(driver));
            Assert.That(component.Passengers.Contains(passenger), Is.True);
            Assert.That(component.OccupantActions[passenger], Has.Count.EqualTo(1));
            Assert.That(SComp<RelayInputMoverComponent>(driver).RelayEntity, Is.EqualTo(car));

            PerformCarAction(component, driver, "ActionBMCarLights");
            PerformCarAction(component, driver, "ActionBMCarSiren");
            PerformCarAction(component, driver, "ActionBMCarHorn");
            PerformCarAction(component, driver, "ActionBMCarEngine");
            Assert.That(component.Headlights, Is.True);
            Assert.That(component.Siren, Is.True);
            Assert.That(component.Engine, Is.EqualTo(BMCarEngineState.Starting));
            component.EngineReadyAt = SGameTiming.CurTime;
            SComp<InputMoverComponent>(car).HeldMoveButtons = MoveButtons.Up;
        });

        await Pair.RunTicksSync(18);

        await Client.WaitAssertion(() =>
        {
            var clientCar = CEntMan.GetEntity(netCar);
            Assert.That(CComp<SpriteComponent>(clientCar).BaseRSI, Is.Not.Null);
            Assert.That(CComp<BMCarComponent>(clientCar).Engine, Is.EqualTo(BMCarEngineState.Running));
        });

        await Server.WaitAssertion(() =>
        {
            var component = SComp<BMCarComponent>(car);
            Assert.That(component.Engine, Is.EqualTo(BMCarEngineState.Running));
            Assert.That(SComp<PhysicsComponent>(car).LinearVelocity.LengthSquared(), Is.GreaterThan(0f));
            PerformCarAction(component, passenger, "ActionBMCarExit");
            PerformCarAction(component, driver, "ActionBMCarExit");
            Assert.That(_cars.HasOccupants(component), Is.False);
            Assert.That(component.OccupantActions, Is.Empty);
            Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(driver), Is.False);
            Assert.That(component.Engine, Is.EqualTo(BMCarEngineState.Off));
            Assert.That(component.Siren, Is.False);
        });
    }

    [Test]
    [RunOnSide(Side.Client)]
    public async Task VehicleTextureStatesLoad()
    {
        var car = _resources.GetResource<RSIResource>(new ResPath("/Textures/_BlackM/Objects/Vehicles/security_suv.rsi"));
        var marks = _resources.GetResource<RSIResource>(new ResPath("/Textures/_BlackM/Effects/tire_marks.rsi"));
        Assert.That(car.RSI.TryGetState("body", out _), Is.True);
        Assert.That(marks.RSI.TryGetState("mark", out _), Is.True);
    }

    private void PerformCarAction(BMCarComponent car, EntityUid user, string prototype)
    {
        var action = car.OccupantActions[user].Find(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID == prototype);
        Assert.That(action.IsValid(), Is.True, prototype);
        _actions.PerformAction(user, (action, SComp<ActionComponent>(action)));
    }
}
