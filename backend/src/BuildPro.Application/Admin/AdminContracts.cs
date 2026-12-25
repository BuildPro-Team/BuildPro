using BuildPro.Domain.Identity;

namespace BuildPro.Application.Admin;

// Read-only platform administration contracts. They expose platform identity and organization metadata only:
// no credentials, sessions, password hashes or tenant business records (projects, tasks, requests, RFQs,
// quotations, purchase orders, deliveries or conversations).

/// <summary>The authenticated caller; the query layer re-verifies an active, organization-less System Administrator.</summary>
public sealed record AdminActor(Guid UserId, Guid? OrganizationId);

public sealed record AdminPageInfo(int Number, int Size, long TotalItems, long TotalPages);

/// <summary>Account counts are lifecycle states (ACTIVE, INACTIVE, SUSPENDED), never online presence.</summary>
public sealed record AdminDashboard(
    long TotalAccounts,
    IReadOnlyDictionary<string, long> AccountStatuses,
    long TotalOrganizations,
    IReadOnlyDictionary<string, long> OrganizationStatuses,
    IReadOnlyDictionary<string, long> OrganizationTypes,
    IReadOnlyDictionary<string, long> RoleAssignments,
    long ActiveAdministrators);

public sealed record AdminOrganizationReference(Guid OrganizationId, string Name, string Type, string Status);

public sealed record AdminUser(Guid UserId, string FullName, string Email, AdminOrganizationReference? Organization,
    IReadOnlyList<string> Roles, string Status, DateTime CreatedAt);

public sealed record AdminUserPage(IReadOnlyList<AdminUser> Data, AdminPageInfo Page);

public sealed record AdminOrganization(Guid OrganizationId, string Name, string Type, string Status, DateTime CreatedAt,
    long MemberCount, long ActiveMemberCount);

public sealed record AdminOrganizationPage(IReadOnlyList<AdminOrganization> Data, AdminPageInfo Page);

public sealed record AdminMember(Guid UserId, string FullName, string Email, IReadOnlyList<string> Roles, string Status);

/// <summary>Organization detail with a bounded member list (<see cref="AdminLimits.MemberPreview"/>) and exact totals.</summary>
public sealed record AdminOrganizationDetail(AdminOrganization Organization, IReadOnlyList<AdminMember> Members,
    IReadOnlyDictionary<string, long> RoleAssignments);

public sealed record AdminUserQuery(int Page, int PageSize, string? Search, Guid? OrganizationId, bool PlatformOnly, string? Role, string? Status);

public sealed record AdminOrganizationQuery(int Page, int PageSize, string? Search, string? Type, string? Status);

public static class AdminLimits
{
    public const int MaxPageSize = 100;
    public const int MaxSearchLength = 200;
    public const int MemberPreview = 100;
}

public static class AdminCodes
{
    public static readonly string[] AccountStatuses = ["ACTIVE", "INACTIVE", "SUSPENDED"];
    public static readonly string[] OrganizationStatuses = ["ACTIVE", "INACTIVE"];
    public static readonly string[] OrganizationTypes = ["CONSTRUCTION_COMPANY", "SUPPLIER"];
    public static readonly string[] Roles = [RoleCodes.SystemAdministrator, RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer, RoleCodes.Supplier];

    public static string Status(UserStatus status) => status.ToString().ToUpperInvariant();
    public static string Status(OrganizationStatus status) => status.ToString().ToUpperInvariant();
    public static string Type(OrganizationType type) => type == OrganizationType.Supplier ? "SUPPLIER" : "CONSTRUCTION_COMPANY";
    public static UserStatus? ParseUserStatus(string? value) => value switch { "ACTIVE" => UserStatus.Active, "INACTIVE" => UserStatus.Inactive, "SUSPENDED" => UserStatus.Suspended, _ => null };
    public static OrganizationStatus? ParseOrganizationStatus(string? value) => value switch { "ACTIVE" => OrganizationStatus.Active, "INACTIVE" => OrganizationStatus.Inactive, _ => null };
    public static OrganizationType? ParseOrganizationType(string? value) => value switch { "CONSTRUCTION_COMPANY" => OrganizationType.ConstructionCompany, "SUPPLIER" => OrganizationType.Supplier, _ => null };
}

/// <summary>Returns null when the caller is not an active platform administrator (the API answers 403).</summary>
public interface IAdminQueries
{
    Task<bool> IsAdministratorAsync(AdminActor actor, CancellationToken ct);
    Task<AdminDashboard?> DashboardAsync(AdminActor actor, CancellationToken ct);
    Task<AdminUserPage?> UsersAsync(AdminActor actor, AdminUserQuery query, CancellationToken ct);
    /// <summary>Null when unauthorized; <see cref="AdminLookup{T}.NotFound"/> when the user does not exist.</summary>
    Task<AdminLookup<AdminUser>?> UserAsync(AdminActor actor, Guid userId, CancellationToken ct);
    Task<AdminOrganizationPage?> OrganizationsAsync(AdminActor actor, AdminOrganizationQuery query, CancellationToken ct);
    Task<AdminLookup<AdminOrganizationDetail>?> OrganizationAsync(AdminActor actor, Guid organizationId, CancellationToken ct);
    /// <summary>Sanitized platform status: schema version and database reachability only, never configuration or secrets.</summary>
    Task<AdminSystemStatus?> SystemAsync(AdminActor actor, CancellationToken ct);
}

/// <summary>
/// Truthful, sanitized system information. No CPU, memory, uptime or incident statistics are collected by BuildPro,
/// so none are reported. Administrative audit events are written to the server's structured log only.
/// </summary>
public sealed record AdminSystemStatus(string DatabaseStatus, int DatabaseMajorVersion, string? SchemaVersion, int PendingMigrations,
    DateTime CheckedAt);

/// <summary>A lookup result; <see cref="Revision"/> is the ETag used by the matching mutation's If-Match.</summary>
public sealed record AdminLookup<T>(T? Value, string? Revision = null) where T : class
{
    public bool NotFound => Value is null;
}

public sealed class AdminUnavailableException : Exception
{
    public AdminUnavailableException() : base("Administration data is temporarily unavailable.") { }
    public AdminUnavailableException(Exception inner) : base("Administration data is temporarily unavailable.", inner) { }
}
