using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildPro.Domain.Identity;

namespace BuildPro.Application.Admin;

// Platform administration mutations. Only organization-bound business accounts and organizations can be changed:
// platform (System Administrator) accounts are read-only here, so the API cannot lock out the acting administrator,
// remove the last administrator or grant platform access. Initial administrator creation stays with the operator
// bootstrap tool. Business accounts are created with an administrator-entered initial password under the approved
// InitialPasswordPolicy; it is hashed immediately and never returned, logged or stored in plaintext.

public sealed record AdminRoleChange(IReadOnlyList<string> Roles);

public sealed record AdminStatusChange(string Status);

public sealed record AdminOrganizationCreate(string Name, string Type);

/// <summary>Business-account creation input. A class, not a record, so no generated ToString can expose the password.</summary>
public sealed class AdminUserCreate(string fullName, string email, Guid organizationId, IReadOnlyList<string> roles, string password)
{
    public string FullName { get; } = fullName;
    public string Email { get; } = email;
    public Guid OrganizationId { get; } = organizationId;
    public IReadOnlyList<string> Roles { get; } = roles;
    public string Password { get; } = password;
    public override string ToString() => nameof(AdminUserCreate);
}

public enum AdminCommandStatus
{
    Success,
    Forbidden,
    NotFound,
    Invalid,
    StaleRevision,
    PlatformAccountProtected,
    NoChange,
    AccountNotActive,
    RoleNotEligible,
    OrganizationInactive,
    DuplicateOrganizationName,
    RoleCatalogIncomplete,
    DuplicateEmail,
    PasswordRejected,
}

/// <summary>Outcome of one administrative command. <see cref="Revision"/> is set with a versioned success.</summary>
/// <summary>Outcome of one administrative command. <see cref="Reason"/> is a fixed code (for example a password-policy reason).</summary>
public sealed record AdminCommandResult<T>(AdminCommandStatus Status, T? Value = null, string? Revision = null, string? Field = null,
    string? Reason = null) where T : class
{
    public bool IsSuccess => Status == AdminCommandStatus.Success;
    public static AdminCommandResult<T> Fail(AdminCommandStatus status, string? field = null, string? reason = null) => new(status, null, null, field, reason);
}

public interface IAdminCommands
{
    /// <summary>Replaces the business roles of an active, organization-bound account; revokes its sessions.</summary>
    Task<AdminCommandResult<AdminUser>> SetRolesAsync(AdminActor actor, Guid userId, string expectedRevision, AdminRoleChange change, CancellationToken ct);

    /// <summary>Changes the lifecycle status of an organization-bound account; revokes its sessions.</summary>
    Task<AdminCommandResult<AdminUser>> SetUserStatusAsync(AdminActor actor, Guid userId, string expectedRevision, AdminStatusChange change, CancellationToken ct);

    /// <summary>Creates an ACTIVE business account in an active organization with eligible business roles only.</summary>
    Task<AdminCommandResult<AdminUser>> CreateUserAsync(AdminActor actor, AdminUserCreate input, CancellationToken ct);

    Task<AdminCommandResult<AdminOrganization>> CreateOrganizationAsync(AdminActor actor, AdminOrganizationCreate input, CancellationToken ct);

    /// <summary>Activates or deactivates an organization. Deactivation revokes members' sessions; records are kept.</summary>
    Task<AdminCommandResult<AdminOrganization>> SetOrganizationStatusAsync(AdminActor actor, Guid organizationId, string expectedRevision, AdminStatusChange change, CancellationToken ct);
}

/// <summary>Business roles each organization type may hold. System Administrator is never assignable here.</summary>
public static class AdminRoleRules
{
    public static readonly string[] Construction = [RoleCodes.Manager, RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer];
    public static readonly string[] Supplier = [RoleCodes.Supplier];

    public static IReadOnlyList<string> Eligible(OrganizationType type) => type == OrganizationType.Supplier ? Supplier : Construction;

    public static bool IsEligible(OrganizationType type, IReadOnlyCollection<string> roles) =>
        roles.Count > 0 && roles.All(role => Eligible(type).Contains(role));
}

/// <summary>Opaque ETag revisions. Each one covers the row's xmin plus the state the command validates.</summary>
public static class AdminRevision
{
    public const string UserPrefix = "au-v1";
    public const string OrganizationPrefix = "ao-v1";

    public static string ForUser(Guid userId, long xmin, Guid? organizationId, string status, IEnumerable<string> roles) =>
        Create(UserPrefix, userId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture), organizationId?.ToString("D") ?? "-",
            status, string.Join(",", roles.Order(StringComparer.Ordinal)));

    public static string ForOrganization(Guid organizationId, long xmin, string name, string type, string status) =>
        Create(OrganizationPrefix, organizationId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture), name, type, status);

    public static bool Matches(string expected, string current) =>
        IsWellFormed(expected, null) && IsWellFormed(current, null)
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(current));

    public static bool IsWellFormed(string? revision, string? prefix)
    {
        if (revision is null) return false;
        var split = revision.Split('.');
        if (split.Length != 2 || split[0] is not (UserPrefix or OrganizationPrefix) || prefix is not null && split[0] != prefix
            || split[1].Length != 43 || split[1].Any(x => !char.IsAsciiLetterOrDigit(x) && x is not '-' and not '_'))
            return false;
        Span<byte> digest = stackalloc byte[32];
        return Convert.TryFromBase64String(split[1].Replace('-', '+').Replace('_', '/') + "=", digest, out var length) && length == 32;
    }

    private static string Create(string prefix, params string[] values)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(prefix + "\n" + string.Join("\n", values.Select(v => v.Length + ":" + v))));
        return prefix + "." + Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
