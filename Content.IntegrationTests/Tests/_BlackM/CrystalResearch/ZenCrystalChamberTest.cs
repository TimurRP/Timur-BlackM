using Content.IntegrationTests.Fixtures;
using Content.Shared._BlackM.CrystalResearch;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DragDrop;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._BlackM.CrystalResearch;

public sealed class ZenCrystalChamberTest : GameTest
{
    private static readonly EntProtoId ChamberPrototype = "MachineZenCrystalChamber";
    private static readonly EntProtoId AnalyzerPrototype = "MachineArtifactAnalyzer";
    private static readonly EntProtoId BoardPrototype = "ZenCrystalChamberMachineCircuitboard";
    private static readonly EntProtoId SamplePrototype = "ZenCrystalSample";
    private static readonly EntProtoId MediumPrototype = "ZenMineralGrowthMedium";

    [Test]
    public async Task SeparatePrototypesAndWorkingSlots()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var chamber = SSpawnAtPosition(ChamberPrototype, TestMap.GridCoords);
            var analyzer = SSpawnAtPosition(AnalyzerPrototype, TestMap.GridCoords);
            var board = SSpawnAtPosition(BoardPrototype, TestMap.GridCoords);
            var sample = SSpawnAtPosition(SamplePrototype, TestMap.GridCoords);
            var medium = SSpawnAtPosition(MediumPrototype, TestMap.GridCoords);
            var comp = SComp<ZenCrystalChamberComponent>(chamber);
            var slots = SEntMan.System<ItemSlotsSystem>();

            Assert.That(comp.LidOpen, Is.True);
            Assert.That(comp.Resonator, Is.False);
            Assert.That(SEntMan.HasComponent<ArtifactAnalyzerComponent>(chamber), Is.False);
            Assert.That(SEntMan.HasComponent<ZenCrystalChamberComponent>(analyzer), Is.False);
            Assert.That(SEntMan.HasComponent<ArtifactAnalyzerComponent>(analyzer), Is.True);
            Assert.That(SComp<MachineBoardComponent>(board).Prototype, Is.EqualTo(ChamberPrototype));
            Assert.That(slots.TryGetSlot(chamber, "zen_crystal_sample", out var sampleSlot), Is.True);
            Assert.That(slots.TryGetSlot(chamber, "zen_growth_medium", out var mediumSlot), Is.True);

            var rejected = new DragDropTargetEvent(chamber, board);
            SEntMan.EventBus.RaiseLocalEvent(chamber, ref rejected);
            Assert.That(rejected.Handled, Is.False);

            var insertSample = new DragDropTargetEvent(chamber, sample);
            SEntMan.EventBus.RaiseLocalEvent(chamber, ref insertSample);
            Assert.That(insertSample.Handled, Is.True);
            Assert.That(comp.Crystal, Is.EqualTo(sample));
            Assert.That(sampleSlot!.Item, Is.EqualTo(sample));

            var insertMedium = new DragDropTargetEvent(chamber, medium);
            SEntMan.EventBus.RaiseLocalEvent(chamber, ref insertMedium);
            Assert.That(insertMedium.Handled, Is.True);
            Assert.That(mediumSlot!.Item, Is.EqualTo(medium));
        });
    }
}
