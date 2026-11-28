using System.Data;
using BuildPro.Application.Dashboards;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Deliveries;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Domain.PurchaseOrders;
using BuildPro.Domain.Quotations;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;
using TaskLifecycle = BuildPro.Domain.Tasks.TaskStatus;

namespace BuildPro.Infrastructure.Dashboards;

internal sealed class PostgresDashboardQueries(TimeProvider clock, IDbContextFactory<BuildProDbContext>? factory = null)
    : IDashboardQueries
{
    private const int PreviewLimit = 5;

    public async Task<DashboardSummary?> ReadAsync(DashboardActor actor, string role, CancellationToken ct)
    {
        if (factory is null) throw new DashboardUnavailableException();
        if (actor.UserId == Guid.Empty || actor.OrganizationId is null) return null;

        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var rfqActor = new RfqActor(actor.UserId, actor.OrganizationId);
            var supplier = role == RoleCodes.Supplier;
            var organizationType = supplier ? OrganizationType.Supplier : OrganizationType.ConstructionCompany;
            var authorized = await PostgresRfqStore.ActiveUsers(db, rfqActor, organizationType)
                .AnyAsync(user => user.Roles.Any(assignment => assignment.Role.Code == role), ct);
            if (!authorized) return null;

            var now = clock.GetUtcNow().UtcDateTime;
            var result = supplier
                ? await SupplierAsync(db, rfqActor, now, ct)
                : await BuyerAsync(db, rfqActor, role, now, ct);
            await snapshot.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw new DashboardUnavailableException();
        }
    }

    private static async Task<DashboardSummary> BuyerAsync(BuildProDbContext db, RfqActor actor, string role,
        DateTime now, CancellationToken ct)
    {
        var projects = PostgresRfqStore.BuyerProjects(db, actor, role == RoleCodes.Manager);
        var requests = db.MaterialRequests.AsNoTracking().Where(request => projects.Any(p => p.Id == request.ProjectId));
        var rfqs = db.Rfqs.AsNoTracking().Where(rfq => projects.Any(p => p.Id == rfq.ProjectId));
        var orders = db.PurchaseOrders.AsNoTracking().Where(order => order.Status == PurchaseOrder.Issued
            && rfqs.Any(rfq => rfq.Id == order.RfqId));
        var shipments = Shipments(db, orders);

        return role switch
        {
            RoleCodes.Manager => await ManagerAsync(db, projects, requests, rfqs, orders, shipments, actor.UserId, now, ct),
            RoleCodes.ProcurementOfficer => await ProcurementAsync(db, requests, rfqs, orders, now, ct),
            RoleCodes.SiteEngineer => await EngineerAsync(db, projects, requests, orders, shipments, actor.UserId, now, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };
    }

    private static async Task<DashboardSummary> ManagerAsync(BuildProDbContext db, IQueryable<Project> projects,
        IQueryable<MaterialRequest> requests, IQueryable<Rfq> rfqs, IQueryable<PurchaseOrder> orders,
        IQueryable<Delivery> shipments, Guid userId, DateTime now, CancellationToken ct)
    {
        var counts = await ProjectCountsAsync(projects, ct);
        var pending = requests.Where(request => request.Status == MaterialRequestStatus.PendingApproval
            && request.RequestedByUserId != userId
            && projects.Any(p => p.Id == request.ProjectId && p.Status == ProjectStatus.Active));
        var today = DateOnly.FromDateTime(now);
        await AddTaskCounts(db, projects, counts, today, null, ct);
        counts["pendingApprovals"] = await pending.LongCountAsync(ct);
        counts["approvedRequests"] = await requests.LongCountAsync(r => r.Status == MaterialRequestStatus.Approved, ct);
        counts["openRfqs"] = await OpenRfqs(rfqs, now).LongCountAsync(ct);
        counts["ordersAwaitingFulfillment"] = await AwaitingFulfillment(db, orders).LongCountAsync(ct);
        counts["inTransitShipments"] = await shipments.LongCountAsync(d => d.Status == Delivery.Dispatched, ct);
        counts["overdueShipments"] = await shipments.LongCountAsync(d =>
            (d.Status == Delivery.Preparing || d.Status == Delivery.Dispatched) && d.ExpectedDeliveryDate < today, ct);

        var preview = await (from request in pending
                             join project in projects on request.ProjectId equals project.Id
                             orderby request.CreatedAt, request.Id
                             select new DashboardRecord(request.Id, project.Name))
            .Take(PreviewLimit).ToArrayAsync(ct);
        return new(RoleCodes.Manager, counts, preview);
    }

    private static async Task<DashboardSummary> ProcurementAsync(BuildProDbContext db,
        IQueryable<MaterialRequest> requests, IQueryable<Rfq> rfqs, IQueryable<PurchaseOrder> orders,
        DateTime now, CancellationToken ct)
    {
        var issuedRfqs = rfqs.Where(r => r.Status == RfqStatus.Issued);
        var open = OpenRfqs(rfqs, now);
        var counts = new Dictionary<string, long>
        {
            ["approvedRequests"] = await requests.LongCountAsync(r => r.Status == MaterialRequestStatus.Approved, ct),
            ["draftRfqs"] = await rfqs.LongCountAsync(r => r.Status == RfqStatus.Draft, ct),
            ["openRfqs"] = await open.LongCountAsync(ct),
            ["submittedQuotations"] = await db.Quotations.LongCountAsync(q => q.Status == QuotationStatus.Submitted
                && issuedRfqs.Any(r => r.Id == q.RfqId), ct),
            ["issuedOrders"] = await orders.LongCountAsync(ct),
            ["ordersAwaitingFulfillment"] = await AwaitingFulfillment(db, orders).LongCountAsync(ct)
        };
        return new(RoleCodes.ProcurementOfficer, counts, await RfqPreviewAsync(open, ct));
    }

    private static async Task<DashboardSummary> EngineerAsync(BuildProDbContext db, IQueryable<Project> projects,
        IQueryable<MaterialRequest> requests, IQueryable<PurchaseOrder> orders, IQueryable<Delivery> shipments,
        Guid userId, DateTime now, CancellationToken ct)
    {
        var counts = await ProjectCountsAsync(projects, ct);
        await AddTaskCounts(db, projects, counts, DateOnly.FromDateTime(now), userId, ct);
        var requestCounts = await requests.GroupBy(r => r.Status)
            .Select(group => new { Status = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        counts["draftRequests"] = requestCounts.GetValueOrDefault(MaterialRequestStatus.Draft);
        counts["pendingRequests"] = requestCounts.GetValueOrDefault(MaterialRequestStatus.PendingApproval);
        counts["returnedRequests"] = requestCounts.GetValueOrDefault(MaterialRequestStatus.ModificationRequested);
        counts["approvedRequests"] = requestCounts.GetValueOrDefault(MaterialRequestStatus.Approved);
        counts["rejectedRequests"] = requestCounts.GetValueOrDefault(MaterialRequestStatus.Rejected);

        var delivered = shipments.Where(d => d.Status == Delivery.Delivered);
        var unconfirmed = db.DeliveryItems.AsNoTracking().Where(i => i.ReceivedAt == null);
        counts["pendingReceivingLines"] = await unconfirmed.LongCountAsync(i => delivered.Any(d => d.Id == i.DeliveryId), ct);
        var preview = await (from delivery in delivered
                             join order in orders on delivery.PurchaseOrderId equals order.Id
                             where unconfirmed.Any(i => i.DeliveryId == delivery.Id)
                             orderby delivery.DeliveredAt, delivery.Id
                             select new DashboardRecord(delivery.Id, order.PoNumber))
            .Take(PreviewLimit).ToArrayAsync(ct);
        return new(RoleCodes.SiteEngineer, counts, preview);
    }

    private static async Task<DashboardSummary> SupplierAsync(BuildProDbContext db, RfqActor actor, DateTime now,
        CancellationToken ct)
    {
        var supplier = await db.Suppliers.AsNoTracking().Where(s => s.OrganizationId == actor.OrganizationId)
            .Select(s => new { s.Id, s.Status }).SingleOrDefaultAsync(ct);
        var counts = new Dictionary<string, long>
        {
            ["issuedInvitations"] = 0, ["openInvitations"] = 0, ["draftQuotations"] = 0, ["submittedQuotations"] = 0,
            ["issuedOrders"] = 0, ["preparingShipments"] = 0, ["inTransitShipments"] = 0, ["deliveredShipments"] = 0
        };
        DashboardRecord[] preview = [];
        if (supplier is null) return new(RoleCodes.Supplier, counts, preview);

        if (supplier.Status == SupplierStatus.Active)
        {
            var invitations = PostgresRfqStore.InvitedRfqs(db, supplier.Id);
            var open = OpenRfqs(invitations, now);
            var quotes = db.Quotations.AsNoTracking().Where(q => q.SupplierId == supplier.Id
                && invitations.Any(r => r.Id == q.RfqId));
            counts["issuedInvitations"] = await invitations.LongCountAsync(ct);
            counts["openInvitations"] = await open.LongCountAsync(ct);
            counts["draftQuotations"] = await quotes.LongCountAsync(q => q.Status == QuotationStatus.Draft, ct);
            counts["submittedQuotations"] = await quotes.LongCountAsync(q => q.Status == QuotationStatus.Submitted, ct);
            preview = await RfqPreviewAsync(open, ct);
        }

        var orders = db.PurchaseOrders.AsNoTracking().Where(o => o.Status == PurchaseOrder.Issued && o.SupplierId == supplier.Id);
        var statuses = await Shipments(db, orders).GroupBy(d => d.Status)
            .Select(group => new { Status = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        counts["issuedOrders"] = await orders.LongCountAsync(ct);
        counts["preparingShipments"] = statuses.GetValueOrDefault(Delivery.Preparing);
        counts["inTransitShipments"] = statuses.GetValueOrDefault(Delivery.Dispatched);
        counts["deliveredShipments"] = statuses.GetValueOrDefault(Delivery.Delivered);
        return new(RoleCodes.Supplier, counts, preview);
    }

    private static async Task AddTaskCounts(BuildProDbContext db, IQueryable<Project> projects,
        Dictionary<string, long> counts, DateOnly today, Guid? assignee, CancellationToken ct)
    {
        var tasks = db.Tasks.AsNoTracking().Where(t => projects.Any(p => p.Id == t.ProjectId));
        if (assignee is Guid actor) tasks = tasks.Where(t => t.AssignedToUserId == actor);
        var states = await tasks.GroupBy(t => t.Status)
            .Select(group => new { Status = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        counts["tasksNotStarted"] = states.GetValueOrDefault(TaskLifecycle.NotStarted);
        counts["tasksInProgress"] = states.GetValueOrDefault(TaskLifecycle.InProgress);
        counts["tasksCompleted"] = states.GetValueOrDefault(TaskLifecycle.Completed);
        counts["overdueTasks"] = await tasks.LongCountAsync(t => t.Status != TaskLifecycle.Completed && t.DueDate < today, ct);
    }

    private static async Task<Dictionary<string, long>> ProjectCountsAsync(IQueryable<Project> projects, CancellationToken ct)
    {
        var counts = await projects.GroupBy(p => p.Status).Select(group => new { Status = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        return new()
        {
            ["activeProjects"] = counts.GetValueOrDefault(ProjectStatus.Active),
            ["completedProjects"] = counts.GetValueOrDefault(ProjectStatus.Completed)
        };
    }

    private static IQueryable<Rfq> OpenRfqs(IQueryable<Rfq> rfqs, DateTime now) =>
        rfqs.Where(r => r.Status == RfqStatus.Issued && r.SubmissionDeadline > now);

    private static Task<DashboardRecord[]> RfqPreviewAsync(IQueryable<Rfq> open, CancellationToken ct) =>
        open.OrderBy(r => r.SubmissionDeadline).ThenBy(r => r.Id)
            .Take(PreviewLimit).Select(r => new DashboardRecord(r.Id, r.Title)).ToArrayAsync(ct);

    private static IQueryable<Delivery> Shipments(BuildProDbContext db, IQueryable<PurchaseOrder> orders) =>
        db.Deliveries.AsNoTracking().Where(delivery => orders.Any(order => order.Id == delivery.PurchaseOrderId));

    private static IQueryable<PurchaseOrder> AwaitingFulfillment(BuildProDbContext db, IQueryable<PurchaseOrder> orders) =>
        orders.Where(order => db.PurchaseOrderItems.Any(item => item.PurchaseOrderId == order.Id
            && db.DeliveryItems.Where(line => line.PurchaseOrderItemId == item.Id
                    && db.Deliveries.Any(d => d.Id == line.DeliveryId && d.PurchaseOrderId == order.Id))
                .Sum(line => line.AcceptedQuantity ?? 0m) < item.OrderedQuantity));
}
