using System.Data;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Rfqs;

public sealed partial class PostgresRfqStore(TimeProvider clock, IDbContextFactory<BuildProDbContext>? factory = null) : IRfqStore
{
    public Task<RfqBuyerPage> ListBuyerAsync(RfqActor actor, Guid projectId, RfqPageQuery page, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var roles = await BuyerRolesAsync(db, actor, ct);
            var access = await BuyerProjects(db, actor, roles.Manager).Where(p => p.Id == projectId)
                .Select(p => new
                {
                    p.Status,
                    Member = db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor.UserId)
                }).SingleOrDefaultAsync(ct) ?? throw RfqError.Missing();

            var result = await SummariesAsync(db.Rfqs.AsNoTracking().Where(x => x.ProjectId == projectId), page, ct);
            return new RfqBuyerPage(result.Data, result.Page, roles.Procurement && access.Member && access.Status == ProjectStatus.Active);
        }, ct);

    public Task<RfqPage<RfqDemand>> ListDemandAsync(RfqActor actor, Guid projectId, RfqPageQuery page, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var roles = await BuyerRolesAsync(db, actor, ct);
            if (!roles.Procurement) throw RfqError.Denied();
            if (!await BuyerProjects(db, actor, false).AnyAsync(p => p.Id == projectId, ct)) throw RfqError.Missing();

            var candidates = ApprovedDemand(db, projectId);
            var offset = page.Offset;
            var count = await candidates.LongCountAsync(ct);
            var batch = await candidates.OrderBy(x => x.MaterialRequestId).ThenBy(x => x.MaterialRequestItemId)
                .Skip(offset).Take(page.PageSize)
                .Join(db.Materials, x => x.MaterialId, material => material.Id, (source, material) => new { source, material.Name })
                .OrderBy(x => x.source.MaterialRequestId).ThenBy(x => x.source.MaterialRequestItemId).ToArrayAsync(ct);
            var allocations = await EffectiveAsync(db, batch.Select(x => x.source.MaterialRequestItemId).ToArray(), ct);
            return Page(batch.Select(x =>
            {
                var row = x.source;
                return new RfqDemand(row.MaterialRequestId, row.MaterialRequestItemId, row.MaterialId, x.Name,
                    RfqCodes.Quantity(row.Quantity), RfqCodes.Quantity(row.Quantity - allocations.GetValueOrDefault(row.MaterialRequestItemId)),
                    row.Unit, row.DeliveryDate, row.Specification);
            }).ToArray(), page, count);
        }, ct);

    public Task<VersionedRfq> BuyerDetailAsync(RfqActor actor, Guid rfqId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var roles = await BuyerRolesAsync(db, actor, ct);
            var row = await db.Rfqs.AsNoTracking().Where(x => x.Id == rfqId)
                .Join(BuyerProjects(db, actor, roles.Manager), r => r.ProjectId, p => p.Id, (r, p) => new
                {
                    Rfq = r,
                    p.Status,
                    Member = db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor.UserId),
                    Revision = EF.Property<uint>(r, "xmin")
                }).SingleOrDefaultAsync(ct) ?? throw RfqError.Missing();
            return await BuyerViewAsync(db, row.Rfq, row.Revision, roles.Procurement && row.Member, row.Status, ct);
        }, ct);

    public Task<RfqPage<RfqSummary>> ListInvitedAsync(RfqActor actor, RfqPageQuery page, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var supplierId = await SupplierScopeAsync(db, actor, ct);
            return await SummariesAsync(InvitedRfqs(db, supplierId), page, ct);
        }, ct);

    public Task<RfqSupplierDetail> InvitedDetailAsync(RfqActor actor, Guid rfqId, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            var supplierId = await SupplierScopeAsync(db, actor, ct);
            var rfq = await InvitedRfqs(db, supplierId).SingleOrDefaultAsync(x => x.Id == rfqId, ct) ?? throw RfqError.Missing();
            return new RfqSupplierDetail(rfq.Id, rfq.Title, rfq.CurrencyCode, RfqCodes.Status(rfq.Status),
                rfq.SubmissionDeadline, await LinesAsync(db, rfq.Id, ct));
        }, ct);

    private async Task<T> InTransactionAsync<T>(IsolationLevel isolation, Func<BuildProDbContext, Task<T>> action, CancellationToken ct)
    {
        if (factory is null)
            throw RfqError.Unavailable();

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
            throw new RfqError(412, "RFQ_VERSION_CONFLICT");
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw RfqError.Unavailable();
        }
    }

    private static Task<BuyerRoles> BuyerRolesAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct) =>
        BuyerRolesAsync(db, actor, write: false, ct);

    private static async Task<BuyerRoles> BuyerRolesAsync(BuildProDbContext db, RfqActor actor, bool write, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is null) throw RfqError.Denied();
        var result = await ActiveUsers(db, actor, OrganizationType.ConstructionCompany)
            .Select(u => new BuyerRoles(u.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                u.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer))).SingleOrDefaultAsync(ct);
        if (result is null || !result.Procurement && (write || !result.Manager)) throw RfqError.Denied();
        return result;
    }

    internal static IQueryable<User> ActiveUsers(BuildProDbContext db, RfqActor actor, OrganizationType organizationType) =>
        db.Users.AsNoTracking().Where(u => u.Id == actor.UserId && u.OrganizationId == actor.OrganizationId
            && u.Status == UserStatus.Active && db.Organizations.Any(o => o.Id == u.OrganizationId
                && o.Status == OrganizationStatus.Active && o.Type == organizationType));

    internal static IQueryable<Project> BuyerProjects(BuildProDbContext db, RfqActor actor, bool manager) =>
        db.Projects.AsNoTracking().Where(p => p.OrganizationId == actor.OrganizationId
            && (manager || db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor.UserId)));

    private static async Task<Guid> SupplierScopeAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        if (!await ActiveUsers(db, actor, OrganizationType.Supplier)
                .AnyAsync(u => u.Roles.Any(r => r.Role.Code == RoleCodes.Supplier), ct))
            throw RfqError.Denied();

        return await db.Suppliers.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId && x.Status == SupplierStatus.Active)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct) ?? throw RfqError.Missing();
    }

    internal static IQueryable<Rfq> InvitedRfqs(BuildProDbContext db, Guid supplierId) =>
        db.Rfqs.AsNoTracking().Where(x => x.Status == RfqStatus.Issued
            && db.RfqInvitations.Any(i => i.RfqId == x.Id && i.SupplierId == supplierId && i.Status == RfqInvitationStatus.Invited));

    private static async Task<RfqPage<RfqSummary>> SummariesAsync(IQueryable<Rfq> query, RfqPageQuery page, CancellationToken ct)
    {
        var offset = page.Offset;
        var count = await query.LongCountAsync(ct);
        var batch = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(offset).Take(page.PageSize)
            .Select(x => new { x.Id, x.Title, x.CurrencyCode, x.Status, x.SubmissionDeadline }).ToArrayAsync(ct);

        return Page(batch.Select(x => new RfqSummary(x.Id, x.Title, x.CurrencyCode,
            RfqCodes.Status(x.Status), x.SubmissionDeadline)).ToArray(), page, count);
    }

    private static RfqPage<T> Page<T>(T[] data, RfqPageQuery page, long count) =>
        new(data, new(page.Page, page.PageSize, count, (count + page.PageSize - 1) / page.PageSize));

    internal static async Task<RfqLine[]> LinesAsync(BuildProDbContext db, Guid rfqId, CancellationToken ct)
    {
        var lines = await db.RfqItems.AsNoTracking().Where(x => x.RfqId == rfqId)
            .Join(db.Materials, x => x.MaterialId, m => m.Id, (line, m) => new { line, m.Name })
            .OrderBy(x => x.line.Id).ToArrayAsync(ct);

        return lines.Select(x => new RfqLine(x.line.Id, x.line.MaterialId, x.Name, RfqCodes.Quantity(x.line.RequestedQuantity),
            x.line.Unit, x.line.RequiredDeliveryDate, x.line.Specification)).ToArray();
    }

    private static async Task<VersionedRfq> BuyerViewAsync(BuildProDbContext db, Rfq rfq, uint xmin, bool writer,
        ProjectStatus projectStatus, CancellationToken ct)
    {
        var lines = await LinesAsync(db, rfq.Id, ct);
        var sources = await db.RfqItemSources.AsNoTracking().Where(x => db.RfqItems.Any(i => i.Id == x.RfqItemId && i.RfqId == rfq.Id))
            .Join(db.MaterialRequestItems, x => x.MaterialRequestItemId, i => i.Id, (source, i) => new { source, i.MaterialRequestId })
            .OrderBy(x => x.source.RfqItemId).ThenBy(x => x.source.MaterialRequestItemId).ToArrayAsync(ct);
        var suppliers = await db.RfqInvitations.AsNoTracking().Where(x => x.RfqId == rfq.Id)
            .Join(db.Suppliers, x => x.SupplierId, s => s.Id, (invite, s) => new { invite, s.CompanyName })
            .OrderBy(x => x.invite.SupplierId).ToArrayAsync(ct);

        var canCancel = writer && (rfq.Status is RfqStatus.Draft or RfqStatus.Issued)
            && !await db.PurchaseOrders.AnyAsync(order => order.RfqId == rfq.Id, ct);
        var editable = writer && rfq.Status == RfqStatus.Draft && projectStatus == ProjectStatus.Active;
        var detail = new RfqBuyerDetail(rfq.Id, rfq.ProjectId, rfq.Title, rfq.CurrencyCode, RfqCodes.Status(rfq.Status),
            rfq.SubmissionDeadline, rfq.CreatedAt, lines,
            sources.Select(x => new RfqSource(x.source.RfqItemId, x.MaterialRequestId, x.source.MaterialRequestItemId,
                RfqCodes.Quantity(x.source.AllocatedQuantity))).ToArray(),
            suppliers.Select(x => new RfqSupplier(x.invite.SupplierId, x.CompanyName, x.invite.InvitedAt,
                RfqCodes.Invitation(x.invite.Status))).ToArray(),
            editable, editable && lines.Length != 0 && suppliers.Length != 0,
            canCancel);
        return new(detail, RfqRevision.Create(detail, xmin));
    }

    private static IQueryable<ApprovedRfqSource> ApprovedDemand(BuildProDbContext db, Guid projectId) =>
        from request in db.MaterialRequests.AsNoTracking()
        join item in db.MaterialRequestItems.AsNoTracking() on request.Id equals item.MaterialRequestId
        where request.ProjectId == projectId && request.Status == MaterialRequestStatus.Approved
        select new ApprovedRfqSource
        {
            MaterialRequestItemId = item.Id,
            MaterialRequestId = request.Id,
            MaterialId = item.MaterialId,
            Quantity = item.RequestedQuantity,
            Unit = item.Unit,
            DeliveryDate = request.RequiredDate,
            Specification = item.Specification
        };

    private static Task<Dictionary<Guid, decimal>> EffectiveAsync(BuildProDbContext db, Guid[] ids, CancellationToken ct) =>
        (from source in db.RfqItemSources.AsNoTracking()
         join line in db.RfqItems.AsNoTracking() on source.RfqItemId equals line.Id
         join rfq in db.Rfqs.AsNoTracking() on line.RfqId equals rfq.Id
         where rfq.Status == RfqStatus.Issued && ids.Contains(source.MaterialRequestItemId)
         group source by source.MaterialRequestItemId into matches
         select new { Id = matches.Key, Total = matches.Sum(x => x.AllocatedQuantity) })
        .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

    private sealed record BuyerRoles(bool Manager, bool Procurement);
}
