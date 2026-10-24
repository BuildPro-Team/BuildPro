namespace BuildPro.Domain.Identity;

public sealed class UserRole
{
    public Guid UserId { get; private set; }
    public Guid RoleId { get; private set; }
    public DateTime AssignedAt { get; private set; }
    public Role Role { get; private set; } = null!;

    private UserRole() { }

    internal UserRole(Guid userId, Role role, TimeProvider clock)
    {
        UserId = userId;
        RoleId = role.Id;
        Role = role;
        AssignedAt = IdentityValues.UtcNow(clock);
    }
}
