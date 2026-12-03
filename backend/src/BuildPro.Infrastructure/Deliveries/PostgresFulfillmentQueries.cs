using BuildPro.Domain.PurchaseOrders;
using BuildPro.Infrastructure.Persistence;

namespace BuildPro.Infrastructure.Deliveries;

internal static class PostgresFulfillmentQueries
{
    internal static IQueryable<PurchaseOrder> AwaitingFulfillment(BuildProDbContext db, IQueryable<PurchaseOrder> orders) =>
        orders.Where(order => db.PurchaseOrderItems.Any(item => item.PurchaseOrderId == order.Id
            && db.DeliveryItems.Where(line => line.PurchaseOrderItemId == item.Id && line.ReceivedAt != null
                    && db.Deliveries.Any(delivery => delivery.Id == line.DeliveryId && delivery.PurchaseOrderId == order.Id))
                .Sum(line => line.AcceptedQuantity ?? 0m) < item.OrderedQuantity));
}
