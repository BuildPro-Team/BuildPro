using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Notifications;
using System.Data;
using System.Globalization;
using BuildPro.Application.Deliveries;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Deliveries;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Domain.PurchaseOrders;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Deliveries;

public sealed partial class PostgresDeliveryStore(TimeProvider clock, IDbContextFactory<BuildProDbContext>? factory = null) : IDeliveryStore
{
    public Task<RfqPage<ShipmentSummary>> ListAsync(RfqActor actor, bool supplier, int page, int pageSize, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await ScopeAsync(db, actor, supplier, ct);
            if (page is < 1 or > 10000 || pageSize is < 1 or > 100) throw new DeliveryError(400, "DELIVERY_INVALID_PAGE");

            var shipments = from delivery in db.Deliveries.AsNoTracking()
                            join order in scope.Orders on delivery.PurchaseOrderId equals order.Id
                            join rfq in db.Rfqs on order.RfqId equals rfq.Id
                            join profile in db.Suppliers on order.SupplierId equals profile.Id
                            select new { delivery, order, rfq.Title, profile.CompanyName };
            var count = await shipments.LongCountAsync(ct);
            var rows = await shipments.OrderByDescending(x => x.delivery.Id).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(x => new ShipmentSummary(x.delivery.Id, new DeliveryOrder(x.order.Id, x.order.PoNumber, x.Title, x.CompanyName),
                    x.delivery.Status, x.delivery.ExpectedDeliveryDate, x.delivery.DispatchedAt, x.delivery.DeliveredAt,
                    db.DeliveryItems.Count(i => i.DeliveryId == x.delivery.Id),
                    db.DeliveryItems.Count(i => i.DeliveryId == x.delivery.Id && i.ReceivedAt != null))).ToArrayAsync(ct);
            return new RfqPage<ShipmentSummary>(rows, new(page, pageSize, count, (count + pageSize - 1) / pageSize));
        }, ct);

    public Task<VersionedDelivery<FulfillmentView>> FulfillmentAsync(RfqActor actor, bool supplier, Guid orderId, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await ScopeAsync(db, actor, supplier, ct);
            var order = await OrderAsync(db, scope, orderId, ct);
            return await FulfillmentViewAsync(db, order, supplier, ct);
        }, ct);

    public Task<VersionedDelivery<ShipmentDetail>> DetailAsync(RfqActor actor, bool supplier, Guid deliveryId, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await ScopeAsync(db, actor, supplier, ct);
            var order = await ShipmentOrderAsync(db, scope, deliveryId, ct);
            var delivery = await db.Deliveries.AsNoTracking().SingleAsync(x => x.Id == deliveryId, ct);
            return await DetailViewAsync(db, order, delivery, supplier, await CanReceiveAsync(db, actor, scope, order, ct), ct);
        }, ct);

    public Task<VersionedDelivery<ShipmentDetail>> CreateAsync(RfqActor actor, Guid orderId, string? version, ShipmentInput input, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            await LockIdentityAsync(db, actor, ct);
            var scope = await ScopeAsync(db, actor, true, ct);
            var order = await OrderAsync(db, scope, orderId, ct);
            await LockOrderAsync(db, order, ct);
            order = await OrderAsync(db, await ScopeAsync(db, actor, true, ct), orderId, ct);
            var current = await FulfillmentViewAsync(db, order, true, ct);
            DeliveryRevision.Require(version, current.Revision);
            if (!current.Detail.CanCreate) throw DeliveryError.Conflict("DELIVERY_PROJECT_INACTIVE");

            var available = current.Detail.Lines.ToDictionary(x => x.PurchaseOrderItemId, x => Number(x.AvailableToShip));
            if (input.Items is not { Length: > 0 } || input.Items.Length > available.Count) throw DeliveryError.Invalid("items");
            var delivery = new Delivery(orderId, input.ExpectedDeliveryDate);
            var lines = new List<DeliveryItem>();
            var used = new HashSet<Guid>();
            foreach (var line in input.Items)
            {
                if (line is null || !used.Add(line.PurchaseOrderItemId) || !available.TryGetValue(line.PurchaseOrderItemId, out var capacity)
                    || !RequestedQuantity.TryParse(line.ShippedQuantity, out var quantity))
                    throw DeliveryError.Invalid("items");
                if (quantity.Value > capacity) throw DeliveryError.Conflict("DELIVERY_SHIPMENT_CAPACITY");
                lines.Add(new(delivery, line.PurchaseOrderItemId, quantity.Value));
            }
            db.Deliveries.Add(delivery);
            db.DeliveryItems.AddRange(lines);
            await db.SaveChangesAsync(ct);
            return await DetailViewAsync(db, order, delivery, true, false, ct);
        }, ct);

    public Task<VersionedDelivery<ShipmentDetail>> UpdateAsync(RfqActor actor, Guid deliveryId, string? version, LogisticsAction action,
        DateOnly? date, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            await LockIdentityAsync(db, actor, ct);
            var order = await ShipmentOrderAsync(db, await ScopeAsync(db, actor, true, ct), deliveryId, ct);
            await LockOrderAsync(db, order, ct);
            order = await ShipmentOrderAsync(db, await ScopeAsync(db, actor, true, ct), deliveryId, ct);
            var delivery = await db.Deliveries.SingleAsync(x => x.Id == deliveryId, ct);
            var current = await DetailViewAsync(db, order, delivery, true, false, ct);
            DeliveryRevision.Require(version, current.Revision);
            var now = UtcNow();
            switch (action)
            {
                case LogisticsAction.ExpectedDate when current.Detail.CanSetExpectedDate:
                    delivery.SetExpectedDate(date);
                    break;
                case LogisticsAction.Dispatch when current.Detail.CanDispatch:
                    delivery.Dispatch(now);
                    await NotifyShipmentAsync(db, order, delivery, actor.UserId, NotificationType.DeliveryDispatched, now, ct);
                    break;
                case LogisticsAction.Arrival when current.Detail.CanMarkDelivered && now >= delivery.DispatchedAt:
                    delivery.RecordArrival(now);
                    await NotifyShipmentAsync(db, order, delivery, actor.UserId, NotificationType.DeliveryArrived, now, ct);
                    break;
                default: throw DeliveryError.Conflict("DELIVERY_STATE_CONFLICT");
            }
            await db.SaveChangesAsync(ct);
            return await DetailViewAsync(db, order, delivery, true, false, ct);
        }, ct);

    public Task<VersionedDelivery<ShipmentDetail>> ReceiveAsync(RfqActor actor, Guid deliveryId, Guid lineId, string? version,
        ReceiptInput input, CancellationToken ct) => TransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            await LockIdentityAsync(db, actor, ct);
            var scope = await ScopeAsync(db, actor, false, ct, receiving: true);
            var order = await ShipmentOrderAsync(db, scope, deliveryId, ct);
            await LockOrderAsync(db, order, ct);
            scope = await ScopeAsync(db, actor, false, ct, receiving: true);
            order = await ShipmentOrderAsync(db, scope, deliveryId, ct);
            var delivery = await db.Deliveries.AsNoTracking().SingleAsync(x => x.Id == deliveryId, ct);
            var line = await db.DeliveryItems.SingleOrDefaultAsync(x => x.Id == lineId && x.DeliveryId == deliveryId, ct)
                ?? throw DeliveryError.Missing();
            var current = await DetailViewAsync(db, order, delivery, false, true, ct);
            DeliveryRevision.Require(version, current.Revision);
            if (line.ReceivedAt is not null) throw DeliveryError.Conflict("DELIVERY_ALREADY_RECEIVED");
            var now = UtcNow();
            if (delivery.Status != Delivery.Delivered || now < delivery.DeliveredAt)
                throw DeliveryError.Conflict("DELIVERY_STATE_CONFLICT");

            var balance = current.Detail.Fulfillment.Single(x => x.PurchaseOrderItemId == line.PurchaseOrderItemId);
            var terms = ReceivingTerms.Parse(input, line.ShippedQuantity, Number(balance.RemainingQuantity));
            line.Confirm(delivery, terms.Received, terms.Accepted, actor.UserId, now);
            db.DeliveryDiscrepancies.AddRange(terms.Discrepancies.Select(x => new DeliveryDiscrepancy(line, x.Type, x.Amount, x.Description)));
            var occurrence = line.Id.ToString("D");
            await NotificationWriter.StageAsync(db,
                NotificationWriter.Buyers(db, order.ProjectId, managers: true, procurement: true, engineers: false),
                actor.UserId, NotificationType.DeliveryReceiptConfirmed, occurrence, new(NotificationResource.Delivery, delivery.Id), now, ct);
            await NotificationWriter.StageAsync(db,
                NotificationWriter.Suppliers(db, [order.SupplierId], requireActiveProfile: false),
                actor.UserId, NotificationType.DeliveryReceiptConfirmed, occurrence,
                new(NotificationResource.Delivery, delivery.Id, Supplier: true), now, ct);
            await db.SaveChangesAsync(ct);
            return await DetailViewAsync(db, order, delivery, false, true, ct);
        }, ct);

    private static Task NotifyShipmentAsync(BuildProDbContext db, OrderRow order, Delivery delivery, Guid actor,
        NotificationType type, DateTime now, CancellationToken ct) =>
        NotificationWriter.StageAsync(db,
            NotificationWriter.Buyers(db, order.ProjectId, managers: true, procurement: true, engineers: true),
            actor, type, delivery.Id.ToString("D"), new(NotificationResource.Delivery, delivery.Id), now, ct);

    private record OrderRow(DeliveryOrder Order, Guid ProjectId, Guid SupplierId, bool ActiveProject);
    private record Scope(IQueryable<PurchaseOrder> Orders, bool Engineer);

    private static async Task<Scope> ScopeAsync(BuildProDbContext db, RfqActor actor, bool supplier, CancellationToken ct, bool receiving = false)
    {
        var roles = await PostgresRfqStore.ActiveUsers(db, actor, supplier ? OrganizationType.Supplier : OrganizationType.ConstructionCompany)
            .Select(u => new
            {
                Manager = u.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                Procurement = u.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer),
                Engineer = u.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer),
                Supplier = u.Roles.Any(r => r.Role.Code == RoleCodes.Supplier)
            }).SingleOrDefaultAsync(ct);

        if (roles is null || (supplier ? !roles.Supplier : receiving ? !roles.Engineer : !roles.Manager && !roles.Procurement && !roles.Engineer))
            throw DeliveryError.Denied();

        var projects = PostgresRfqStore.BuyerProjects(db, actor, roles.Manager && !receiving).Select(x => x.Id);
        var orders = db.PurchaseOrders.AsNoTracking().Where(x => x.Status == PurchaseOrder.Issued);
        if (supplier)
            return new(orders.Where(x => db.Suppliers.Any(profile => profile.Id == x.SupplierId &&
                profile.OrganizationId == actor.OrganizationId)), false);

        return new(orders.Where(x => db.Rfqs.Any(rfq => rfq.Id == x.RfqId && projects.Contains(rfq.ProjectId))), roles.Engineer);
    }

    private static IQueryable<OrderRow> OrderRows(BuildProDbContext db, IQueryable<PurchaseOrder> orders) =>
        from po in orders
        join rfq in db.Rfqs on po.RfqId equals rfq.Id
        join project in db.Projects on rfq.ProjectId equals project.Id
        join profile in db.Suppliers on po.SupplierId equals profile.Id
        select new OrderRow(new(po.Id, po.PoNumber, rfq.Title, profile.CompanyName), project.Id, po.SupplierId, project.Status == ProjectStatus.Active);

    private static async Task<OrderRow> OrderAsync(BuildProDbContext db, Scope scope, Guid orderId, CancellationToken ct) =>
        await OrderRows(db, scope.Orders.Where(x => x.Id == orderId)).SingleOrDefaultAsync(ct) ?? throw DeliveryError.Missing();

    private static async Task<OrderRow> ShipmentOrderAsync(BuildProDbContext db, Scope scope, Guid deliveryId, CancellationToken ct) =>
        await OrderRows(db, scope.Orders.Where(x => db.Deliveries.Any(d => d.Id == deliveryId && d.PurchaseOrderId == x.Id)))
            .SingleOrDefaultAsync(ct) ?? throw DeliveryError.Missing();

    private static async Task<bool> CanReceiveAsync(BuildProDbContext db, RfqActor actor, Scope scope, OrderRow order, CancellationToken ct) =>
        scope.Engineer && await db.ProjectMembers.AnyAsync(x => x.ProjectId == order.ProjectId && x.UserId == actor.UserId, ct);

    private static async Task LockIdentityAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not { } org) throw DeliveryError.Denied();
        await db.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value" FROM public.organizations WHERE organization_id = {org} FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value" FROM public.users WHERE user_id = {actor.UserId} AND organization_id = {org} FOR SHARE
            """).ToListAsync(ct);
    }

    private static async Task LockOrderAsync(BuildProDbContext db, OrderRow order, CancellationToken ct)
    {
        await db.Database.SqlQuery<Guid>($"""
            SELECT project_id AS "Value" FROM public.projects WHERE project_id = {order.ProjectId} FOR SHARE
            """).ToListAsync(ct);
        // Serialize reservations and receipts across all DeliveryItems on this order.
        await db.Database.SqlQuery<Guid>($"""
            SELECT purchase_order_id AS "Value" FROM public.purchase_orders WHERE purchase_order_id = {order.Order.PurchaseOrderId} FOR UPDATE
            """).ToListAsync(ct);
    }

    private async Task<T> TransactionAsync<T>(IsolationLevel isolation, Func<BuildProDbContext, Task<T>> operation, CancellationToken ct)
    {
        if (factory is null) throw new DeliveryError(503, "DELIVERY_STORAGE_UNAVAILABLE");
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await operation(db);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw new DeliveryError(503, "DELIVERY_STORAGE_UNAVAILABLE");
        }
    }

    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    private static decimal Number(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
