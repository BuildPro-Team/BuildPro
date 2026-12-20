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
    public void Revisions_are_specific_to_the_target_record_and_reviewed_role_set()
    {
        var user = Guid.NewGuid();
        var organization = Guid.NewGuid();
        var revision = AdminRevision.ForUser(user, 1, organization, "ACTIVE", [RoleCodes.Manager, RoleCodes.SiteEngineer]);
        Assert.True(AdminRevision.Matches(revision, AdminRevision.ForUser(user, 1, organization, "ACTIVE", [RoleCodes.SiteEngineer, RoleCodes.Manager])));
        Assert.False(AdminRevision.Matches(revision, AdminRevision.ForUser(Guid.NewGuid(), 1, organization, "ACTIVE", [RoleCodes.Manager, RoleCodes.SiteEngineer])));
        Assert.False(AdminRevision.Matches(revision, AdminRevision.ForUser(user, 1, organization, "ACTIVE", [RoleCodes.Manager])));
        Assert.False(AdminRevision.IsWellFormed(revision, AdminRevision.OrganizationPrefix));
    }
}
