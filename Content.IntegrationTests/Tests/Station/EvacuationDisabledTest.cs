#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Access.Components;
using Content.Server.Communications;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._BlackM.CCVar;
using Content.Shared.CCVar;
using Content.Shared.Communications;
using Content.Shared.GameTicking;
using Content.Shared.RoundEnd;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Station;

[TestOf(typeof(EmergencyShuttleSystem))]
public sealed class EvacuationDisabledTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
        Dirty = true,
        Map = "Saltern",
    };

    [Test]
    public async Task DisabledByDefaultWithZeroOrOnePlayer()
    {
        var cfg = Server.CfgMan;
        var ticker = Server.System<ServerGameTicker>();
        var roundEnd = Server.System<RoundEndSystem>();
        var evac = Server.System<EmergencyShuttleSystem>();
        var players = Server.ResolveDependency<IPlayerManager>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(cfg.GetCVar(BlackMCVars.EmergencyEvacuationEnabled), Is.False);
            cfg.SetCVar(CCVars.EmergencyShuttleEnabled, true);
            cfg.SetCVar(CCVars.EmergencyShuttleAutoCallTime, 1);
            cfg.SetCVar(CCVars.EmergencyShuttleAutoCallExtensionTime, 1);
            cfg.SetCVar(Robust.Shared.CVars.GameAutoPauseEmpty, false);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(players.PlayerCount, Is.EqualTo(1));
            AssertNoEvacuation();
            Assert.That(SEntMan.Count<StationCentcommComponent>(), Is.EqualTo(1));
            Assert.That(evac.GetCentcommMaps(), Has.Count.EqualTo(1));

            var actor = ServerSession?.AttachedEntity ?? throw new InvalidOperationException("Test player did not join the round.");
            var coordinates = SEntMan.GetComponent<TransformComponent>(actor).Coordinates;
            var console = SEntMan.SpawnEntity("ComputerComms", coordinates);
            SEntMan.RemoveComponent<AccessReaderComponent>(console);
            SEntMan.GetComponent<CommunicationsConsoleComponent>(console).CanShuttle = true;
            SEntMan.EventBus.RaiseLocalEvent(console, new CommunicationsConsoleCallEmergencyShuttleMessage { Actor = actor });
            SEntMan.EventBus.RaiseLocalEvent(console, new CommunicationsConsoleRecallEmergencyShuttleMessage { Actor = actor });

            roundEnd.RequestRoundEnd();
            roundEnd.RequestRoundEnd(TimeSpan.FromMilliseconds(50), checkCooldown: false, cantRecall: true);
            roundEnd.DoRoundEndBehavior(RoundEndBehavior.ShuttleCall, TimeSpan.FromMilliseconds(50));
            Assert.That(evac.DockSingleEmergencyShuttle(EntityUid.Invalid), Is.Null);
            Assert.That(evac.EarlyLaunch(), Is.False);
            Assert.That(evac.DelayEmergencyRoundEnd(), Is.False);
            roundEnd.AutoCallStartTime = SGameTiming.CurTime - TimeSpan.FromMinutes(2);
        });

        await Pair.WaitCommand("callshuttle 0:01");
        await Pair.WaitCommand("recallshuttle");
        await Pair.WaitCommand("dockemergencyshuttle");
        await Pair.WaitCommand("launchemergencyshuttle");
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(AssertNoEvacuation);

        await Pair.Disconnect("Evacuation population test");
        var zeroPlayerTime = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            Assert.That(players.PlayerCount, Is.Zero);
            zeroPlayerTime = SGameTiming.CurTime;
            roundEnd.AutoCallStartTime = zeroPlayerTime - TimeSpan.FromMinutes(2);
        });
        await Server.WaitRunTicks(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SGameTiming.CurTime, Is.GreaterThan(zeroPlayerTime));
            Assert.That(roundEnd.AutoCallStartTime, Is.EqualTo(zeroPlayerTime - TimeSpan.FromMinutes(2)));
            AssertNoEvacuation();
            Assert.That(evac.GetCentcommMaps(), Has.Count.EqualTo(1));
            cfg.SetCVar(CCVars.GameLobbyEnabled, true);
            roundEnd.EndRound(TimeSpan.FromMilliseconds(100));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        });
        await Server.WaitRunTicks(8);
        await Server.WaitAssertion(() => Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby)));

        void AssertNoEvacuation()
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(roundEnd.CanCallOrRecall(), Is.False);
            Assert.That(roundEnd.IsRoundEndRequested(), Is.False);
            Assert.That(roundEnd.LastCountdownStart, Is.Null);
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Null);
            Assert.That(evac.EmergencyShuttleArrived, Is.False);
            Assert.That(evac.ShuttlesLeft, Is.False);
            Assert.That(SEntMan.Count<EmergencyShuttleComponent>(), Is.Zero);
        }
    }

    [Test]
    public async Task TurningOffCancelsQueuedArrivalAndLeavesDirectEndWorking()
    {
        var cfg = Server.CfgMan;
        var ticker = Server.System<ServerGameTicker>();
        var roundEnd = Server.System<RoundEndSystem>();
        var evac = Server.System<EmergencyShuttleSystem>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(cfg.GetCVar(CCVars.EmergencyShuttleEnabled), Is.False);
            cfg.SetCVar(BlackMCVars.EmergencyEvacuationEnabled, true);
            roundEnd.RequestRoundEnd(TimeSpan.FromMilliseconds(100), checkCooldown: false, cantRecall: true);
            Assert.That(roundEnd.IsRoundEndRequested(), Is.True);
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Not.Null);

            cfg.SetCVar(BlackMCVars.EmergencyEvacuationEnabled, false);
            Assert.That(roundEnd.IsRoundEndRequested(), Is.False);
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Null);
            Assert.That(roundEnd.CantRecall, Is.False);
            evac.DockEmergencyShuttle();
        });
        await Server.WaitRunTicks(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(evac.EmergencyShuttleArrived, Is.False);
            roundEnd.DoRoundEndBehavior(RoundEndBehavior.InstantEnd, TimeSpan.Zero);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        });
    }
}
