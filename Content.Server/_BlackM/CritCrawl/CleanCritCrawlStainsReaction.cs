using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;

namespace Content.Server._BlackM.CritCrawl;

[DataDefinition]
public sealed partial class CleanCritCrawlStainsReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile, ReagentPrototype reagent, FixedPoint2 reactVolume,
        IEntityManager entityManager, List<ReagentData>? data)
    {
        return entityManager.System<CritCrawlStainCleaningSystem>().WashTile(tile, reactVolume);
    }
}
