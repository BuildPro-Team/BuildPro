namespace BuildPro.Domain.Identity;

public sealed class Organization
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public OrganizationType Type { get; private set; }
    public OrganizationStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Organization() { }

    public static Organization Create(string name, OrganizationType type, OrganizationStatus status, TimeProvider clock)
        => new()
        {
            Id = Guid.CreateVersion7(),
            Name = IdentityValues.Required(name, 200, nameof(name)),
            Type = IdentityValues.Defined(type),
            Status = IdentityValues.Defined(status),
            CreatedAt = IdentityValues.UtcNow(clock)
        };

    public void ChangeStatus(OrganizationStatus status) => Status = IdentityValues.Defined(status);
}
