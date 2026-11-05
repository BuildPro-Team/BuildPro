using BuildPro.Domain.Identity;

namespace BuildPro.Domain.Projects;

public enum ProjectStatus { Active, Completed }

public sealed class Project
{
    private readonly List<ProjectMember> _members = [];

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = null!;
    public ProjectStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyCollection<ProjectMember> Members => _members.AsReadOnly();

    private Project() { }

    public static Project Create(Organization organization, User creator, string name, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(creator);
        if (organization.Type != OrganizationType.ConstructionCompany || organization.Status != OrganizationStatus.Active)
            throw new InvalidOperationException("An active construction organization is required.");
        if (!creator.Roles.Any(x => x.Role.Code == RoleCodes.Manager))
            throw new InvalidOperationException("The creator must be a Manager.");
        var project = new Project
        {
            Id = Guid.CreateVersion7(),
            OrganizationId = organization.Id,
            Name = ProjectName.Normalize(name),
            Status = ProjectStatus.Active,
            CreatedAt = ProjectMember.UtcNow(clock)
        };
        project.AddMember(creator, clock);
        return project;
    }

    public bool Rename(string name)
    {
        RequireActive();
        var normalized = ProjectName.Normalize(name);
        if (string.Equals(Name, normalized, StringComparison.Ordinal)) return false;
        Name = normalized;
        return true;
    }

    public void Complete()
    {
        RequireActive();
        Status = ProjectStatus.Completed;
    }

    // Persistence must load the membership collection and current User roles.
    // Completion freezes business details, never access administration.
    public ProjectMember AddMember(User user, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.OrganizationId != OrganizationId || user.Status != UserStatus.Active
            || !user.Roles.Any(x => IsBuyerRole(x.Role.Code)))
            throw new InvalidOperationException("An active same-organization buyer is required.");
        if (_members.Any(x => x.UserId == user.Id))
            throw new InvalidOperationException("Project membership already exists.");
        var member = ProjectMember.Join(Id, user.Id, clock);
        _members.Add(member);
        return member;
    }

    public ProjectMember RemoveMember(Guid userId)
    {
        var member = _members.SingleOrDefault(x => x.UserId == userId)
            ?? throw new InvalidOperationException("Project membership does not exist.");
        _members.Remove(member);
        return member;
    }

    public static bool IsBuyerRole(string code) =>
        code is RoleCodes.Manager or RoleCodes.SiteEngineer or RoleCodes.ProcurementOfficer;

    private void RequireActive()
    {
        if (Status != ProjectStatus.Active)
            throw new InvalidOperationException("Completed Project business details are read-only.");
    }
}
