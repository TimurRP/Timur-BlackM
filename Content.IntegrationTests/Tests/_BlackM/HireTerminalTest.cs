#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._BlackM.Passport;
using Content.Shared._BlackM.HireTerminal;
using Content.Shared._BlackM.Passport;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class HireTerminalTest : GameTest
{
    [SidedDependency(Side.Server)] private StationSpawningSystem _spawning = null!;
    [SidedDependency(Side.Server)] private PassportSystem _passports = null!;
    [SidedDependency(Side.Server)] private ItemSlotsSystem _slots = null!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _ui = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private SharedMindSystem _mind = null!;
    [SidedDependency(Side.Server)] private SharedRoleSystem _roles = null!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase(false)]
    [TestCase(true)]
    public async Task TerminalWritesAdditionalJobAndIssuesItsBadge(bool leaderPresent)
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var coordinates = TestMap!.GridCoords;
            const string positionId = "ExtraCargotechnician";
            var applicant = _spawning.SpawnPlayerMob(coordinates, "Passenger",
                new HumanoidCharacterProfile().WithName("Gordon Freeman"), station: null);
            var passport = _passports.SpawnAndGivePassport(applicant, "Gordon", "Freeman", "Пассажир");
            var details = SComp<PassportComponent>(passport);
            var terminal = SSpawnAtPosition("HireTerminalBM", coordinates);
            var terminalComponent = SComp<HireTerminalComponent>(terminal);

            EntityUid? leader = null;
            if (leaderPresent)
            {
                leader = _spawning.SpawnPlayerMob(coordinates, "Captain", new HumanoidCharacterProfile(), station: null);
                var session = ServerSession!;
                var mind = _mind.CreateMind(session.UserId);
                _mind.TransferTo(mind, leader.Value, mind: mind.Comp);
                _roles.MindAddJobRole(mind, jobPrototype: "Captain");
                Server.PlayerMan.SetAttachedEntity(session, leader.Value);
            }

            Assert.That(_slots.TryInsert(terminal, terminalComponent.SlotId, passport, applicant), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(terminal, new HireTerminalSubmitMessage(positionId, "") { Actor = applicant });

            if (leader is { } captain)
            {
                Assert.That(details.AdditionalJobId, Is.Empty);
                Assert.That(_ui.TryGetUiState<HireTerminalBoundUserInterfaceState>(terminal, HireTerminalUiKey.Key, out var state), Is.True);
                Assert.That(state!.Mode, Is.EqualTo(HireTerminalMode.NeedsReview));
                Assert.That(state.Pending, Has.Count.EqualTo(1));
                var application = state.Pending[0].Id;

                SEntMan.EventBus.RaiseLocalEvent(terminal, new HireTerminalApproveMessage(application) { Actor = captain });
                SEntMan.EventBus.RaiseLocalEvent(terminal, new HireTerminalClaimMessage { Actor = applicant });
            }

            Assert.That(details.AdditionalJobId, Is.EqualTo(positionId));
            Assert.That(details.AdditionalJob, Is.EqualTo(Loc.GetString("hire-position-cargotechnician")));
            Assert.That(_slots.TryGetSlot(terminal, terminalComponent.SlotId, out var slot), Is.True);
            Assert.That(slot!.Item, Is.Null);

            var badges = 0;
            var hasPassport = false;
            foreach (var held in _hands.EnumerateHeld(applicant))
            {
                hasPassport |= held == passport;
                if (SComp<MetaDataComponent>(held).EntityPrototype?.ID == "BadgeSupply")
                    badges++;
            }

            Assert.That(hasPassport, Is.True);
            Assert.That(badges, Is.EqualTo(1));
        });
    }
}
