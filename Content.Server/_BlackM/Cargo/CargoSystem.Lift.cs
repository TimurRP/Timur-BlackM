using Content.Server._BlackM.Cargo;
using Content.Shared._BlackM.Cargo;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Robust.Shared.Map;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    public readonly record struct LiftExportLot(EntityUid Item, HashSet<EntityUid> Snapshot, double Quoted);

    public bool LiftSpawnDelivery(CargoOrderData order, EntityCoordinates at, out EntityUid item, out EntityUid invoice)
    {
        return FulfillOrder(order, order.Account, at, "PaperCargoInvoice", out item, out invoice);
    }

    public bool LiftCanExport(EntityUid uid, out double price)
    {
        price = 0;
        if (TerminatingOrDeleted(uid) || HasComp<CargoTransitComponent>(uid))
            return false;

        var xform = Transform(uid);
        if (xform.Anchored || xform.ParentUid != xform.GridUid || LiftFindForbidden(uid) != null)
            return false;

        price = _pricing.GetPrice(uid);
        return double.IsFinite(price) && price > 0 && price <= int.MaxValue;
    }

    public EntityUid? LiftFindForbidden(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return null;
        if (_mobStateQuery.HasComponent(uid) || _cargoSellBlacklistQuery.HasComponent(uid))
            return uid;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (LiftFindForbidden(child) is { } forbidden)
                return forbidden;
        }
        return null;
    }

    public int LiftCommitExports(IReadOnlyList<LiftExportLot> lots, EntityUid station, HashSet<EntityUid> sold)
    {
        sold.Clear();
        if (TerminatingOrDeleted(station) || !TryComp<StationBankAccountComponent>(station, out var bank))
            return 0;

        double total = 0;
        var logistics = EntityManager.System<CargoLogisticsSystem>();
        foreach (var lot in lots)
        {
            if (sold.Contains(lot.Item) || TerminatingOrDeleted(lot.Item) || _station.GetOwningStation(lot.Item) != station ||
                LiftFindForbidden(lot.Item) != null || !logistics.TreeUnchanged(lot.Item, lot.Snapshot))
            {
                continue;
            }

            var price = Math.Min(lot.Quoted, _pricing.GetPrice(lot.Item));
            if (!double.IsFinite(price) || price <= 0 || total + price > int.MaxValue)
                continue;

            total += price;
            sold.Add(lot.Item);
        }

        if (sold.Count == 0)
            return 0;

        var ev = new EntitySoldEvent(new HashSet<EntityUid>(sold), station);
        RaiseLocalEvent(ref ev);
        foreach (var uid in sold)
            Del(uid);

        var amount = (int) Math.Round(total);
        UpdateBankAccount((station, bank), amount, bank.PrimaryAccount);
        return amount;
    }

    public void LiftRefund(EntityUid station, CargoOrderData order, int count, int unitCost)
    {
        if (count <= 0 || !TryComp<StationBankAccountComponent>(station, out var bank))
            return;

        UpdateBankAccount((station, bank), unitCost * count, order.Account);
    }
}
