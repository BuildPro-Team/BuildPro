using BuildPro.Domain.Identity;

namespace BuildPro.UnitTests.ContainerTools;

public sealed class RuntimePrivilegeTests
{
    private static readonly RuntimePrivilegeSnapshot LeastPrivileged = new(
        ElevatedRole: false, CreateOnDatabase: false, TemporaryOnDatabase: false,
        OtherDatabaseConnectCount: 0, OtherDatabaseTemporaryCount: 0, CreateOnPublicSchema: false,
        MigrationHistoryInsert: false, MigrationHistoryUpdate: false, MigrationHistoryDelete: false,
        MigrationHistoryTruncate: false, ReadsUsers: true);

    [Fact]
    public void LeastPrivilegedRuntimeLoginPasses() => Assert.Null(RuntimePrivileges.Violation(LeastPrivileged));

    public static TheoryData<RuntimePrivilegeSnapshot, string> Excessive() => new()
    {
        { LeastPrivileged with { ElevatedRole = true }, "elevated-role" },
        { LeastPrivileged with { CreateOnDatabase = true }, "database-create" },
        { LeastPrivileged with { TemporaryOnDatabase = true }, "database-temporary" },
        { LeastPrivileged with { OtherDatabaseConnectCount = 1 }, "other-database-connect" },
        { LeastPrivileged with { OtherDatabaseTemporaryCount = 1 }, "other-database-temporary" },
        { LeastPrivileged with { CreateOnPublicSchema = true }, "schema-create" },
        { LeastPrivileged with { MigrationHistoryInsert = true }, "migration-history-insert" },
        { LeastPrivileged with { MigrationHistoryUpdate = true }, "migration-history-update" },
        { LeastPrivileged with { MigrationHistoryDelete = true }, "migration-history-delete" },
        { LeastPrivileged with { MigrationHistoryTruncate = true }, "migration-history-truncate" },
        { LeastPrivileged with { ReadsUsers = false }, "missing-application-read" },
    };

    [Theory, MemberData(nameof(Excessive))]
    public void ExcessiveOrMissingPrivilegeIsRejected(RuntimePrivilegeSnapshot snapshot, string expected) =>
        Assert.Equal(expected, RuntimePrivileges.Violation(snapshot));

    [Theory]
    [InlineData("INSERT"), InlineData("UPDATE"), InlineData("DELETE"), InlineData("TRUNCATE")]
    public void QueryChecksEveryMigrationHistoryWritePrivilege(string privilege) =>
        Assert.Contains($"has_table_privilege('public.\"__EFMigrationsHistory\"', '{privilege}')", RuntimePrivileges.Query);
}

public sealed class ShowcaseIdentityReuseTests
{
    private static readonly Guid Buyer = Guid.NewGuid();

    private static ExistingAccount Valid() => new(Buyer, OrganizationType.ConstructionCompany, OrganizationStatus.Active,
        UserStatus.Active, [RoleCodes.SiteEngineer], CredentialMatches: true);

    private static string? Problem(ExistingAccount account) =>
        ShowcaseIdentities.ReuseProblem(account, Buyer, OrganizationType.ConstructionCompany, RoleCodes.SiteEngineer);

    [Fact]
    public void ExactActiveMatchWithValidCredentialIsReused() => Assert.Null(Problem(Valid()));

    [Fact]
    public void AccountInAnotherOrganizationIsRejected() =>
        Assert.Equal("account-organization", Problem(Valid() with { OrganizationId = Guid.NewGuid() }));

    [Fact]
    public void PlatformAccountWithoutOrganizationIsRejected() =>
        Assert.Equal("account-organization", Problem(Valid() with { OrganizationId = null, OrganizationType = null }));

    [Fact]
    public void WrongOrganizationTypeIsRejected() =>
        Assert.Equal("account-organization-type", Problem(Valid() with { OrganizationType = OrganizationType.Supplier }));

    [Fact]
    public void InactiveOrganizationIsRejected() =>
        Assert.Equal("account-organization-inactive", Problem(Valid() with { OrganizationStatus = OrganizationStatus.Inactive }));

    [Theory, InlineData(UserStatus.Inactive), InlineData(UserStatus.Suspended)]
    public void NonActiveAccountIsRejected(UserStatus status) =>
        Assert.Equal("account-inactive", Problem(Valid() with { Status = status }));

    [Fact]
    public void DifferentRoleIsRejected() =>
        Assert.Equal("account-role", Problem(Valid() with { RoleCodes = [RoleCodes.Manager] }));

    [Fact]
    public void AdditionalRoleIsRejected() =>
        Assert.Equal("account-role", Problem(Valid() with { RoleCodes = [RoleCodes.SiteEngineer, RoleCodes.Manager] }));

    [Fact]
    public void StaleCredentialIsRejectedInsteadOfRehashed() =>
        Assert.Equal("account-credential", Problem(Valid() with { CredentialMatches = false }));
}

public sealed class ShowcaseFixtureValidationTests
{
    private static readonly string Password = new('p', 43);

    [Fact]
    public void ValidEntryPasses() =>
        Assert.Null(ShowcaseIdentities.FixtureProblem("lina.haddad@buildpro.test", Password, new HashSet<string>()));

    [Theory]
    [InlineData(null), InlineData("lina@example.com"), InlineData("lina@buildpro.test.example")]
    public void NonTestDomainEmailIsRejected(string? email) =>
        Assert.Equal("fixture-email", ShowcaseIdentities.FixtureProblem(email, Password, new HashSet<string>()));

    [Fact]
    public void DuplicateEmailIsRejectedCaseInsensitively()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "lina.haddad@buildpro.test" };
        Assert.Equal("fixture-duplicate-email", ShowcaseIdentities.FixtureProblem("Lina.Haddad@buildpro.test", Password, seen));
    }

    [Theory]
    [InlineData(null), InlineData("short")]
    public void WeakPasswordIsRejected(string? password) =>
        Assert.Equal("fixture-password", ShowcaseIdentities.FixtureProblem("lina.haddad@buildpro.test", password, new HashSet<string>()));
}
