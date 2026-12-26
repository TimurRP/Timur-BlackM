#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Shared._BlackM.AnonymousIdentity;
using Content.Shared.Access.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Administration;

[TestOf(typeof(AnonymousIdentitySystem))]
public sealed class AdminObserverIdentityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task CharacterNameIsPrivateToTheActiveAdminObserver()
    {
        const string character = "Known Test Character";
        var map = await CreateTestMap();
        var session = ServerSession!;
        var admins = Server.ResolveDependency<IAdminManager>();
        var human = EntityUid.Invalid;
        var observer = EntityUid.Invalid;
        var adminObserver = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            observer = SSpawnAtPosition("MobObserver", map.GridCoords);
            adminObserver = SSpawnAtPosition("AdminObserver", map.GridCoords);
            SEntMan.System<MetaDataSystem>().SetEntityName(human, character);
        });
        await Pair.RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var publicName = Identity.Name(human, SEntMan);
            var publicEntity = Identity.Entity(human, SEntMan);
            Assert.That(publicName, Is.Not.EqualTo(character));
            Assert.That(publicEntity, Is.Not.EqualTo(human));

            // Having the right prototype without an authorized session is not sufficient.
            Assert.That(Identity.Name(human, SEntMan, adminObserver), Is.EqualTo(publicName));
            Assert.That(Identity.Entity(human, SEntMan, adminObserver), Is.EqualTo(publicEntity));

            admins.PromoteHost(session);
            Server.PlayerMan.SetAttachedEntity(session, observer);
            Assert.That(Identity.Name(human, SEntMan, observer), Is.EqualTo(publicName));
            Server.PlayerMan.SetAttachedEntity(session, human);
            Assert.That(Identity.Name(human, SEntMan, human), Is.EqualTo(publicName));

            Server.PlayerMan.SetAttachedEntity(session, adminObserver);
            Assert.That(Identity.Name(human, SEntMan, adminObserver), Is.EqualTo(character));
            Assert.That(Identity.Entity(human, SEntMan, adminObserver), Is.EqualTo(human));
            Assert.That(Identity.Name(human, SEntMan), Is.EqualTo(publicName));

            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(adminObserver, "id", out var card), Is.True);
            Assert.That(SComp<MetaDataComponent>(card!.Value).EntityPrototype?.ID, Is.EqualTo("UniversalIDCard"));
            Assert.That(SEntMan.HasComponent<IdCardComponent>(card.Value), Is.True);
            Assert.That(SEntMan.HasComponent<PdaComponent>(card.Value), Is.False);

            admins.DeAdmin(session);
            Assert.That(Identity.Name(human, SEntMan, adminObserver), Is.EqualTo(publicName));
            Assert.That(Identity.Entity(human, SEntMan, adminObserver), Is.EqualTo(publicEntity));
        });
    }
}
