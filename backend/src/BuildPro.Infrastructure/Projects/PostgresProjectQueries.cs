using System.Data;
using BuildPro.Application.Projects;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Projects;

public sealed class PostgresProjectQueries(IDbContextFactory<BuildProDbContext> factory) : IProjectQueries
{
    public Task<ProjectOutcome<ProjectPage<ProjectView>>> ListAsync(ProjectActor actor, ProjectQuery query, CancellationToken ct) =>
        ReadAsync(actor, false, async (db, state) =>
        {
            var rows = Scope(db, actor, state);
            if (query.Status is not null)
            {
                var status = query.Status == "ACTIVE" ? ProjectStatus.Active : ProjectStatus.Completed;
                rows = rows.Where(x => x.Status == status);
            }
            if (!string.IsNullOrEmpty(query.Search)) rows = rows.Where(x => EF.Functions.ILike(x.Name, Pattern(query.Search), "\\"));
            var total = await rows.LongCountAsync(ct);
            var ordered = query.Descending ? rows.OrderByDescending(x => x.Name).ThenByDescending(x => x.Id)
                : rows.OrderBy(x => x.Name).ThenBy(x => x.Id);
            var data = await ordered.Skip(query.Offset).Take(query.PageSize)
                .Select(x => new ProjectRow(x.Id, x.OrganizationId, x.Name, x.Status, x.CreatedAt, EF.Property<uint>(x, "xmin"))).ToArrayAsync(ct);
            return ProjectOutcome<ProjectPage<ProjectView>>.Success(Page(data.Select(View).ToArray(), query, total));
        }, ct);

    public Task<ProjectOutcome<VersionedProject<ProjectView>>> DetailAsync(ProjectActor actor, Guid projectId, CancellationToken ct) =>
        ReadAsync(actor, false, async (db, state) =>
        {
            var row = await Scope(db, actor, state).Where(x => x.Id == projectId)
                .Select(x => new ProjectRow(x.Id, x.OrganizationId, x.Name, x.Status, x.CreatedAt, EF.Property<uint>(x, "xmin"))).SingleOrDefaultAsync(ct);
            if (row is null) return ProjectOutcome<VersionedProject<ProjectView>>.Fail(ProjectErrorKind.NotFound);
            var view = View(row);
            return ProjectOutcome<VersionedProject<ProjectView>>.Success(new(view, ProjectRevision.ForProject(view, row.Xmin)));
        }, ct);

