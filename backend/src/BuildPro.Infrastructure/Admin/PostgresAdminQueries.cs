using System.Data;
using BuildPro.Application.Admin;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Admin;

// Read-only platform administration queries. Every call re-verifies, inside the same snapshot, that the caller is an
// active, organization-less System Administrator, so a stale claim or a business account never reads platform data.
// Projections name each exposed column; password hashes, sessions and tenant business tables are never touched.
internal sealed class PostgresAdminQueries(IDbContextFactory<BuildProDbContext>? factory = null) : IAdminQueries
{
    public async Task<bool> IsAdministratorAsync(AdminActor actor, CancellationToken ct) =>
        await Run(actor, _ => Task.FromResult(actor), ct) is not null;

    public Task<AdminDashboard?> DashboardAsync(AdminActor actor, CancellationToken ct) => Run(actor, async db =>
    {
        var accountStatuses = await db.Users.AsNoTracking().GroupBy(user => user.Status)
            .Select(group => new { group.Key, Count = group.LongCount() }).ToListAsync(ct);
        var organizationRows = await db.Organizations.AsNoTracking().GroupBy(org => new { org.Type, org.Status })
            .Select(group => new { group.Key.Type, group.Key.Status, Count = group.LongCount() }).ToListAsync(ct);
        var roles = await db.UserRoles.AsNoTracking().GroupBy(assignment => assignment.Role.Code)
            .Select(group => new { Code = group.Key, Count = group.LongCount() }).ToListAsync(ct);
        var activeAdministrators = await db.Users.AsNoTracking().LongCountAsync(user => user.Status == UserStatus.Active
            && user.OrganizationId == null && user.Roles.Any(assignment => assignment.Role.Code == RoleCodes.SystemAdministrator), ct);

        var statusCounts = AdminCodes.AccountStatuses.ToDictionary(code => code,
            code => accountStatuses.Where(row => AdminCodes.Status(row.Key) == code).Sum(row => row.Count));
        var organizationStatuses = AdminCodes.OrganizationStatuses.ToDictionary(code => code,
            code => organizationRows.Where(row => AdminCodes.Status(row.Status) == code).Sum(row => row.Count));
        var organizationTypes = AdminCodes.OrganizationTypes.ToDictionary(code => code,
            code => organizationRows.Where(row => AdminCodes.Type(row.Type) == code).Sum(row => row.Count));
        var roleCounts = AdminCodes.Roles.ToDictionary(code => code, code => roles.Where(row => row.Code == code).Sum(row => row.Count));
        return new AdminDashboard(statusCounts.Values.Sum(), statusCounts, organizationStatuses.Values.Sum(), organizationStatuses,
            organizationTypes, roleCounts, activeAdministrators);
    }, ct);

    public Task<AdminUserPage?> UsersAsync(AdminActor actor, AdminUserQuery query, CancellationToken ct) => Run(actor, async db =>
    {
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrEmpty(query.Search))
        {
            var pattern = "%" + Escape(query.Search) + "%";
            users = users.Where(user => EF.Functions.ILike(user.FullName, pattern, "\\") || EF.Functions.ILike(user.Email, pattern, "\\"));
        }
        if (query.PlatformOnly) users = users.Where(user => user.OrganizationId == null);
        else if (query.OrganizationId is Guid organizationId) users = users.Where(user => user.OrganizationId == organizationId);
        if (query.Role is { } role) users = users.Where(user => user.Roles.Any(assignment => assignment.Role.Code == role));
        if (AdminCodes.ParseUserStatus(query.Status) is UserStatus status) users = users.Where(user => user.Status == status);

        var total = await users.LongCountAsync(ct);
        var rows = await users.OrderBy(user => user.FullName).ThenBy(user => user.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(user => new
            {
                user.Id, user.FullName, user.Email, user.Status, user.CreatedAt, user.OrganizationId,
                Roles = user.Roles.Select(assignment => assignment.Role.Code).ToList(),
            }).ToListAsync(ct);
        var organizations = await References(db, rows.Select(row => row.OrganizationId), ct);
        var data = rows.Select(row => new AdminUser(row.Id, row.FullName, row.Email,
            row.OrganizationId is Guid id ? organizations.GetValueOrDefault(id) : null, Ordered(row.Roles), AdminCodes.Status(row.Status), row.CreatedAt)).ToList();
        return new AdminUserPage(data, Page(query.Page, query.PageSize, total));
    }, ct);

