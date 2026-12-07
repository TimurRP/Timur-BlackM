#nullable enable
using System.Numerics;
using Content.Client._BlackM.Rappel;
using Content.Client._BlackM.Rappel.UI;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._BlackM.Rappel;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using CameraEye = Robust.Shared.Graphics.Eye;
using ClientRappelSystem = Content.Client._BlackM.Rappel.RappelSystem;
using ServerRappelSystem = Content.Server._BlackM.Rappel.RappelSystem;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class RappelTest : GameTest
{
    private static readonly Vector2 ScreenCenter = new(640f, 360f);

    [SidedDependency(Side.Server)] private SharedMapSystem _maps = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = null!;
    [SidedDependency(Side.Client)] private SharedTransformSystem _clientTransform = null!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _serverUi = null!;
    [SidedDependency(Side.Client)] private SharedUserInterfaceSystem _clientUi = null!;
    [SidedDependency(Side.Client)] private ClientRappelSystem _clientRappel = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private ActionBlockerSystem _blocker = null!;
    [SidedDependency(Side.Server)] private ServerRappelSystem _rappel = null!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase(false, 0)]
    [TestCase(false, 90)]
    [TestCase(true, -90)]
    [TestCase(true, 180)]
    public async Task RappellerDescendsFromTopOfScreenAndLandsOrReturns(bool interrupt, int rotation)
    {
        var map = await CreateTestMap();
        EntityUid landingMap = default;
        MapId landingMapId = default;
        EntityUid player = default;
        EntityUid tablet = default;
        EntityUid rope = default;
        Vector2 target = default;
        NetEntity netTablet = default;
        var ticks = 0;
        await Server.WaitAssertion(() =>
        {
            FillFloor(map.Grid, map.Tile.Tile);
            landingMap = _maps.CreateMap(out landingMapId);
            var landingGrid = _maps.CreateGridEntity(landingMapId);
            FillFloor(landingGrid, map.Tile.Tile);

            var zone = SSpawnAtPosition("BlackMRappelZoneMarker", new EntityCoordinates(landingGrid, new Vector2(0.5f, 0.5f)));
            target = _transform.GetWorldPosition(zone);
            var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            rope = SSpawnAtPosition("BlackMRappelRope", start);
            var playerPosition = start.Offset(new Vector2(1, 0));
            player = SSpawnAtPosition("MobHuman", playerPosition);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, player);
            tablet = SSpawnAtPosition("BlackMRappelTablet", playerPosition);
            Assert.That(_hands.TryPickupAnyHand(player, tablet), Is.True);
            netTablet = SEntMan.GetNetEntity(tablet);
            Assert.That(_serverUi.TryOpenUi(tablet, RappelConsoleUiKey.Key, player), Is.True);

            var ropeComponent = SComp<RappelRopeComponent>(rope);
            Assert.That(_rappel.TryStartRappel((rope, ropeComponent), player), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(tablet, new RappelConsoleSelectPointMessage(target + new Vector2(30, 0))
            {
                Actor = player,
                UiKey = RappelConsoleUiKey.Key,
            });
            Assert.That(ropeComponent.Linked, Is.False);
            SEntMan.EventBus.RaiseLocalEvent(tablet, new RappelConsoleSelectPointMessage(target)
            {
                Actor = player,
                UiKey = RappelConsoleUiKey.Key,
            });
            Assert.That(ropeComponent.Linked, Is.True);
            Assert.That(SComp<RappelConsoleComponent>(tablet).Camera, Is.Not.Null);
            ticks = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(ticks);
        await Client.WaitAssertion(() =>
        {
            var clientTablet = CEntMan.GetEntity(netTablet);
            Assert.That(_clientUi.TryGetOpenUi<RappelConsoleBoundUserInterface>(clientTablet, RappelConsoleUiKey.Key, out _), Is.True);
        });

        await Server.WaitAssertion(() =>
            Assert.That(_rappel.TryStartRappel((rope, SComp<RappelRopeComponent>(rope)), player), Is.True));

        await Pair.RunTicksSync(3 * ticks);
        await Client.WaitAssertion(() => Assert.That(GetBodyScreenY(rotation), Is.LessThan(0f)));

        await Pair.RunTicksSync(2 * ticks);
        await Client.WaitAssertion(() =>
            Assert.That(GetBodyScreenY(rotation), Is.InRange(0.01f, ScreenCenter.Y - 0.01f)));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(player).MapID, Is.EqualTo(landingMapId));
            Assert.That(SEntMan.HasComponent<RappellingComponent>(player), Is.True);
            Assert.That(_blocker.CanMove(player), Is.False);
            var deployed = SEntMan.EntityQueryEnumerator<RappelDeployedRopeComponent>();
            Assert.That(deployed.MoveNext(out _, out _), Is.True);

            if (interrupt)
            {
                SEntMan.EventBus.RaiseLocalEvent(tablet, new RappelConsoleClearPointMessage
                {
                    Actor = player,
                    UiKey = RappelConsoleUiKey.Key,
                });
            }
        });

        await Pair.RunTicksSync(5 * ticks);
        await Client.WaitAssertion(() =>
        {
            var uid = Client.AttachedEntity!.Value;
            Assert.That(_clientRappel.TryGetBody(uid, out _), Is.False);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(uid).Visible, Is.True);
            var ballast = CEntMan.EntityQueryEnumerator<RappelBallastComponent, SpriteComponent>();
            Assert.That(ballast.MoveNext(out _, out _, out var ballastSprite), Is.EqualTo(!interrupt));
            if (ballastSprite != null)
                Assert.That(ballastSprite.NoRotation, Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<RappellingComponent>(player), Is.False);
            Assert.That(_blocker.CanMove(player), Is.True);
            Assert.That(SComp<TransformComponent>(player).MapID, Is.EqualTo(interrupt ? map.MapId : landingMapId));
            var ballast = SEntMan.EntityQueryEnumerator<RappelBallastComponent>();
            Assert.That(ballast.MoveNext(out _, out _), Is.EqualTo(!interrupt));
            SEntMan.DeleteEntity(landingMap);
            Assert.That(SComp<RappelRopeComponent>(rope).Linked, Is.False);
        });
    }

    private float GetBodyScreenY(int rotation)
    {
        Assert.That(Client.AttachedEntity, Is.Not.Null);
        var uid = Client.AttachedEntity!.Value;
        _clientRappel.FrameUpdate(0f);
        Assert.That(_clientRappel.TryGetBody(uid, out var sprite), Is.True);
        Assert.That(sprite.Visible, Is.False);
        var ropes = CEntMan.EntityQueryEnumerator<RappelDeployedRopeComponent>();
        Assert.That(ropes.MoveNext(out var rope, out var deployed), Is.True);
        var landing = _clientTransform.GetMapCoordinates(rope);
        var actor = _clientTransform.GetMapCoordinates(uid);
        Assert.That(actor.MapId, Is.EqualTo(landing.MapId));

        var eye = new CameraEye { Position = landing, Rotation = Angle.FromDegrees(rotation) };
        eye.GetViewMatrix(out var camera, new Vector2(32f, -32f));
        camera.Translation += ScreenCenter;
        Assert.That(Matrix3x2.Invert(camera, out var inverse), Is.True);
        var view = new RappelView(eye.Rotation, Vector2.Transform(Vector2.Zero, inverse));
        var now = CGameTiming.CurTime;
        var rappel = CEntMan.GetComponent<RappellingComponent>(uid);
        var body = Vector2.Transform(view.GetBodyPosition(actor.Position, rappel, now), camera);
        var (top, tip) = view.GetRopeSpan(landing.Position, deployed!, now);
        var ropeTop = Vector2.Transform(top, camera);
        var ropeTip = Vector2.Transform(tip, camera);

        Assert.That(ropeTop.X, Is.EqualTo(ScreenCenter.X).Within(0.01f));
        Assert.That(ropeTip.X, Is.EqualTo(ScreenCenter.X).Within(0.01f));
        Assert.That(body.X, Is.EqualTo(ScreenCenter.X).Within(0.01f));
        Assert.That(body.Y, Is.InRange(ropeTop.Y, ropeTip.Y + 2f));
        return body.Y;
    }

    private void FillFloor(Entity<MapGridComponent> grid, Tile tile)
    {
        for (var x = -5; x <= 5; x++)
        for (var y = -5; y <= 5; y++)
            _maps.SetTile(grid, new Vector2i(x, y), tile);
    }
}
