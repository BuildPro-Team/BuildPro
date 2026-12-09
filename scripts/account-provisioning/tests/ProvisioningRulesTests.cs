using BuildPro.Domain.Identity;

namespace BuildPro.AccountProvisioning.Tests;

public sealed class ProvisioningRulesTests
{
    [Theory]
    [InlineData("manager", new[] { RoleCodes.Manager })]
    [InlineData("manager, procurement-officer,site-engineer",
        new[] { RoleCodes.Manager, RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer })]
    [InlineData("SITE_ENGINEER", new[] { RoleCodes.SiteEngineer })]
    [InlineData("supplier", new[] { RoleCodes.Supplier })]
    public void Parses_supported_business_roles(string value, string[] expected) =>
        Assert.Equal(expected, ProvisioningRules.ParseRoles(value));

    [Theory]
    [InlineData("", "empty-role")]
    [InlineData("manager,", "empty-role")]
    [InlineData(" , ", "empty-role")]
    [InlineData("manager,manager", "duplicate-role")]
    [InlineData("manager,MANAGER", "duplicate-role")]
    [InlineData("owner", "unknown-role")]
    [InlineData("system-administrator", "administrator-not-provisionable")]
    [InlineData("manager,SYSTEM_ADMINISTRATOR", "administrator-not-provisionable")]
    [InlineData("admin", "administrator-not-provisionable")]
    public void Rejects_empty_duplicate_unknown_and_administrator_roles(string value, string code) =>
        Assert.Equal(code, Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.ParseRoles(value)).Code);

    [Theory]
    [InlineData(OrganizationType.ConstructionCompany, new[] { RoleCodes.Manager })]
    [InlineData(OrganizationType.ConstructionCompany, new[] { RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer })]
    [InlineData(OrganizationType.Supplier, new[] { RoleCodes.Supplier })]
    public void Accepts_roles_matching_the_organization_type(OrganizationType type, string[] roles) =>
        ProvisioningRules.EnsureCompatible(type, roles);

    [Theory]
    [InlineData(OrganizationType.ConstructionCompany, new[] { RoleCodes.Supplier }, "role-organization-mismatch")]
    [InlineData(OrganizationType.ConstructionCompany, new[] { RoleCodes.Manager, RoleCodes.Supplier }, "role-organization-mismatch")]
    [InlineData(OrganizationType.Supplier, new[] { RoleCodes.Manager }, "role-organization-mismatch")]
    [InlineData(OrganizationType.Supplier, new[] { RoleCodes.Supplier, RoleCodes.SiteEngineer }, "role-organization-mismatch")]
    [InlineData(OrganizationType.Supplier, new string[0], "empty-role")]
    [InlineData(OrganizationType.ConstructionCompany, new[] { RoleCodes.SystemAdministrator }, "administrator-not-provisionable")]
    public void Rejects_cross_type_empty_and_administrator_assignments(OrganizationType type, string[] roles, string code) =>
        Assert.Equal(code, Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.EnsureCompatible(type, roles)).Code);

    [Fact]
    public void Organization_type_must_be_explicit()
    {
        Assert.Equal(OrganizationType.ConstructionCompany, ProvisioningRules.ParseOrganizationType("construction"));
        Assert.Equal(OrganizationType.Supplier, ProvisioningRules.ParseOrganizationType("supplier"));
        Assert.Equal("invalid-organization-type",
            Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.ParseOrganizationType("Supplier")).Code);
    }

    [Fact]
    public void Email_is_screened_but_not_canonicalized_in_the_CLR()
    {
        // PostgreSQL lower/btrim is the only canonicalization; the value reaches the domain unchanged.
        Assert.Equal("Alice.Engineer@Pilot.Example", ProvisioningRules.RequiredEmail("Alice.Engineer@Pilot.Example"));
    }

    [Theory]
    [InlineData("no-at-sign.example")]
    [InlineData("two@@pilot.example")]
    [InlineData("a@b@pilot.example")]
    [InlineData("@pilot.example")]
    [InlineData("alice@")]
    [InlineData("alice@localhost")]
    [InlineData("alice smith@pilot.example")]
    [InlineData(" alice@pilot.example")]
    public void Rejects_malformed_email(string email) =>
        Assert.Equal("invalid-email", Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredEmail(email)).Code);

    [Fact]
    public void Rejects_demo_email_domain() =>
        Assert.Equal("demo-email", Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredEmail("manager@BuildPro.test")).Code);

    [Fact]
    public void Names_are_trimmed_bounded_and_control_free()
    {
        Assert.Equal("Acme Builders", ProvisioningRules.RequiredName("  Acme Builders ", "--name"));
        Assert.Equal("شركة البناء", ProvisioningRules.RequiredName("شركة البناء", "--name"));
        Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredName("   ", "--name"));
        Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredName(new string('x', 201), "--name"));
        Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredName("Acme\u0007", "--name"));
        Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredName("Acme‮Builders", "--name"));
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("not-a-uuid")]
    [InlineData("{0198c1b2-7a00-7000-8000-000000000001}")]
    public void Identifiers_must_be_canonical_non_empty_uuids(string value) =>
        Assert.Equal("invalid-id", Assert.Throws<ProvisioningFailure>(() => ProvisioningRules.RequiredId(value, "--user-id")).Code);
}

public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData("Correct-Horse-Battery-Staple-42")]
    [InlineData("river lantern orchard 7 basalt")]
    [InlineData("manager reads the river at dusk")]
    [InlineData("engineer-river-lantern-77")]
    [InlineData("كلمة-مرور-طويلة-وآمنة-2027")]
    public void Accepts_long_varied_passphrases(string password) =>
        Assert.Null(PasswordPolicy.Problem(password, "alice.engineer@pilot.example", "Alice Engineer"));

    [Theory]
    [InlineData("Short-1x!")]
    [InlineData(" leading-space-passphrase-9")]
    [InlineData("trailing-space-passphrase-9 ")]
    [InlineData("tab\tinside-passphrase-99")]
    [InlineData("buildprobuildpro")]
    [InlineData("PasswordPassword")]
    [InlineData("alice.engineer@pilot.example")]
    public void Rejects_weak_or_identifying_passwords(string password) =>
        Assert.NotNull(PasswordPolicy.Problem(password, "alice.engineer@pilot.example", "Alice Engineer"));

    [Fact]
    public void Rejects_overlong_passwords() =>
        Assert.NotNull(PasswordPolicy.Problem(string.Concat(Enumerable.Repeat("Abc-123-xyz!", 12)), null, null));

    [Fact]
    public void Problems_never_echo_the_password()
    {
        const string password = "PasswordPassword";
        Assert.DoesNotContain(password, PasswordPolicy.Problem(password, null, null)!, StringComparison.Ordinal);
    }
}
