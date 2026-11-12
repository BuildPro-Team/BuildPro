using BuildPro.Application.Projects;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Identity;

namespace BuildPro.UnitTests.Projects;

public sealed class ProjectTests
{
    private static readonly TimeProvider Clock = new FixedClock();
    private static readonly PasswordHash Hash = new PasswordHashingService().Hash("project-unit-fixture-only");

    [Fact]
    public void Create_enrolls_creator_with_uuid7_and_stable_UTC_microsecond_timestamps()
    {
        var (organization, manager) = Buyer();
        var project = Project.Create(organization, manager, "\u3000North Site\t", Clock);
        Assert.Equal(7, project.Id.Version);
        Assert.Equal(organization.Id, project.OrganizationId);
        Assert.Equal("North Site", project.Name);
        Assert.Equal(ProjectStatus.Active, project.Status);
        Assert.Equal(DateTimeKind.Utc, project.CreatedAt.Kind);
        Assert.Equal(0, project.CreatedAt.Ticks % 10);
        var member = Assert.Single(project.Members);
        Assert.Equal(project.Id, member.ProjectId);
        Assert.Equal(manager.Id, member.UserId);
        Assert.Equal(project.CreatedAt, member.JoinedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\u00A0\u3000")]
    [InlineData("A\0B")]
    [InlineData("A\tB")]
    [InlineData("A\nB")]
    [InlineData("\u0001Name")]
    [InlineData("Name\u007F")]
    [InlineData("A\u0085B")]
    [InlineData("Name\u009F")]
    public void Invalid_names_are_rejected(string name)
        => Assert.ThrowsAny<ArgumentException>(() => ProjectName.Normalize(name));

    [Fact]
    public void All_C0_C1_controls_remaining_after_boundary_trim_are_rejected()
    {
        foreach (var code in Enumerable.Range(0, 32).Concat(Enumerable.Range(127, 33)))
            Assert.Throws<ArgumentException>(() => ProjectName.Normalize("A" + (char)code + "B"));
    }

    [Fact]
    public void Malformed_UTF16_and_null_names_are_rejected()
    {
        foreach (var value in new[] { new string((char)0xD800, 1), new string((char)0xDC00, 1), "A" + (char)0xD800 + "B" })
            Assert.Throws<ArgumentException>(() => ProjectName.Normalize(value));
        Assert.Throws<ArgumentNullException>(() => ProjectName.Normalize(null!));
    }

    [Fact]
    public void Scalar_boundaries_trim_set_and_composition_are_exact()
    {
        var boundary = string.Concat(Enumerable.Repeat("😀", 200));
        Assert.Equal(boundary, ProjectName.Normalize(ProjectName.BoundaryWhitespace + boundary + ProjectName.BoundaryWhitespace));
        Assert.Throws<ArgumentException>(() => ProjectName.Normalize(boundary + "a"));
        Assert.Throws<ArgumentException>(() => ProjectName.Normalize(new string('a', 201)));
        foreach (var whitespace in ProjectName.BoundaryWhitespace)
            Assert.Equal("Site", ProjectName.Normalize(whitespace + "Site" + whitespace));
        Assert.Equal("É e\u0301  Site", ProjectName.Normalize("É e\u0301  Site"));
        Assert.Equal("\uFEFFSite\uFEFF", ProjectName.Normalize("\uFEFFSite\uFEFF")); // Not in the approved trim set.
    }

    [Fact]
    public void Complete_is_terminal_but_membership_administration_remains_available()
    {
        var (organization, manager) = Buyer();
        var project = Project.Create(organization, manager, "Site", Clock);
        var created = project.CreatedAt;
        Assert.False(project.Rename(" Site "));
        Assert.True(project.Rename("Renamed"));
        project.Complete();
        Assert.Equal(ProjectStatus.Completed, project.Status);
        Assert.Throws<InvalidOperationException>(() => project.Complete());
        Assert.Throws<InvalidOperationException>(() => project.Rename("Changed"));
        var engineer = UserFor(organization, RoleCodes.SiteEngineer);
        var member = project.AddMember(engineer, Clock);
        Assert.Equal(engineer.Id, project.RemoveMember(engineer.Id).UserId);
        Assert.Equal(project.Id, member.ProjectId);
        Assert.Equal(organization.Id, project.OrganizationId);
        Assert.Equal(created, project.CreatedAt);
        Assert.Equal("Renamed", project.Name);
        project.RemoveMember(manager.Id); // Org Manager authority is not membership count.
        Assert.Empty(project.Members);
    }

    [Fact]
    public void Membership_rejects_duplicates_cross_organization_inactive_and_non_buyer_users()
    {
        var (organization, manager) = Buyer();
        var project = Project.Create(organization, manager, "Site", Clock);
        Assert.Throws<InvalidOperationException>(() => project.AddMember(manager, Clock));
        var (other, _) = Buyer();
        Assert.Throws<InvalidOperationException>(() => project.AddMember(UserFor(other, RoleCodes.SiteEngineer), Clock));
        var inactive = UserFor(organization, RoleCodes.SiteEngineer);
        inactive.ChangeStatus(UserStatus.Inactive);
        Assert.Throws<InvalidOperationException>(() => project.AddMember(inactive, Clock));
        Assert.Throws<InvalidOperationException>(() => project.AddMember(UserFor(organization, RoleCodes.Supplier), Clock));
        Assert.Throws<InvalidOperationException>(() => project.AddMember(UserFor(organization, RoleCodes.SystemAdministrator), Clock));
        var dual = UserFor(organization, RoleCodes.ProcurementOfficer);
        dual.AssignRole(Role.Create(RoleCodes.SystemAdministrator, "Administrator"), Clock);
        project.AddMember(dual, Clock);
        Assert.Throws<InvalidOperationException>(() => project.RemoveMember(Guid.CreateVersion7()));
        Assert.Equal(2, project.Members.Count);
    }

    [Fact]
    public void Creation_rejects_non_construction_inactive_and_non_manager_context()
    {
        var (organization, manager) = Buyer();
        Assert.Throws<InvalidOperationException>(() => Project.Create(organization, UserFor(organization, RoleCodes.SiteEngineer), "Site", Clock));
        var supplier = Organization.Create("Supplier", OrganizationType.Supplier, OrganizationStatus.Active, Clock);
        Assert.Throws<InvalidOperationException>(() => Project.Create(supplier, UserFor(supplier, RoleCodes.Manager), "Site", Clock));
        organization.ChangeStatus(OrganizationStatus.Inactive);
        Assert.Throws<InvalidOperationException>(() => Project.Create(organization, manager, "Site", Clock));
    }

    [Fact]
    public void Revisions_bind_resource_grant_version_and_projection_without_business_columns()
    {
        var project = new ProjectView(Guid.CreateVersion7(), Guid.CreateVersion7(), "Site", "ACTIVE", Clock.GetUtcNow().UtcDateTime);
        var revision = ProjectRevision.ForProject(project, 10);
        Assert.True(ProjectRevision.IsWellFormed(revision));
        Assert.True(ProjectRevision.Matches(revision, revision));
        Assert.False(ProjectRevision.Matches(revision, ProjectRevision.ForProject(project, 11)));
        Assert.False(ProjectRevision.Matches(revision, ProjectRevision.ForProject(project with { ProjectId = Guid.CreateVersion7() }, 10)));
        var member = new ProjectMemberView(project.ProjectId, Guid.CreateVersion7(), project.CreatedAt, "Engineer", [RoleCodes.SiteEngineer]);
        var grant = ProjectRevision.ForMember(member, 10);
        Assert.False(ProjectRevision.Matches(grant, ProjectRevision.ForMember(member, 11)));
        Assert.False(ProjectRevision.Matches(grant, ProjectRevision.ForMember(member with { UserId = Guid.CreateVersion7() }, 10)));
        Assert.False(ProjectRevision.Matches(revision, grant));
        foreach (var invalid in new[] { "", "*", "\"p-v1.bad\"", "p-v1.bad", "unknown." + new string('a', 43) })
            Assert.False(ProjectRevision.IsWellFormed(invalid));
    }

    private static (Organization Organization, User Manager) Buyer()
    {
        var organization = Organization.Create("Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, Clock);
        return (organization, UserFor(organization, RoleCodes.Manager));
    }

    private static User UserFor(Organization organization, string role)
    {
        var user = User.CreateBusinessUser(organization, "Buyer user", Guid.NewGuid().ToString("N") + "@example.test", Hash, UserStatus.Active, Clock);
        user.AssignRole(Role.Create(role, role), Clock);
        return user;
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero).AddTicks(1234567);
    }
}
