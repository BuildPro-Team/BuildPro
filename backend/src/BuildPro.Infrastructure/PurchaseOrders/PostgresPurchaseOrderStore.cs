using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Notifications;
using System.Data;
using System.Numerics;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Rfqs;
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
using Npgsql;

namespace BuildPro.Infrastructure.PurchaseOrders;

public sealed class PostgresPurchaseOrderStore(TimeProvider clock, IDbContextFactory<BuildProDbContext>? factory = null)
    : IPurchaseOrderStore
{
    public Task<VersionedComparison> CompareAsync(RfqActor actor, Guid rfqId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await BuyerScopeAsync(db, actor, ct);
            var rfq = await scope.Rfqs.SingleOrDefaultAsync(x => x.Id == rfqId, ct)
                ?? throw PurchaseOrderError.Missing();
            var canIssue = scope.Procurement && await PostgresRfqStore.BuyerProjects(db, actor, false)
                .AnyAsync(x => x.Id == rfq.ProjectId && x.Status == ProjectStatus.Active, ct);
            return await ComparisonAsync(db, rfq, canIssue, ct);
        }, ct);

    public Task<OrderDetail> IssueAsync(RfqActor actor, Guid rfqId, string? ifMatch, IssueOrderInput input, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            await PostgresRfqStore.LockBuyerAsync(db, actor, ct);
            var projectId = await db.Rfqs.Where(x => x.Id == rfqId)
                .Join(PostgresRfqStore.BuyerProjects(db, actor, false), x => x.ProjectId, p => p.Id, (_, p) => (Guid?)p.Id)
                .SingleOrDefaultAsync(ct) ?? throw PurchaseOrderError.Missing();
            var project = await PostgresRfqStore.LockProjectAsync(db, actor, projectId, ct);

            // Quotation writes and RFQ cancellation serialize on this same row.
            await PostgresRfqRowLock.AcquireAsync(db, rfqId, ct);
            var rfq = await db.Rfqs.AsNoTracking().SingleAsync(x => x.Id == rfqId, ct);
            if (rfq.Status != RfqStatus.Issued || project.Status != ProjectStatus.Active)
                throw PurchaseOrderError.Conflict("PO_STATE_CONFLICT");

            var quotation = await db.Quotations.AsNoTracking()
                .SingleOrDefaultAsync(q => q.Id == input.QuotationId && q.RfqId == rfq.Id && q.Status == QuotationStatus.Submitted, ct);
            if (quotation is not null) await LockSupplierAsync(db, quotation.SupplierId, ct);

            var comparison = await ComparisonAsync(db, rfq, true, ct);
            PurchaseOrderRevision.Require(ifMatch, comparison.Revision);
            if (input.QuotationId == Guid.Empty) throw PurchaseOrderError.Invalid("quotationId");
            if (quotation is null || comparison.Detail.Offers.All(x => x.QuotationId != quotation.Id))
                throw PurchaseOrderError.Conflict("PO_OFFER_INELIGIBLE");

            var available = comparison.Detail.Demand.ToDictionary(x => x.RfqItemId,
                x => decimal.Parse(x.RemainingQuantity, System.Globalization.CultureInfo.InvariantCulture));
            var offered = await db.QuotationItems.AsNoTracking().Where(x => x.QuotationId == quotation.Id)
                .ToDictionaryAsync(x => x.Id, ct);
            if (input.Items is not { Length: > 0 } || input.Items.Length > offered.Count)
                throw PurchaseOrderError.Invalid("items");

            var selected = new List<(QuotationItem Item, RequestedQuantity Quantity)>(input.Items.Length);
            var seen = new HashSet<Guid>();
            foreach (var line in input.Items)
            {
                if (line is null || !seen.Add(line.QuotationItemId) ||
                    !offered.TryGetValue(line.QuotationItemId, out var item) || !available.TryGetValue(item.RfqItemId, out var remaining) ||
                    !RequestedQuantity.TryParse(line.OrderedQuantity, out var quantity))
                    throw PurchaseOrderError.Invalid("items");
                if (quantity.Value > item.OfferedQuantity || quantity.Value > remaining)
                    throw PurchaseOrderError.Conflict("PO_ALLOCATION_CONFLICT");
                selected.Add((item, quantity));
            }

            var now = clock.GetUtcNow().UtcDateTime;
            now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
            var issued = PurchaseOrder.Issue(rfq, quotation, actor.UserId, now, selected);
            db.PurchaseOrders.Add(issued.Order);
            db.PurchaseOrderItems.AddRange(issued.Items);
            await NotificationWriter.StageAsync(db,
                NotificationWriter.Suppliers(db, [quotation.SupplierId], requireActiveProfile: true),
                actor.UserId, NotificationType.PurchaseOrderIssued, issued.Order.Id.ToString("D"),
                new(NotificationResource.PurchaseOrder, issued.Order.Id, Supplier: true), now, ct);
            await db.SaveChangesAsync(ct);
            var order = await Summaries(db, db.PurchaseOrders.Where(x => x.Id == issued.Order.Id)).SingleAsync(ct);
            return await OrderDetailAsync(db, order, ct);
        }, ct);

    public Task<RfqPage<OrderSummary>> ListAsync(RfqActor actor, bool supplier, int page, int pageSize, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await OrdersAsync(db, actor, supplier, ct);
            if (page is < 1 or > 10000 || pageSize is < 1 or > 100) throw new PurchaseOrderError(400, "PO_INVALID_PAGE");
            var total = await scope.LongCountAsync(ct);
            var summaries = await Summaries(db, scope.OrderByDescending(x => x.OrderedAt).ThenByDescending(x => x.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)).ToArrayAsync(ct);
            return new RfqPage<OrderSummary>(summaries, new(page, pageSize, total, (total + pageSize - 1) / pageSize));
        }, ct);

    public Task<OrderDetail> DetailAsync(RfqActor actor, bool supplier, Guid orderId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await OrdersAsync(db, actor, supplier, ct);
            var order = await Summaries(db, scope.Where(x => x.Id == orderId)).SingleOrDefaultAsync(ct)
                ?? throw PurchaseOrderError.Missing();
            return await OrderDetailAsync(db, order, ct);
        }, ct);

    private static async Task<(IQueryable<Rfq> Rfqs, bool Procurement)> BuyerScopeAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        var roles = await PostgresRfqStore.ActiveUsers(db, actor, OrganizationType.ConstructionCompany)
            .Select(u => new
            {
                Manager = u.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                Procurement = u.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer)
            }).SingleOrDefaultAsync(ct);
        if (roles is null || !roles.Manager && !roles.Procurement) throw PurchaseOrderError.Denied();

        var projects = PostgresRfqStore.BuyerProjects(db, actor, roles.Manager).Select(p => p.Id);
        return (db.Rfqs.AsNoTracking().Where(x => projects.Contains(x.ProjectId)), roles.Procurement);
    }

    private static async Task<IQueryable<PurchaseOrder>> OrdersAsync(BuildProDbContext db, RfqActor actor, bool supplier, CancellationToken ct)
    {
        var orders = db.PurchaseOrders.AsNoTracking().Where(x => x.Status == PurchaseOrder.Issued);
        if (!supplier)
        {
            var scope = await BuyerScopeAsync(db, actor, ct);
            return orders.Where(x => scope.Rfqs.Any(r => r.Id == x.RfqId));
        }

        if (!await PostgresRfqStore.ActiveUsers(db, actor, OrganizationType.Supplier)
            .AnyAsync(u => u.Roles.Any(r => r.Role.Code == RoleCodes.Supplier), ct))
            throw PurchaseOrderError.Denied();
        return orders.Where(x => db.Suppliers.Any(s => s.Id == x.SupplierId && s.OrganizationId == actor.OrganizationId));
    }

    private static async Task<VersionedComparison> ComparisonAsync(BuildProDbContext db, Rfq rfq, bool writer, CancellationToken ct)
    {
        var status = RfqCodes.Status(rfq.Status);
        if (rfq.Status != RfqStatus.Issued)
            return PurchaseOrderRevision.From(new(rfq.Id, rfq.Title, status, rfq.CurrencyCode, rfq.SubmissionDeadline, false, [], []));

        var lines = await (from line in db.RfqItems.AsNoTracking()
                           join material in db.Materials on line.MaterialId equals material.Id
                           where line.RfqId == rfq.Id
                           orderby line.Id
                           select new { Line = line, material.Name }).ToArrayAsync(ct);
        var awarded = await (from order in db.PurchaseOrders
                             join item in db.PurchaseOrderItems on order.Id equals item.PurchaseOrderId
                             join offer in db.QuotationItems on item.QuotationItemId equals offer.Id
                             where order.RfqId == rfq.Id
                             group item.OrderedQuantity by offer.RfqItemId into quantities
                             select new { RfqItemId = quantities.Key, Quantity = quantities.Sum() })
            .ToDictionaryAsync(x => x.RfqItemId, x => x.Quantity, ct);
        var demand = lines.Select(x => new ComparisonDemand(x.Line.Id, x.Name, x.Line.Unit, RfqCodes.Quantity(x.Line.RequestedQuantity),
            RfqCodes.Quantity(x.Line.RequestedQuantity - awarded.GetValueOrDefault(x.Line.Id)),
            x.Line.RequiredDeliveryDate, x.Line.Specification)).ToArray();
        var names = demand.ToDictionary(x => x.RfqItemId);
        var eligible = from quote in db.Quotations.AsNoTracking()
                       join supplier in db.Suppliers.AsNoTracking() on quote.SupplierId equals supplier.Id
                       join organization in db.Organizations.AsNoTracking() on supplier.OrganizationId equals (Guid?)organization.Id
                       where quote.RfqId == rfq.Id && quote.Status == QuotationStatus.Submitted
                           && supplier.Status == SupplierStatus.Active && organization.Status == OrganizationStatus.Active
                           && organization.Type == OrganizationType.Supplier
                           && db.RfqInvitations.Any(i => i.RfqId == rfq.Id && i.SupplierId == supplier.Id && i.Status == RfqInvitationStatus.Invited)
                           && !db.PurchaseOrders.Any(order => order.QuotationId == quote.Id)
                       select new { Quote = quote, supplier.CompanyName };
        var rows = await eligible.OrderBy(x => x.Quote.Id).ToArrayAsync(ct);
        var offered = await (from quote in eligible
                             join item in db.QuotationItems.AsNoTracking() on quote.Quote.Id equals item.QuotationId
                             join line in db.RfqItems on item.RfqItemId equals line.Id
                             where line.RfqId == rfq.Id
                             orderby item.RfqItemId
                             select item).ToArrayAsync(ct);
        var lookup = offered.ToLookup(x => x.QuotationId);
        var offers = rows.Select(x => new ComparisonOffer(x.Quote.Id, x.CompanyName, x.Quote.PaymentTerms,
            lookup[x.Quote.Id].Select(i => new ComparisonLine(i.Id, i.RfqItemId, names[i.RfqItemId].MaterialName, names[i.RfqItemId].Unit,
                RfqCodes.Quantity(i.OfferedQuantity), RfqCodes.Quantity(i.UnitPrice), i.EstimatedDeliveryDays)).ToArray())).ToArray();
        return PurchaseOrderRevision.From(new(rfq.Id, rfq.Title, status, rfq.CurrencyCode, rfq.SubmissionDeadline, writer, demand, offers));
    }

    private static async Task LockSupplierAsync(BuildProDbContext db, Guid supplierId, CancellationToken ct)
    {
        await db.Database.SqlQuery<Guid>($"""
            SELECT o.organization_id AS "Value" FROM public.organizations o
            WHERE EXISTS (SELECT 1 FROM public.suppliers s WHERE s.organization_id = o.organization_id AND s.supplier_id = {supplierId}) FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT supplier_id AS "Value" FROM public.suppliers WHERE supplier_id = {supplierId} FOR SHARE
            """).ToListAsync(ct);
    }

    private static IQueryable<OrderSummary> Summaries(BuildProDbContext db, IQueryable<PurchaseOrder> orders) =>
        orders.Select(x => new OrderSummary(x.Id, x.PoNumber, db.Rfqs.Where(r => r.Id == x.RfqId).Select(r => r.Title).Single(),
            db.Suppliers.Where(s => s.Id == x.SupplierId).Select(s => s.CompanyName).Single(),
            db.Rfqs.Where(r => r.Id == x.RfqId).Select(r => r.CurrencyCode).Single(), x.Status, x.OrderedAt));

    private static async Task<OrderDetail> OrderDetailAsync(BuildProDbContext db, OrderSummary order, CancellationToken ct)
    {
        var rows = await (from item in db.PurchaseOrderItems.AsNoTracking()
                          join offer in db.QuotationItems on item.QuotationItemId equals offer.Id
                          join line in db.RfqItems on offer.RfqItemId equals line.Id
                          join material in db.Materials on line.MaterialId equals material.Id
                          where item.PurchaseOrderId == order.PurchaseOrderId
                          orderby line.Id
                          select new { Item = item, material.Name, line.Unit, line.Specification, offer.EstimatedDeliveryDays }).ToArrayAsync(ct);
        var terms = await (from po in db.PurchaseOrders
                           join quote in db.Quotations on po.QuotationId equals quote.Id
                           where po.Id == order.PurchaseOrderId
                           select quote.PaymentTerms).SingleAsync(ct);
        var total = BigInteger.Zero;
        var items = new List<OrderLine>(rows.Length);
        foreach (var row in rows)
        {
            var amount = PurchaseOrderAmounts.Product(row.Item.OrderedQuantity, row.Item.UnitPrice);
            total += amount;
            items.Add(new(row.Item.Id, row.Name, row.Unit, RfqCodes.Quantity(row.Item.OrderedQuantity),
                RfqCodes.Quantity(row.Item.UnitPrice), PurchaseOrderAmounts.Format(amount), row.EstimatedDeliveryDays, row.Specification));
        }
        return new(order, items, PurchaseOrderAmounts.Format(total), terms);
    }

    private async Task<T> InTransactionAsync<T>(IsolationLevel isolation, Func<BuildProDbContext, Task<T>> action, CancellationToken ct)
    {
        if (factory is null) throw new PurchaseOrderError(503, "PO_STORAGE_UNAVAILABLE");
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await action(db);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (RfqError error) when (error.Status is 403 or 404)
        {
            throw new PurchaseOrderError(error.Status, error.Code);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_purchase_orders_quotation" })
        {
            throw PurchaseOrderError.Conflict("PO_OFFER_INELIGIBLE");
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw new PurchaseOrderError(503, "PO_STORAGE_UNAVAILABLE");
        }
    }
}
