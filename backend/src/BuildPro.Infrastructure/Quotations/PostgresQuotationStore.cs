using System.Data;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Quotations;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Quotations;

public sealed partial class PostgresQuotationStore(TimeProvider clock, IDbContextFactory<BuildProDbContext>? factory = null)
    : IQuotationStore
{
    public Task<SupplierQuotationWorkspace> SupplierWorkspaceAsync(RfqActor actor, Guid rfqId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var supplierId = await ResolveSupplierAsync(db, actor, ct);
            var rfq = await InvitedAsync(db, supplierId, rfqId, ct);
            var quotationId = await db.Quotations.Where(q => q.RfqId == rfq.Id && q.SupplierId == supplierId)
                .Select(q => (Guid?)q.Id).SingleOrDefaultAsync(ct);
            return new SupplierQuotationWorkspace(rfq.Id, rfq.Title, rfq.CurrencyCode, rfq.SubmissionDeadline,
                await PostgresRfqStore.LinesAsync(db, rfq.Id, ct), quotationId,
                quotationId is null && UtcNow() < rfq.SubmissionDeadline);
        }, ct);

    public Task<VersionedQuotation> SupplierDetailAsync(RfqActor actor, Guid quotationId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var supplierId = await ResolveSupplierAsync(db, actor, ct);
            var rfq = await InvitedAsync(db, supplierId, await ResolveOwnRfqIdAsync(db, supplierId, quotationId, ct), ct);
            var row = await db.Quotations.AsNoTracking().Where(q => q.Id == quotationId && q.SupplierId == supplierId)
                .Select(q => new { Quotation = q, Xmin = EF.Property<uint>(q, "xmin") }).SingleOrDefaultAsync(ct)
                ?? throw QuotationError.Missing();
            return await SupplierViewAsync(db, rfq, row.Quotation, row.Xmin, UtcNow(), ct);
        }, ct);

    public Task<BuyerQuotationPage> BuyerListAsync(RfqActor actor, Guid rfqId, int page, int pageSize, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await BuyerRfqsAsync(db, actor, ct);
            var rfq = await scope.SingleOrDefaultAsync(r => r.Id == rfqId, ct) ?? throw QuotationError.Missing();
            if (page is < 1 or > 10000 || pageSize is < 1 or > 100)
                throw new QuotationError(400, "QUOTATION_INVALID_PAGE");

            var offers = db.Quotations.AsNoTracking().Where(q => q.RfqId == rfqId && q.Status == QuotationStatus.Submitted);
            var total = await offers.LongCountAsync(ct);
            var rows = await offers.OrderByDescending(q => q.SubmittedAt).ThenByDescending(q => q.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(q => new BuyerQuotationSummary(q.Id,
                    db.Suppliers.Where(s => s.Id == q.SupplierId).Select(s => s.CompanyName).Single(),
                    q.SubmittedAt!.Value, db.QuotationItems.Count(i => i.QuotationId == q.Id))).ToArrayAsync(ct);
            return new BuyerQuotationPage(rfq.Id, rfq.Title, RfqCodes.Status(rfq.Status), rfq.CurrencyCode, rows,
                new(page, pageSize, total, (total + pageSize - 1) / pageSize));
        }, ct);

    public Task<BuyerQuotation> BuyerDetailAsync(RfqActor actor, Guid quotationId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var scope = await BuyerRfqsAsync(db, actor, ct);
            var row = await db.Quotations.AsNoTracking().Where(q => q.Id == quotationId && q.Status == QuotationStatus.Submitted)
                .Join(scope, q => q.RfqId, r => r.Id, (quote, rfq) => new { quote, rfq })
                .Select(x => new
                {
                    x.quote, x.rfq,
                    Name = db.Suppliers.Where(s => s.Id == x.quote.SupplierId).Select(s => s.CompanyName).Single()
                }).SingleOrDefaultAsync(ct) ?? throw QuotationError.Missing();
            return new BuyerQuotation(row.quote.Id, row.rfq.Id, row.rfq.Title, RfqCodes.Status(row.rfq.Status), row.Name,
                row.rfq.CurrencyCode, row.quote.PaymentTerms, row.quote.SubmittedAt!.Value,
                await LinesAsync(db, row.rfq.Id, row.quote.Id, ct));
        }, ct);

    private async Task<T> InTransactionAsync<T>(IsolationLevel isolation, Func<BuildProDbContext, Task<T>> action, CancellationToken ct)
    {
        if (factory is null) throw QuotationError.Unavailable();
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await action(db);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new QuotationError(412, "QUOTATION_VERSION_CONFLICT");
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw QuotationError.Unavailable();
        }
    }

    private static async Task<IQueryable<Rfq>> BuyerRfqsAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        var roles = await PostgresRfqStore.ActiveUsers(db, actor, OrganizationType.ConstructionCompany)
            .Select(u => new
            {
                Manager = u.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                Procurement = u.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer)
            }).SingleOrDefaultAsync(ct);
        if (roles is null || !roles.Manager && !roles.Procurement) throw QuotationError.Denied();

        var projects = PostgresRfqStore.BuyerProjects(db, actor, roles.Manager).Select(p => p.Id);
        return db.Rfqs.AsNoTracking().Where(r => projects.Contains(r.ProjectId)
            && (r.Status == RfqStatus.Issued || r.Status == RfqStatus.Cancelled));
    }

    private static async Task<Guid> ResolveSupplierAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        if (!await PostgresRfqStore.ActiveUsers(db, actor, OrganizationType.Supplier)
            .AnyAsync(u => u.Roles.Any(r => r.Role.Code == RoleCodes.Supplier), ct))
            throw QuotationError.Denied();

        return await db.Suppliers.AsNoTracking().Where(s => s.OrganizationId == actor.OrganizationId && s.Status == SupplierStatus.Active)
            .Select(s => (Guid?)s.Id).SingleOrDefaultAsync(ct) ?? throw QuotationError.Missing();
    }

    private static async Task<Guid> ResolveOwnRfqIdAsync(BuildProDbContext db, Guid supplierId, Guid quotationId, CancellationToken ct) =>
        await db.Quotations.AsNoTracking().Where(q => q.Id == quotationId && q.SupplierId == supplierId)
            .Select(q => (Guid?)q.RfqId).SingleOrDefaultAsync(ct) ?? throw QuotationError.Missing();

    private static async Task<Rfq> InvitedAsync(BuildProDbContext db, Guid supplierId, Guid rfqId, CancellationToken ct) =>
        await PostgresRfqStore.InvitedRfqs(db, supplierId).SingleOrDefaultAsync(r => r.Id == rfqId, ct)
            ?? throw QuotationError.Missing();

    private static async Task<QuotationLine[]> LinesAsync(BuildProDbContext db, Guid rfqId, Guid quotationId, CancellationToken ct)
    {
        var batch = await (from offered in db.QuotationItems.AsNoTracking()
                           join line in db.RfqItems.AsNoTracking() on offered.RfqItemId equals line.Id
                           join material in db.Materials.AsNoTracking() on line.MaterialId equals material.Id
                           where offered.QuotationId == quotationId && line.RfqId == rfqId
                           orderby line.Id
                           select new { offered, material.Name, line.Unit }).ToArrayAsync(ct);
        return batch.Select(x => new QuotationLine(x.offered.Id, x.offered.RfqItemId, x.Name, x.Unit,
            RfqCodes.Quantity(x.offered.OfferedQuantity), RfqCodes.Quantity(x.offered.UnitPrice), x.offered.EstimatedDeliveryDays)).ToArray();
    }

    private static async Task<VersionedQuotation> SupplierViewAsync(BuildProDbContext db, Rfq rfq, Quotation quote,
        uint xmin, DateTime now, CancellationToken ct)
    {
        var lines = await LinesAsync(db, rfq.Id, quote.Id, ct);
        var canEdit = quote.Status == QuotationStatus.Draft && now < rfq.SubmissionDeadline;
        var detail = new SupplierQuotation(quote.Id, rfq.Id, quote.Status == QuotationStatus.Draft ? "DRAFT" : "SUBMITTED",
            rfq.CurrencyCode, quote.PaymentTerms, quote.CreatedAt, quote.SubmittedAt, lines, canEdit, canEdit && lines.Length != 0);
        return new(detail, QuotationRevision.Create(detail, xmin));
    }

    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