    public Task<AdminLookup<AdminUser>?> UserAsync(AdminActor actor, Guid userId, CancellationToken ct) => Run(actor, async db =>
        await LoadUserAsync(db, userId, ct) is { } loaded ? new AdminLookup<AdminUser>(loaded.User, loaded.Revision) : new AdminLookup<AdminUser>(null), ct);

    /// <summary>Explicit user projection plus its ETag revision; shared by the read and mutation paths.</summary>
    internal static async Task<(AdminUser User, string Revision)?> LoadUserAsync(BuildProDbContext db, Guid userId, CancellationToken ct)
    {
        var row = await db.Users.AsNoTracking().Where(user => user.Id == userId)
            .Select(user => new
            {
                user.Id, user.FullName, user.Email, user.Status, user.CreatedAt, user.OrganizationId,
                Roles = user.Roles.Select(assignment => assignment.Role.Code).ToList(),
            }).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var organizations = await References(db, [row.OrganizationId], ct);
        var revision = AdminRevision.ForUser(row.Id, await AdminRows.UserXminAsync(db, row.Id, ct), row.OrganizationId,
            AdminCodes.Status(row.Status), row.Roles);
        return (new AdminUser(row.Id, row.FullName, row.Email, row.OrganizationId is Guid id ? organizations.GetValueOrDefault(id) : null,
            Ordered(row.Roles), AdminCodes.Status(row.Status), row.CreatedAt), revision);
    }

    /// <summary>Organization summary plus its ETag revision; shared by the read and mutation paths.</summary>
    internal static async Task<(AdminOrganization Organization, string Revision)?> LoadOrganizationAsync(BuildProDbContext db, Guid organizationId,
        CancellationToken ct)
    {
        var organization = await Summaries(db, db.Organizations.AsNoTracking().Where(org => org.Id == organizationId)).SingleOrDefaultAsync(ct);
        if (organization is null) return null;
        return (organization, AdminRevision.ForOrganization(organization.OrganizationId,
            await AdminRows.OrganizationXminAsync(db, organizationId, ct), organization.Name, organization.Type, organization.Status));
    }

    public Task<AdminOrganizationPage?> OrganizationsAsync(AdminActor actor, AdminOrganizationQuery query, CancellationToken ct) => Run(actor, async db =>
    {
        var organizations = db.Organizations.AsNoTracking();
        if (!string.IsNullOrEmpty(query.Search))
        {
            var pattern = "%" + Escape(query.Search) + "%";
            organizations = organizations.Where(org => EF.Functions.ILike(org.Name, pattern, "\\"));
        }
        if (AdminCodes.ParseOrganizationType(query.Type) is OrganizationType type) organizations = organizations.Where(org => org.Type == type);
        if (AdminCodes.ParseOrganizationStatus(query.Status) is OrganizationStatus status) organizations = organizations.Where(org => org.Status == status);
        var total = await organizations.LongCountAsync(ct);
        var data = await Summaries(db, organizations.OrderBy(org => org.Name).ThenBy(org => org.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)).ToListAsync(ct);
        return new AdminOrganizationPage(data, Page(query.Page, query.PageSize, total));
    }, ct);

