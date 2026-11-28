using BuildPro.Application.Deliveries;
using BuildPro.Domain.Deliveries;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static BuildPro.Application.Rfqs.RfqCodes;

namespace BuildPro.Infrastructure.Deliveries;

public sealed partial class PostgresDeliveryStore
{
    private static async Task<VersionedDelivery<FulfillmentView>> FulfillmentViewAsync(BuildProDbContext db,
        OrderRow row, bool supplier, CancellationToken ct)
    {
        var order = row.Order;
        var rows = await db.Deliveries.AsNoTracking().Where(x => x.PurchaseOrderId == order.PurchaseOrderId)
            .OrderByDescending(x => x.Id)
            .Select(x => new
            {
                Delivery = x,
                Items = db.DeliveryItems.Count(i => i.DeliveryId == x.Id),
                Confirmed = db.DeliveryItems.Count(i => i.DeliveryId == x.Id && i.ReceivedAt != null)
            }).ToArrayAsync(ct);
        var shipments = rows.Select(x => new ShipmentSummary(x.Delivery.Id, order, x.Delivery.Status, x.Delivery.ExpectedDeliveryDate,
            x.Delivery.DispatchedAt, x.Delivery.DeliveredAt, x.Items, x.Confirmed)).ToArray();
        return DeliveryRevision.From(new FulfillmentView(order, await FulfillmentLinesAsync(db, order.PurchaseOrderId, ct),
            shipments, supplier && row.ActiveProject));
    }

    private static async Task<VersionedDelivery<ShipmentDetail>> DetailViewAsync(BuildProDbContext db,
        OrderRow order, Delivery delivery, bool supplier, bool receiver, CancellationToken ct)
    {
        var fulfilled = await FulfillmentLinesAsync(db, order.Order.PurchaseOrderId, ct);
        var names = fulfilled.ToDictionary(x => x.PurchaseOrderItemId);
        var lines = await db.DeliveryItems.AsNoTracking().Where(x => x.DeliveryId == delivery.Id).OrderBy(x => x.Id)
            .Select(x => new
            {
                Item = x,
                Name = !supplier && x.ReceivedByUserId != null
                    ? db.Users.Where(u => u.Id == x.ReceivedByUserId).Select(u => u.FullName).SingleOrDefault() : null
            }).ToArrayAsync(ct);
        var differences = await db.DeliveryDiscrepancies.AsNoTracking()
            .Where(x => db.DeliveryItems.Any(item => item.Id == x.DeliveryItemId && item.DeliveryId == delivery.Id))
            .OrderBy(x => x.DiscrepancyType)
            .Select(x => new
            {
                x.DeliveryItemId,
                x.DiscrepancyType,
                x.AffectedQuantity,
                Description = supplier ? null : x.Description
            }).ToArrayAsync(ct);
        var byLine = differences.ToLookup(x => x.DeliveryItemId);
        var items = lines.Select(x =>
        {
            var item = x.Item;
            var label = names[item.PurchaseOrderItemId];
            return new ShipmentLine(item.Id, item.PurchaseOrderItemId, label.MaterialName, label.Unit, label.Specification, Quantity(item.ShippedQuantity),
                item.ReceivedQuantity is { } received ? Quantity(received) : null,
                item.AcceptedQuantity is { } accepted ? Quantity(accepted) : null,
                supplier ? null : item.ReceivedByUserId, x.Name, item.ReceivedAt,
                byLine[item.Id].Select(d => new ShipmentDiscrepancy(d.DiscrepancyType, Quantity(d.AffectedQuantity), d.Description)).ToArray());
        }).ToArray();
        var confirmed = items.Count(x => x.ReceivedAt is not null);
        var shipment = new ShipmentSummary(delivery.Id, order.Order, delivery.Status, delivery.ExpectedDeliveryDate, delivery.DispatchedAt,
            delivery.DeliveredAt, items.Length, confirmed);
        var preparing = supplier && delivery.Status == Delivery.Preparing;
        return DeliveryRevision.From(new ShipmentDetail(shipment, items, fulfilled, preparing, preparing,
            supplier && delivery.Status == Delivery.Dispatched, receiver && delivery.Status == Delivery.Delivered && confirmed < items.Length));
    }

    private static async Task<FulfillmentLine[]> FulfillmentLinesAsync(BuildProDbContext db, Guid orderId, CancellationToken ct)
    {
        var lines = await (from item in db.PurchaseOrderItems.AsNoTracking()
                           join offer in db.QuotationItems on item.QuotationItemId equals offer.Id
                           join rfqLine in db.RfqItems on offer.RfqItemId equals rfqLine.Id
                           join material in db.Materials on rfqLine.MaterialId equals material.Id
                           where item.PurchaseOrderId == orderId
                           orderby item.Id
                           select new { item.Id, item.OrderedQuantity, material.Name, rfqLine.Unit, rfqLine.Specification }).ToArrayAsync(ct);
        var balances = await (from shipment in db.Deliveries
                              join line in db.DeliveryItems on shipment.Id equals line.DeliveryId
                              where shipment.PurchaseOrderId == orderId
                              group new { shipment, line } by line.PurchaseOrderItemId into groupings
                              select new
                              {
                                  Id = groupings.Key,
                                  Shipped = groupings.Sum(x => x.shipment.Status == Delivery.Preparing ? 0 : x.line.ShippedQuantity),
                                  Received = groupings.Sum(x => x.line.ReceivedQuantity ?? 0),
                                  Accepted = groupings.Sum(x => x.line.AcceptedQuantity ?? 0),
                                  Pending = groupings.Sum(x => x.line.ReceivedAt == null ? x.line.ShippedQuantity : 0)
                              }).ToDictionaryAsync(x => x.Id, ct);
        return lines.Select(x =>
        {
            var totals = balances.GetValueOrDefault(x.Id);
            var remaining = x.OrderedQuantity - (totals?.Accepted ?? 0);
            return new FulfillmentLine(x.Id, x.Name, x.Unit, x.Specification, Quantity(x.OrderedQuantity), Quantity(totals?.Shipped ?? 0),
                Quantity(totals?.Received ?? 0), Quantity(totals?.Accepted ?? 0), Quantity(remaining), Quantity(remaining - (totals?.Pending ?? 0)));
        }).ToArray();
    }
}
