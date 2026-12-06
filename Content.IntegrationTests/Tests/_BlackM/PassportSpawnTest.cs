#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._BlackM.Passport;
using Content.Shared._BlackM.Access;
using Content.Shared._BlackM.Passport;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class PassportSpawnTest : GameTest
{
    [SidedDependency(Side.Server)] private StationSpawningSystem _spawning = null!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = null!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Client)] private ILocalizationManager _clientLoc = null!;

    [TestCase("Captain", "Human", true)]
    [TestCase("Captain", "Diona", false)]
    [TestCase("CargoTechnician", "Human", true)]
    public async Task CrewSpawnsWithAccessCardAndCompletedPassport(string job, string species, bool hasPassportSlot)
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithName("Gordon Freeman");
            var mob = _spawning.SpawnPlayerMob(TestMap!.GridCoords, job, profile, station: null);
            var spawned = new PlayerSpawnCompleteEvent(mob, ServerSession!, job, false, true, 1, TestMap.Grid, profile);
            SEntMan.EventBus.RaiseLocalEvent(mob, spawned, broadcast: true);
            SEntMan.EventBus.RaiseLocalEvent(mob, spawned, broadcast: true);

            Assert.That(_inventory.TryGetSlotEntity(mob, "id", out var card), Is.True);
            Assert.That(STryComp<AccessCardHolderComponent>(card, out _), Is.True);
            Assert.That(_inventory.TryGetSlotEntity(mob, PassportSystem.InventorySlot, out var passport), Is.EqualTo(hasPassportSlot));

            foreach (var held in _hands.EnumerateHeld(mob))
            {
                if (!STryComp<PassportComponent>(held, out _))
                    continue;

                Assert.That(passport, Is.Null, "Passport was issued more than once");
                passport = held;
            }

            Assert.That(passport, Is.Not.Null);
            var document = SComp<PassportComponent>(passport!.Value);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(document.IsBound, Is.True);
                Assert.That(document.OwnerName, Is.EqualTo("Gordon"));
                Assert.That(document.Surname, Is.EqualTo("Freeman"));
                Assert.That(document.JobTitle, Is.EqualTo(SProtoMan.Index<JobPrototype>(job).LocalizedName));
            }
        });
    }

    [Test]
    [RunOnSide(Side.Client)]
    public async Task PassportInterfaceAndActionsHaveRussianLocalization()
    {
        Assert.That(_clientLoc.TryGetString("passport-additional-job-label", out var label), Is.True);
        Assert.That(label, Is.EqualTo("Дополнительная должность"));
        Assert.That(_clientLoc.TryGetString("passport-examine-additional-job", out var examine, ("job", "Инженер")), Is.True);
        Assert.That(examine, Does.Contain("Инженер"));
        Assert.That(_clientLoc.TryGetString("passport-checker-slot", out _), Is.True);
    }
}
