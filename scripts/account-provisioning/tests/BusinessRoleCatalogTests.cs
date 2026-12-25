using BuildPro.Domain.Identity;

namespace BuildPro.AccountProvisioning.Tests;

public sealed class BusinessRoleCatalogTests
{
    [Fact]
    public void Returns_only_missing_business_roles()
    {
        var manager = Role.Create(RoleCodes.Manager, "Manager");
        var platformRole = Role.Create(RoleCodes.SystemAdministrator, "System Administrator");
        var missing = BusinessRoleCatalog.Missing([manager, platformRole]);

        Assert.Equal(new[] { RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer, RoleCodes.Supplier }, missing.Select(role => role.Code));
        Assert.Empty(BusinessRoleCatalog.Missing(missing.Select(role => Role.Create(role.Code, role.Name)).Append(manager)));
    }

    [Fact]
    public void Rejects_a_conflicting_role_definition()
    {
        var unexpectedRole = Role.Create(RoleCodes.Supplier, "Unexpected definition");
        Assert.Equal("role-catalog-conflict", Assert.Throws<ProvisioningFailure>(() =>
            BusinessRoleCatalog.Missing([unexpectedRole])).Code);
    }
}
