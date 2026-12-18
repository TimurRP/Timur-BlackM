using Robust.Shared.GameObjects;

namespace Content.Server._BlackM.Cargo.Workshop;

[ByRefEvent]
public struct WorkshopExportQuoteEvent
{
    public bool Handled;
    public double Price;
}

[ByRefEvent]
public struct WorkshopExportCommitEvent(EntityUid station, double maximumPrice)
{
    public EntityUid Station = station;
    public double MaximumPrice = maximumPrice;
    public bool Handled;
    public bool Accepted;
    public int Amount;
}

[ByRefEvent]
public readonly record struct WorkshopImportSpawnedEvent(EntityUid Station, EntityUid Item, int OrderId);

[ByRefEvent]
public readonly record struct WorkshopImportRefundedEvent(EntityUid Station, int OrderId);