    public Task<ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>> MembersAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) =>
        ReadAsync(actor, true, async (db, state) =>
        {
            if (!await Scope(db, actor, state).AnyAsync(x => x.Id == projectId, ct))
                return ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>.Fail(ProjectErrorKind.NotFound);
            var rows = from member in db.ProjectMembers.AsNoTracking()
                       join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                       where member.ProjectId == projectId && user.OrganizationId == actor.OrganizationId
                       select new
                       {
                           member.ProjectId,
                           UserId = user.Id,
                           member.JoinedAt,
                           user.FullName,
                           Roles = user.Roles.Where(r => r.Role.Code == RoleCodes.Manager || r.Role.Code == RoleCodes.SiteEngineer || r.Role.Code == RoleCodes.ProcurementOfficer)
                               .Select(r => r.Role.Code).ToArray(),
                           Xmin = EF.Property<uint>(member, "xmin")
                       };
            if (!string.IsNullOrEmpty(query.Search)) rows = rows.Where(x => EF.Functions.ILike(x.FullName, Pattern(query.Search), "\\"));
            var total = await rows.LongCountAsync(ct);
            var ordered = query.Descending ? rows.OrderByDescending(x => x.FullName).ThenByDescending(x => x.UserId)
                : rows.OrderBy(x => x.FullName).ThenBy(x => x.UserId);
            var data = await ordered.Skip(query.Offset).Take(query.PageSize).ToArrayAsync(ct);
            var members = data.Select(x =>
            {
                var view = new ProjectMemberView(x.ProjectId, x.UserId, x.JoinedAt, x.FullName, x.Roles.Order(StringComparer.Ordinal).ToArray());
                return new VersionedProject<ProjectMemberView>(view, ProjectRevision.ForMember(view, x.Xmin));
            }).ToArray();
            return ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>.Success(Page(members, query, total));
        }, ct);

    public Task<ProjectOutcome<ProjectPage<EligibleProjectUser>>> EligibleAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) =>
        ReadAsync(actor, true, async (db, state) =>
        {
            if (!await Scope(db, actor, state).AnyAsync(x => x.Id == projectId, ct))
                return ProjectOutcome<ProjectPage<EligibleProjectUser>>.Fail(ProjectErrorKind.NotFound);
            var rows = db.Users.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId && x.Status == UserStatus.Active
                && x.Roles.Any(r => r.Role.Code == RoleCodes.Manager || r.Role.Code == RoleCodes.SiteEngineer || r.Role.Code == RoleCodes.ProcurementOfficer)
                && !db.ProjectMembers.Any(m => m.ProjectId == projectId && m.UserId == x.Id));
            if (!string.IsNullOrEmpty(query.Search)) rows = rows.Where(x => EF.Functions.ILike(x.FullName, Pattern(query.Search), "\\"));
            var total = await rows.LongCountAsync(ct);
            var ordered = query.Descending ? rows.OrderByDescending(x => x.FullName).ThenByDescending(x => x.Id)
                : rows.OrderBy(x => x.FullName).ThenBy(x => x.Id);
            var data = await ordered.Skip(query.Offset).Take(query.PageSize)
                .Select(x => new EligibleProjectUser(x.Id, x.FullName,
                    x.Roles.Where(r => r.Role.Code == RoleCodes.Manager || r.Role.Code == RoleCodes.SiteEngineer || r.Role.Code == RoleCodes.ProcurementOfficer)
                        .Select(r => r.Role.Code).ToArray())).ToArrayAsync(ct);
            return ProjectOutcome<ProjectPage<EligibleProjectUser>>.Success(Page(data.Select(x => x with { BuyerRoles = x.BuyerRoles.Order(StringComparer.Ordinal).ToArray() }).ToArray(), query, total));
        }, ct);

    private async Task<ProjectOutcome<T>> ReadAsync<T>(ProjectActor actor, bool managerOnly,
        Func<BuildProDbContext, ActorState, Task<ProjectOutcome<T>>> read, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is null) return ProjectOutcome<T>.Fail(ProjectErrorKind.Forbidden);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            // Every request obtains a fresh primary snapshot. Count, items, authorization and revisions agree.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var state = await db.Users.AsNoTracking().Where(x => x.Id == actor.UserId && x.OrganizationId == actor.OrganizationId
                    && x.Status == UserStatus.Active && db.Organizations.Any(o => o.Id == x.OrganizationId
                        && o.Type == OrganizationType.ConstructionCompany && o.Status == OrganizationStatus.Active))
                .Select(x => new ActorState(x.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                    x.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer || r.Role.Code == RoleCodes.ProcurementOfficer))).SingleOrDefaultAsync(ct);
            if (state is null || (!state.Manager && (managerOnly || !state.Reader))) return ProjectOutcome<T>.Fail(ProjectErrorKind.Forbidden);
            var result = await read(db, state);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        { return ProjectOutcome<T>.Fail(ProjectErrorKind.Unavailable); }
    }

    private static IQueryable<Project> Scope(BuildProDbContext db, ProjectActor actor, ActorState state) =>
        db.Projects.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId
            && (state.Manager || db.ProjectMembers.Any(m => m.ProjectId == x.Id && m.UserId == actor.UserId)));
    private static ProjectView View(ProjectRow row) => new(row.Id, row.OrganizationId, row.Name, row.Status.ToString().ToUpperInvariant(), row.CreatedAt);
    private static ProjectPage<T> Page<T>(IReadOnlyList<T> data, ProjectQuery query, long total) =>
        new(data, new(query.Page, query.PageSize, total, total == 0 ? 0 : (total + query.PageSize - 1) / query.PageSize));
    private static string Pattern(string value) => "%" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
    private sealed record ActorState(bool Manager, bool Reader);
    private sealed record ProjectRow(Guid Id, Guid OrganizationId, string Name, ProjectStatus Status, DateTime CreatedAt, uint Xmin);
}
