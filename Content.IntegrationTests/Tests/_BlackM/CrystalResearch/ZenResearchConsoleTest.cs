using Content.IntegrationTests.Fixtures;
using Content.Shared._BlackM.CrystalResearch;
using Content.Shared.Construction.Components;
using Content.Shared.Research.Components;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._BlackM.CrystalResearch;

public sealed class ZenResearchConsoleTest : GameTest
{
    private static readonly EntProtoId ConsolePrototype = "ComputerZenResearchConsole";
    private static readonly EntProtoId AnalyzerConsolePrototype = "ComputerAnalysisConsole";
    private static readonly EntProtoId BoardPrototype = "ZenResearchConsoleCircuitboard";

    [Test]
    public async Task StandaloneConsoleUsesZenUiAndOwnBoard()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var console = SSpawnAtPosition(ConsolePrototype, TestMap.GridCoords);
            var analysis = SSpawnAtPosition(AnalyzerConsolePrototype, TestMap.GridCoords);
            var board = SSpawnAtPosition(BoardPrototype, TestMap.GridCoords);

            Assert.That(SEntMan.HasComponent<ZenResearchConsoleComponent>(console), Is.True);
            Assert.That(SEntMan.HasComponent<ResearchClientComponent>(console), Is.True);
            Assert.That(SEntMan.HasComponent<AnalysisConsoleComponent>(console), Is.False);
            Assert.That(SEntMan.HasComponent<AnalysisConsoleComponent>(analysis), Is.True);
            Assert.That(SEntMan.HasComponent<ZenResearchConsoleComponent>(analysis), Is.False);
            Assert.That(SComp<ComputerBoardComponent>(board).Prototype, Is.EqualTo(ConsolePrototype));
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().HasUi(console, ZenCrystalUiKey.Console), Is.True);
        });
    }
}
