namespace BuildPro.Domain.Identity;

public sealed class User
{
    private readonly List<UserRole> _roles = [];
    public Guid Id { get; private set; }
    public Guid? OrganizationId { get; private set; }
    public string FullName { get; private set; } = null!;
    // Canonical Unicode casing is applied by PostgreSQL at the persistence boundary.
    public string Email { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public UserStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyCollection<UserRole> Roles => _roles.AsReadOnly();

    private User() { }

    public static User CreateBusinessUser(Organization organization, string fullName, string email,
        PasswordHash passwordHash, UserStatus status, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return Create(organization.Id, fullName, email, passwordHash, status, clock);
    }

    public static User CreatePlatformAdministrator(string fullName, string email, PasswordHash passwordHash,
        UserStatus status, Role administratorRole, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(administratorRole);
        if (administratorRole.Code != RoleCodes.SystemAdministrator)
            throw new ArgumentException("An explicit System Administrator role is required.", nameof(administratorRole));
        var user = Create(null, fullName, email, passwordHash, status, clock);
        user.AssignRole(administratorRole, clock);
        return user;
    }

    private static User Create(Guid? organizationId, string fullName, string email,
        PasswordHash passwordHash, UserStatus status, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(passwordHash);
        return new User
        {
            Id = Guid.CreateVersion7(), OrganizationId = organizationId,
            FullName = IdentityValues.Required(fullName, 200, nameof(fullName)),
            Email = RequiredEmail(email),
            PasswordHash = passwordHash.Encoded, Status = IdentityValues.Defined(status),
            CreatedAt = IdentityValues.UtcNow(clock)
        };
    }

    private static string RequiredEmail(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        if (email.Length > 254) throw new ArgumentException("Maximum email length is 254.", nameof(email));
        return email; // Do not apply CLR trim/casing rules; persistence uses the DB normalization expression.
    }

    public void AssignRole(Role role, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (_roles.Any(x => x.RoleId == role.Id)) throw new InvalidOperationException("Role already assigned.");
        _roles.Add(new UserRole(Id, role, clock));
    }

    // Callers must load Roles and Role before changing assignments; persistence validates the final DB state too.
    public void RemoveRole(Guid roleId)
    {
        var assignment = _roles.SingleOrDefault(x => x.RoleId == roleId)
            ?? throw new InvalidOperationException("Role is not assigned.");
        if (OrganizationId is null && assignment.Role.Code == RoleCodes.SystemAdministrator)
            throw new InvalidOperationException("An organization-less account must retain its administrator role.");
        _roles.Remove(assignment);
    }

    public void ChangeStatus(UserStatus status) => Status = IdentityValues.Defined(status);

    public void ChangePassword(PasswordHash hash)
    {
        ArgumentNullException.ThrowIfNull(hash);
        PasswordHash = hash.Encoded;
    }
}
