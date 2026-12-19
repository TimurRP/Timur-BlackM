using Content.Server._BlackM.Cargo;
using Content.Server._BlackM.Cargo.Workshop;
using Content.Shared._BlackM.Cargo;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Robust.Shared.Map;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    public readonly record struct LiftExportLot(EntityUid Item, HashSet<EntityUid> Snapshot, double Quoted);

    public bool LiftSpawnDelivery(EntityUid station, CargoOrderData order, EntityCoordinates at, out EntityUid item, out EntityUid invoice)
    {
        if (!FulfillOrder(order, order.Account, at, "PaperCargoInvoice", out item, out invoice))
            return false;

        if (order.Product.Id == CargoWorkshopSystem.SupplyProduct)
        {
            var delivery = new WorkshopImportSpawnedEvent(station, item, order.OrderId);
            RaiseLocalEvent(ref delivery);
        }

        return true;
    }

    public bool LiftCanExport(EntityUid uid, out double price)
    {
        price = 0;
        if (TerminatingOrDeleted(uid) || HasComp<CargoTransitComponent>(uid))
            return false;

        var xform = Transform(uid);
        if (xform.Anchored || xform.ParentUid != xform.GridUid)
            return false;

        if (TryComp<CargoIndustrialShipmentComponent>(uid, out var shipment))
        {
            if (_station.GetOwningStation(uid) != shipment.Station || LiftFindForbidden(uid, shipment) != null)
                return false;

            var quote = new WorkshopExportQuoteEvent();
            RaiseLocalEvent(uid, ref quote);
            if (!quote.Handled)
                return false;
            price = quote.Price;
        }
        else
        {
            if (LiftFindForbidden(uid) != null)
                return false;
            price = _pricing.GetPrice(uid);
        }

        return double.IsFinite(price) && price > 0 && price <= int.MaxValue;
    }

    public EntityUid? LiftFindForbidden(EntityUid uid) => LiftFindForbidden(uid, null);

    private EntityUid? LiftFindForbidden(EntityUid uid, CargoIndustrialShipmentComponent? shipment)
    {
        if (TerminatingOrDeleted(uid))
            return null;
        if (_mobStateQuery.HasComponent(uid))
            return uid;
        if (_cargoSellBlacklistQuery.HasComponent(uid) &&
            (shipment == null || uid != shipment.Owner && !shipment.Contents.ContainsKey(uid)))
            return uid;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (LiftFindForbidden(child, shipment) is { } forbidden)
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
                !logistics.TreeUnchanged(lot.Item, lot.Snapshot))
                continue;

            if (TryComp<CargoIndustrialShipmentComponent>(lot.Item, out var shipment))
            {
                var maximum = Math.Min(lot.Quoted, int.MaxValue - total);
                if (shipment.Station != station || !double.IsFinite(maximum) || maximum <= 0 ||
                    LiftFindForbidden(lot.Item, shipment) != null)
                    continue;

                var commit = new WorkshopExportCommitEvent(station, maximum);
                RaiseLocalEvent(lot.Item, ref commit);
                if (!commit.Handled || !commit.Accepted)
                    continue;
                total += commit.Amount;
            }
            else
            {
                if (LiftFindForbidden(lot.Item) != null)
                    continue;
                var price = Math.Min(lot.Quoted, _pricing.GetPrice(lot.Item));
                if (!double.IsFinite(price) || price <= 0 || total + price > int.MaxValue)
                    continue;
                total += price;
            }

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
        if (order.Product.Id == CargoWorkshopSystem.SupplyProduct)
        {
            var refund = new WorkshopImportRefundedEvent(station, order.OrderId);
            RaiseLocalEvent(ref refund);
        }
    }
}