    public Task<AdminLookup<AdminOrganizationDetail>?> OrganizationAsync(AdminActor actor, Guid organizationId, CancellationToken ct) => Run(actor, async db =>
    {
        var organization = await Summaries(db, db.Organizations.AsNoTracking().Where(org => org.Id == organizationId)).SingleOrDefaultAsync(ct);
        if (organization is null) return new AdminLookup<AdminOrganizationDetail>(null);
        var members = await db.Users.AsNoTracking().Where(user => user.OrganizationId == organizationId)
            .OrderBy(user => user.FullName).ThenBy(user => user.Id).Take(AdminLimits.MemberPreview)
            .Select(user => new { user.Id, user.FullName, user.Email, user.Status, Roles = user.Roles.Select(assignment => assignment.Role.Code).ToList() })
            .ToListAsync(ct);
        var roles = await db.UserRoles.AsNoTracking().Where(assignment => db.Users.Any(user => user.Id == assignment.UserId && user.OrganizationId == organizationId))
            .GroupBy(assignment => assignment.Role.Code).Select(group => new { Code = group.Key, Count = group.LongCount() }).ToListAsync(ct);
        var revision = (await LoadOrganizationAsync(db, organizationId, ct))?.Revision;
        return new AdminLookup<AdminOrganizationDetail>(new AdminOrganizationDetail(organization,
            members.Select(member => new AdminMember(member.Id, member.FullName, member.Email, Ordered(member.Roles), AdminCodes.Status(member.Status))).ToList(),
            AdminCodes.Roles.ToDictionary(code => code, code => roles.Where(row => row.Code == code).Sum(row => row.Count))), revision);
    }, ct);

    public Task<AdminSystemStatus?> SystemAsync(AdminActor actor, CancellationToken ct) => Run(actor, async db =>
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
        var major = await db.Database.SqlQuery<int>($"SELECT (pg_catalog.current_setting('server_version_num')::int / 10000) AS \"Value\"").SingleAsync(ct);
        return new AdminSystemStatus("AVAILABLE", major, applied.LastOrDefault(), pending, DateTime.UtcNow);
    }, ct);

    private async Task<T?> Run<T>(AdminActor actor, Func<BuildProDbContext, Task<T>> read, CancellationToken ct) where T : class
    {
        if (factory is null) throw new AdminUnavailableException();
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not null) return null;
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var authorized = await db.Users.AsNoTracking().AnyAsync(user => user.Id == actor.UserId && user.Status == UserStatus.Active
                && user.OrganizationId == null && user.Roles.Any(assignment => assignment.Role.Code == RoleCodes.SystemAdministrator), ct);
            if (!authorized) return null;
            var result = await read(db);
            await snapshot.CommitAsync(ct);
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not AdminUnavailableException)
        {
            throw new AdminUnavailableException(exception);
        }
    }

    private static IQueryable<AdminOrganization> Summaries(BuildProDbContext db, IQueryable<Organization> organizations) =>
        organizations.Select(org => new AdminOrganization(org.Id, org.Name,
            org.Type == OrganizationType.Supplier ? "SUPPLIER" : "CONSTRUCTION_COMPANY",
            org.Status == OrganizationStatus.Active ? "ACTIVE" : "INACTIVE", org.CreatedAt,
            db.Users.LongCount(user => user.OrganizationId == org.Id),
            db.Users.LongCount(user => user.OrganizationId == org.Id && user.Status == UserStatus.Active)));

    private static async Task<Dictionary<Guid, AdminOrganizationReference>> References(BuildProDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        if (wanted.Count == 0) return new();
        var rows = await db.Organizations.AsNoTracking().Where(org => wanted.Contains(org.Id))
            .Select(org => new { org.Id, org.Name, org.Type, org.Status }).ToListAsync(ct);
        return rows.ToDictionary(row => row.Id, row => new AdminOrganizationReference(row.Id, row.Name, AdminCodes.Type(row.Type), AdminCodes.Status(row.Status)));
    }

    private static IReadOnlyList<string> Ordered(IEnumerable<string> roles) => AdminCodes.Roles.Where(roles.Contains).ToList();
    private static AdminPageInfo Page(int number, int size, long total) => new(number, size, total, total == 0 ? 0 : (total + size - 1) / size);
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
