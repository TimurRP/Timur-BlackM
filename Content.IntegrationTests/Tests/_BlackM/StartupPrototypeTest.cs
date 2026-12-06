#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class StartupPrototypeTest : GameTest
{
    [SidedDependency(Side.Client)] private IResourceCache _resources = null!;

    [Test]
    [RunOnSide(Side.Client)]
    public async Task ElevatorRockWallLoadsItsSprite()
    {
        var wall = CSpawn("WallBmesaIndestructible");
        Assert.That(CComp<SpriteComponent>(wall).BaseRSI, Is.Not.Null);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public async Task LightningVariantsLoadTheirInheritedFixture()
    {
        string[] variants = ["Spark", "Lightning", "LightningRevenant", "ChargedLightning", "SuperchargedLightning", "HyperchargedLightning"];
        using (Assert.EnterMultipleScope())
        {
            foreach (var variant in variants)
                Assert.That(SProtoMan.TryIndex<EntityPrototype>(variant, out _), Is.True, variant);
        }
    }

    [Test]
    [RunOnSide(Side.Client)]
    public async Task ArrivalDriveLoadsItsSpritesAndRadio()
    {
        string[] prototypes =
        [
            "BlackMArrivalDriveSUV", "BlackMArrivalDriveGuardFlashlight", "BlackMArrivalDriveGuardArmed",
            "BlackMArrivalDriveGMan", "BlackMArrivalDriveStreetlight", "BlackMDecorStreetlightBroken",
            "BlackMDecorRoadRailCrossing", "BlackMDecorRoadSignCheckpoint", "BlackMDecorDesertYucca",
            "BlackMDecorDesertYuccaBranched", "BlackMDecorRockLedge", "BlackMDecorRubbleSmall",
            "BlackMDecorTire", "BlackMDecorBarrelTipped", "BlackMDecorPalletStack", "BlackMDecorBarbedWireFence",
            "BlackMDecorBrickPile", "BlackMSignLiftWall", "BlackMSignLiftDirectional",
        ];
        foreach (var prototype in prototypes)
        {
            var entity = CSpawn(prototype);
            Assert.That(CComp<SpriteComponent>(entity).BaseRSI, Is.Not.Null, prototype);
        }

        foreach (var id in new[] { "BlackMArrivalDriveRadio", "BlackMArrivalDriveRadioStatic" })
        {
            var collection = CProtoMan.Index<SoundCollectionPrototype>(id);
            Assert.That(collection.PickFiles, Is.Not.Empty, id);
            foreach (var path in collection.PickFiles)
                Assert.That(_resources.TryGetResource<AudioResource>(path, out _), Is.True, path.ToString());
        }
    }
}
