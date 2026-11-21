using System.Data;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.MaterialRequests;

// Reads: active Manager of the owning active construction organization (organization-wide), or an
// active Site Engineer / Procurement Officer who is a current member of the Project (MR-D02).
// Everything else is concealed as NotFound. One REPEATABLE READ snapshot per request.
public sealed class PostgresMaterialRequestQueries(IDbContextFactory<BuildProDbContext> factory) : IMaterialRequestQueries
{
    public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>> ListAsync(MaterialRequestActor actor,
        Guid projectId, MaterialRequestQuery query, CancellationToken ct) =>
        ReadAsync<MaterialRequestPage<MaterialRequestSummaryView>>(actor, async (db, roles) =>
        {
            if (!await VisibleProjects(db, actor, roles.Manager).AnyAsync(x => x == projectId, ct))
                return MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>.Fail(MaterialRequestErrorKind.NotFound);
            var rows = db.MaterialRequests.AsNoTracking().Where(x => x.ProjectId == projectId);
            if (query.Status is not null)
            {
                var status = MaterialRequestStatusCodes.FromCode(query.Status);
                rows = rows.Where(x => x.Status == status);
            }
            var total = await rows.LongCountAsync(ct);
            var data = await rows.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(query.Offset).Take(query.PageSize)
                .Select(x => new
                {
                    x.Id, x.ProjectId, x.RequestedByUserId,
                    Name = db.Users.Where(u => u.Id == x.RequestedByUserId).Select(u => u.FullName).Single(),
                    x.Status, x.RequiredDate, x.CreatedAt,
                    Count = db.MaterialRequestItems.Count(i => i.MaterialRequestId == x.Id)
                }).ToArrayAsync(ct);
            var page = new MaterialRequestPage<MaterialRequestSummaryView>(
                data.Select(x => new MaterialRequestSummaryView(x.Id, x.ProjectId, x.RequestedByUserId, x.Name,
                    MaterialRequestStatusCodes.ToCode(x.Status), x.RequiredDate, x.CreatedAt, x.Count)).ToArray(),
                new(query.Page, query.PageSize, total, total == 0 ? 0 : (total + query.PageSize - 1) / query.PageSize));
            return MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>.Success(page);
        }, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DetailAsync(MaterialRequestActor actor, Guid requestId, CancellationToken ct) =>
        ReadAsync<VersionedMaterialRequest>(actor, async (db, roles) =>
        {
            var visible = VisibleProjects(db, actor, roles.Manager);
            var header = await db.MaterialRequests.AsNoTracking().Where(x => x.Id == requestId && visible.Contains(x.ProjectId))
                .Select(x => new MaterialRequestSnapshot.HeaderRow(x.Id, x.ProjectId, x.RequestedByUserId,
                    db.Users.Where(u => u.Id == x.RequestedByUserId).Select(u => u.FullName).Single(),
                    x.Status, x.RequiredDate, x.CreatedAt, EF.Property<uint>(x, "xmin"))).SingleOrDefaultAsync(ct);
            if (header is null) return MaterialRequestOutcome<VersionedMaterialRequest>.Fail(MaterialRequestErrorKind.NotFound);
            var items = await db.MaterialRequestItems.AsNoTracking().Where(x => x.MaterialRequestId == requestId)
                .Join(db.Materials, i => i.MaterialId, m => m.Id, (i, m) => new MaterialRequestSnapshot.ItemRow(i.Id, i.MaterialId, m.Name,
                    i.RequestedQuantity, i.Unit, i.Specification, EF.Property<uint>(i, "xmin"))).ToArrayAsync(ct);
            return MaterialRequestOutcome<VersionedMaterialRequest>.Success(MaterialRequestSnapshot.Build(header, items));
        }, ct);

    // Draft history projection. The proposed actor/comment visibility remains internal pending review.
    internal Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>> HistoryAsync(
        MaterialRequestActor actor, Guid requestId, int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || (long)(page - 1) * pageSize > int.MaxValue)
            return Task.FromResult(MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>.Fail(MaterialRequestErrorKind.InvalidRequest, "page"));
        if (pageSize is < 1 or > MaterialRequestService.MaximumPageSize)
            return Task.FromResult(MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>.Fail(MaterialRequestErrorKind.InvalidRequest, "pageSize"));

        return ReadAsync<MaterialRequestPage<MaterialRequestDecision>>(actor, async (db, roles) =>
        {
            if (db.Model.FindEntityType(typeof(MaterialRequestDecision)) is null)
                return MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>.Fail(MaterialRequestErrorKind.Unavailable);
            var visible = VisibleProjects(db, actor, roles.Manager);
            if (!await db.MaterialRequests.AsNoTracking().AnyAsync(x => x.Id == requestId && visible.Contains(x.ProjectId)
                    && (roles.Manager || roles.Engineer && x.RequestedByUserId == actor.UserId), ct))
                return MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>.Fail(MaterialRequestErrorKind.NotFound);

            var rows = db.Set<MaterialRequestDecision>().AsNoTracking().Where(x => x.MaterialRequestId == requestId);
            var total = await rows.LongCountAsync(ct);
            var data = await rows.OrderByDescending(x => x.DecidedAt).ThenByDescending(x => x.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
            return MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>.Success(
                new(data, new(page, pageSize, total, total == 0 ? 0 : (total + pageSize - 1) / pageSize)));
        }, ct);
    }

    private async Task<MaterialRequestOutcome<T>> ReadAsync<T>(MaterialRequestActor actor,
        Func<BuildProDbContext, ReadRoles, Task<MaterialRequestOutcome<T>>> read, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is null) return MaterialRequestOutcome<T>.Fail(MaterialRequestErrorKind.Forbidden);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var state = await db.Users.AsNoTracking().Where(x => x.Id == actor.UserId && x.OrganizationId == actor.OrganizationId
                    && x.Status == UserStatus.Active && db.Organizations.Any(o => o.Id == x.OrganizationId
                        && o.Type == OrganizationType.ConstructionCompany && o.Status == OrganizationStatus.Active))
                .Select(x => new ReadRoles(
                    x.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                    x.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer),
                    x.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer))).SingleOrDefaultAsync(ct);
            if (state is null || !state.Manager && !state.Engineer && !state.Procurement)
                return MaterialRequestOutcome<T>.Fail(MaterialRequestErrorKind.Forbidden);
            var result = await read(db, state);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            return MaterialRequestOutcome<T>.Fail(MaterialRequestErrorKind.Unavailable);
        }
    }

    private static IQueryable<Guid> VisibleProjects(BuildProDbContext db, MaterialRequestActor actor, bool manager) =>
        db.Projects.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId
                && (manager || db.ProjectMembers.Any(m => m.ProjectId == x.Id && m.UserId == actor.UserId)))
            .Select(x => x.Id);

    private sealed record ReadRoles(bool Manager, bool Engineer, bool Procurement);
}
