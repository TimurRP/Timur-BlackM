#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.NPC.HTN;
using Content.Shared._BlackM.Headcrab;
using Content.Shared._BlackM.Houndeye;
using Content.Shared._BlackM.Vortigaunt;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class XenMobsTest : GameTest
{
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = null!;
    [SidedDependency(Side.Server)] private SharedMindSystem _mind = null!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = null!;
    [SidedDependency(Side.Server)] private SharedStaminaSystem _stamina = null!;
    [SidedDependency(Side.Server)] private DamageableSystem _damage = null!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobState = null!;
    [SidedDependency(Side.Server)] private SharedPhysicsSystem _physics = null!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private StatusEffectsSystem _status = null!;

    private static readonly ProtoId<DamageTypePrototype> Shock = "Shock";

    public override PoolSettings PoolSettings => new() { Dirty = true };

    [Test]
    public async Task HeadcrabLeapsAndTakesOverAnIncapacitatedHumanoid()
    {
        var map = await CreateTestMap();
        EntityUid crab = default;
        EntityUid victim = default;
        EntityUid mind = default;
        EntityUid hat = default;
        var ticks = 0;
        await Server.WaitAssertion(() =>
        {
            FillFloor(map.Grid, map.Tile.Tile);
            var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            crab = SpawnXen("MobHeadcrabBlackM", start);
            victim = SSpawnAtPosition("MobHuman", start.Offset(new Vector2(2, 0)));
            Assert.That(_inventory.SpawnItemInSlot(victim, "head", "ClothingHeadHatBeret", out var oldHat), Is.True);
            hat = oldHat!.Value;
            mind = _mind.CreateMind(null, "Test headcrab").Owner;
            _mind.TransferTo(mind, crab);

            Assert.That(SComp<HeadcrabComponent>(crab).LeapActionUid, Is.Not.Null);
            Assert.That(SComp<HeadcrabComponent>(crab).GrabActionUid, Is.Not.Null);
            var leap = new HeadcrabLeapEvent { Performer = crab, Target = SComp<TransformComponent>(victim).Coordinates };
            SEntMan.EventBus.RaiseLocalEvent(crab, leap);
            Assert.That(leap.Handled, Is.True);
            Assert.That(SEntMan.HasComponent<HeadcrabLeapingComponent>(crab), Is.True);
            ticks = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<StaminaComponent>(victim).StaminaDamage, Is.GreaterThan(0));
            var coordinates = SComp<TransformComponent>(victim).Coordinates;
            _transform.SetCoordinates(crab, coordinates.Offset(new Vector2(-0.8f, 0)));
            _physics.SetLinearVelocity(crab, Vector2.Zero);
            _physics.SetLinearVelocity(victim, Vector2.Zero);
            _stamina.TakeStaminaDamage(victim, 200f);
            Assert.That(_mind.TryGetMind(crab, out var initialMind, out _), Is.True);
            Assert.That(initialMind, Is.EqualTo(mind));
            var grab = new HeadcrabGrabEvent { Performer = crab, Target = coordinates };
            SEntMan.EventBus.RaiseLocalEvent(crab, grab);
            Assert.That(grab.Handled, Is.True);
        });

        await Pair.RunTicksSync(3 * ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(crab), Is.False);
            Assert.That(SEntMan.HasComponent<HeadcrabCapturedComponent>(victim), Is.True);
            Assert.That(SComp<HandsComponent>(victim).Count, Is.EqualTo(1));
            Assert.That(_mind.TryGetMind(victim, out var newMind, out _), Is.True);
            Assert.That(newMind, Is.EqualTo(mind));
            Assert.That(_inventory.TryGetSlotEntity(victim, "head", out var parasite), Is.True);
            Assert.That(SComp<MetaDataComponent>(parasite!.Value).EntityPrototype?.ID, Is.EqualTo("ClothingHeadHeadcrab"));
            Assert.That(SComp<StaminaComponent>(victim).StaminaDamage, Is.Zero);
            Assert.That(_containers.IsEntityInContainer(hat), Is.True);
            _mobState.ChangeMobState(victim, MobState.Dead);
            Assert.That(_containers.IsEntityInContainer(hat), Is.False);
        });
    }

    [Test]
    public async Task HoundeyeScreamSlowsEnemiesAndChargeHitsThem()
    {
        var map = await CreateTestMap();
        EntityUid houndeye = default;
        EntityUid victim = default;
        var ticks = 0;
        await Server.WaitAssertion(() =>
        {
            FillFloor(map.Grid, map.Tile.Tile);
            var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            houndeye = SpawnXen("MobHoundeyeBlackM", start);
            victim = SSpawnAtPosition("MobHuman", start.Offset(new Vector2(2, 0)));
            var abilities = SComp<HoundeyeComponent>(houndeye);
            Assert.That(abilities.ScreamActionUid, Is.Not.Null);
            Assert.That(abilities.ChargeActionUid, Is.Not.Null);

            var scream = new HoundeyeScreamEvent { Performer = houndeye };
            SEntMan.EventBus.RaiseLocalEvent(houndeye, scream);
            Assert.That(scream.Handled, Is.True);
            Assert.That(SEntMan.HasComponent<HoundeyeSlowedComponent>(victim), Is.True);
            Assert.That(_damage.GetAllDamage(victim).DamageDict["Blunt"].Float(), Is.EqualTo(abilities.ScreamDamage));

            var charge = new HoundeyeChargeEvent
            {
                Performer = houndeye,
                Target = SComp<TransformComponent>(victim).Coordinates,
            };
            SEntMan.EventBus.RaiseLocalEvent(houndeye, charge);
            Assert.That(charge.Handled, Is.True);
            Assert.That(abilities.IsCharging, Is.True);
            ticks = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(ticks);
        await Server.WaitAssertion(() => Assert.That(SComp<StaminaComponent>(victim).StaminaDamage, Is.GreaterThan(0)));

        await Pair.RunTicksSync(4 * ticks);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<HoundeyeSlowedComponent>(victim), Is.False));
    }

    [Test]
    public async Task VortigauntUsesLightningStunAndHealing()
    {
        var map = await CreateTestMap();
        EntityUid vortigaunt = default;
        var ticks = 0;
        await Server.WaitAssertion(() =>
        {
            FillFloor(map.Grid, map.Tile.Tile);
            var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            vortigaunt = SpawnXen("MobVortigauntBlackM", start);
            var enemy = SSpawnAtPosition("MobHuman", start.Offset(new Vector2(2, 0)));
            var otherEnemy = SSpawnAtPosition("MobHuman", start.Offset(new Vector2(3, 1)));
            var ally = SpawnXen("MobHoundeyeStationBlackM", start.Offset(new Vector2(1, 1)));
            var abilities = SComp<VortigauntComponent>(vortigaunt);
            Assert.That(abilities.LightningActionUid, Is.Not.Null);
            Assert.That(abilities.HealActionUid, Is.Not.Null);
            Assert.That(abilities.StunWaveActionUid, Is.Not.Null);

            var lightning = new VortigauntLightningEvent
            {
                Performer = vortigaunt,
                Target = SComp<TransformComponent>(enemy).Coordinates,
            };
            SEntMan.EventBus.RaiseLocalEvent(vortigaunt, lightning);
            Assert.That(lightning.Handled, Is.True);
            Assert.That(_damage.GetAllDamage(enemy).DamageDict["Shock"].Float(), Is.GreaterThan(0));
            Assert.That(_damage.GetAllDamage(otherEnemy).DamageDict["Shock"].Float(), Is.GreaterThan(0));
            Assert.That(_damage.GetAllDamage(ally).GetTotal().Float(), Is.Zero);

            var wave = new VortigauntStunWaveEvent { Performer = vortigaunt };
            SEntMan.EventBus.RaiseLocalEvent(vortigaunt, wave);
            Assert.That(wave.Handled, Is.True);
            Assert.That(_damage.GetAllDamage(enemy).DamageDict["Blunt"].Float(), Is.GreaterThan(0));
            Assert.That(_status.HasStatusEffect(enemy, SharedStunSystem.StunId), Is.True);

            _damage.TryChangeDamage(vortigaunt, new DamageSpecifier(SProtoMan.Index(Shock), 20));
            var heal = new VortigauntHealEvent { Performer = vortigaunt };
            SEntMan.EventBus.RaiseLocalEvent(vortigaunt, heal);
            Assert.That(heal.Handled, Is.True);
            Assert.That(abilities.IsHealing, Is.True);
            ticks = SGameTiming.TickRate;
        });

        await Pair.RunTicksSync(4 * ticks);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<VortigauntComponent>(vortigaunt).IsHealing, Is.False);
            Assert.That(_damage.GetAllDamage(vortigaunt).DamageDict.GetValueOrDefault("Shock").Float(), Is.LessThan(20));
        });
    }

    [TestCase("MobHeadcrabBlackM", "MobHeadcrabStationBlackM", "XenSampleCapsuleHeadcrab")]
    [TestCase("MobHoundeyeBlackM", "MobHoundeyeStationBlackM", "XenSampleCapsuleHoundeye")]
    [TestCase("MobVortigauntBlackM", "MobVortigauntStationBlackM", "XenSampleCapsuleVortigaunt")]
    public async Task OnlyExpeditionVariantsDropSamples(string expedition, string station, string loot)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var first = SpawnXen(expedition, map.GridCoords);
            var second = SpawnXen(station, map.GridCoords);
            _mobState.ChangeMobState(first, MobState.Dead);
            _mobState.ChangeMobState(second, MobState.Dead);

            var count = 0;
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == loot)
                    count++;
            }

            Assert.That(count, Is.EqualTo(1));
        });
    }

    private EntityUid SpawnXen(string prototype, EntityCoordinates coordinates)
    {
        var entity = SSpawnAtPosition(prototype, coordinates);
        SEntMan.RemoveComponent<HTNComponent>(entity);
        return entity;
    }

    private void FillFloor(Entity<MapGridComponent> grid, Tile tile)
    {
        for (var x = -4; x <= 11; x++)
        for (var y = -4; y <= 4; y++)
            _maps.SetTile(grid, new Vector2i(x, y), tile);
    }
}
