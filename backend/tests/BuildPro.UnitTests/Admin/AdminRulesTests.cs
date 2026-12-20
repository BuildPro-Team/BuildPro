using BuildPro.Application.Admin;
using BuildPro.Domain.Identity;

namespace BuildPro.UnitTests.Admin;

public sealed class AdminRulesTests
{
    [Theory]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.Manager, true)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.Supplier, false)]
    [InlineData(OrganizationType.Supplier, RoleCodes.Supplier, true)]
    [InlineData(OrganizationType.Supplier, RoleCodes.ProcurementOfficer, false)]
    [InlineData(OrganizationType.Supplier, RoleCodes.SystemAdministrator, false)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.SystemAdministrator, false)]
    public void Roles_are_limited_to_the_target_organization_type(OrganizationType type, string role, bool allowed) =>
        Assert.Equal(allowed, AdminRoleRules.IsEligible(type, [role]));

    [Fact]
    public void User_revision_covers_the_full_projection_and_row_version()
    {
        var organization = new AdminOrganizationReference(Guid.NewGuid(), "Synthetic tenant", "CONSTRUCTION_COMPANY", "ACTIVE");
        var user = new AdminUser(Guid.NewGuid(), "Synthetic user", "user@example.test", organization, [RoleCodes.Manager], "ACTIVE", DateTime.UnixEpoch);
        var revision = AdminRevision.ForUser(user, 1);
        Assert.True(AdminRevision.Matches(revision, AdminRevision.ForUser(user with { Roles = [RoleCodes.Manager] }, 1)));
        Assert.False(AdminRevision.Matches(revision, AdminRevision.ForUser(user, 2)));
        Assert.False(AdminRevision.Matches(revision, AdminRevision.ForUser(user with { UserId = Guid.NewGuid() }, 1)));
        Assert.False(AdminRevision.Matches(revision, AdminRevision.ForUser(user with { Roles = [RoleCodes.SiteEngineer] }, 1)));
        Assert.False(AdminRevision.Matches(revision, AdminRevision.ForUser(user with { Organization = organization with { Status = "INACTIVE" } }, 1)));
        Assert.False(AdminRevision.IsWellFormed(revision, AdminRevision.OrganizationPrefix));
    }

    [Fact]
    public void Organization_detail_and_summary_tags_are_distinct_and_both_follow_related_changes()
    {
        var organization = new AdminOrganization(Guid.NewGuid(), "Synthetic tenant", "CONSTRUCTION_COMPANY", "ACTIVE", DateTime.UnixEpoch, 1, 1);
        var member = new AdminMember(Guid.NewGuid(), "Synthetic user", "user@example.test", [RoleCodes.Manager], "ACTIVE");
        var detail = new AdminOrganizationDetail(organization, [member], new Dictionary<string, long> { [RoleCodes.Manager] = 1 });
        var revision = AdminRevision.ForOrganizationDetail(detail, 1);
        var summaryRevision = AdminRevision.ForOrganizationSummary(revision);

        Assert.NotEqual(revision, summaryRevision);
        Assert.True(AdminRevision.IsWellFormed(summaryRevision, AdminRevision.OrganizationPrefix));
        var changedMember = AdminRevision.ForOrganizationDetail(detail with { Members = [member with { Email = "updated@example.test" }] }, 1);
        var changedCounts = AdminRevision.ForOrganizationDetail(detail with { RoleAssignments = new Dictionary<string, long> { [RoleCodes.Manager] = 2 } }, 1);
        Assert.NotEqual(revision, changedMember);
        Assert.NotEqual(revision, changedCounts);
        Assert.NotEqual(summaryRevision, AdminRevision.ForOrganizationSummary(changedMember));
        Assert.NotEqual(summaryRevision, AdminRevision.ForOrganizationSummary(changedCounts));
    }
}
