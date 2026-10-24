using System.Buffers.Binary;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;

namespace BuildPro.UnitTests.Identity;

public sealed class IdentityTests
{
    private static readonly TimeProvider Clock = new FixedClock();
    private static readonly PasswordHash Hash = new PasswordHashingService().Hash("unit-test-only secret");

    [Fact]
    public void Hashing_uses_approved_IdentityV3_parameters_random_salts_and_verification()
    {
        const string password = "persistence-test-only secret";
        var service = new PasswordHashingService();
        var first = service.Hash(password);
        var second = service.Hash(password);
        var bytes = Convert.FromBase64String(first.Encoded);
        Assert.Equal(1, bytes[0]);
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1)));
        Assert.Equal(220_000u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5)));
        Assert.Equal(16u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(9)));
        Assert.NotEqual(first.Encoded, second.Encoded);
        Assert.DoesNotContain(password, first.Encoded);
        Assert.True(service.Verify(password, first));
        Assert.False(service.Verify("wrong password", first));
        bytes[^1] ^= 1;
        Assert.False(service.Verify(password, PasswordHash.FromEncoded(Convert.ToBase64String(bytes))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plaintext password")]
    [InlineData("AQAAAA==")]
    public void Plaintext_or_malformed_hashes_are_rejected(string value)
        => Assert.ThrowsAny<ArgumentException>(() => PasswordHash.FromEncoded(value));

    [Fact]
    public void Weak_or_old_hash_parameters_are_rejected()
    {
        var bytes = Convert.FromBase64String(Hash.Encoded);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(5), 100_000);
        Assert.Throws<ArgumentException>(() => PasswordHash.FromEncoded(Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void Hash_values_reject_base64_whitespace_that_database_storage_rejects()
        => Assert.Throws<ArgumentException>(() => PasswordHash.FromEncoded(Hash.Encoded.Insert(4, "\n")));

    [Fact]
    public void Business_accounts_have_uuid7_identity_organization_and_UTC_time()
    {
        var organization = Organization.Create("BuildPro buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, Clock);
        var user = User.CreateBusinessUser(organization, "Engineer", "Engineer@example.test", Hash, UserStatus.Active, Clock);
        Assert.Equal(organization.Id, user.OrganizationId);
        Assert.Equal(7, organization.Id.Version);
        Assert.Equal(7, user.Id.Version);
        Assert.Equal(Clock.GetUtcNow().UtcDateTime, user.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, user.CreatedAt.Kind);
        Assert.Throws<ArgumentNullException>(() => User.CreateBusinessUser(null!, "Engineer", "x@example.test", Hash, UserStatus.Active, Clock));
    }

    [Fact]
    public void Multiple_roles_are_supported_but_duplicate_assignments_are_rejected()
    {
        var organization = Organization.Create("Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, Clock);
        var user = User.CreateBusinessUser(organization, "Buyer", "buyer@example.test", Hash, UserStatus.Active, Clock);
        var manager = Role.Create(RoleCodes.Manager, "Manager");
        user.AssignRole(manager, Clock);
        user.AssignRole(Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer"), Clock);
        Assert.Equal(2, user.Roles.Count);
        Assert.All(user.Roles, x => Assert.Equal(Clock.GetUtcNow().UtcDateTime, x.AssignedAt));
        Assert.Throws<InvalidOperationException>(() => user.AssignRole(manager, Clock));
        user.RemoveRole(manager.Id);
        Assert.Single(user.Roles);
    }

    [Fact]
    public void Organization_less_creation_requires_explicit_admin_role_and_cannot_remove_it()
    {
        var manager = Role.Create(RoleCodes.Manager, "Manager");
        Assert.Throws<ArgumentException>(() => User.CreatePlatformAdministrator("Admin", "admin@example.test", Hash,
            UserStatus.Active, manager, Clock));
        var admin = Role.Create(RoleCodes.SystemAdministrator, "System Administrator");
        var user = User.CreatePlatformAdministrator("Admin", "admin@example.test", Hash, UserStatus.Active, admin, Clock);
        Assert.Null(user.OrganizationId);
        Assert.Equal(RoleCodes.SystemAdministrator, Assert.Single(user.Roles).Role.Code);
        Assert.Throws<InvalidOperationException>(() => user.RemoveRole(admin.Id));
    }

    [Fact]
    public void Invalid_required_fields_and_enum_values_are_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => Organization.Create(" ", OrganizationType.Supplier, OrganizationStatus.Active, Clock));
        Assert.Throws<ArgumentOutOfRangeException>(() => Organization.Create("Buyer", (OrganizationType)99, OrganizationStatus.Active, Clock));
        Assert.Throws<ArgumentException>(() => Role.Create("SUPERUSER", "Unsupported"));
        Assert.Throws<ArgumentException>(() => Role.Create(RoleCodes.Manager, new string('a', 101)));
        Assert.Throws<ArgumentException>(() => new PasswordHashingService().Hash(" "));
    }

    [Theory]
    [InlineData("Host=localhost;Database=buildpro_dev")]
    [InlineData("Host=localhost;Database=BUILDPRO_DEV")]
    [InlineData("Host=localhost;Database=postgres")]
    [InlineData("Host=localhost")]
    public void Migration_and_test_guard_rejects_non_test_databases(string connection)
        => Assert.Throws<InvalidOperationException>(() => IsolatedDatabaseGuard.Validate(connection));

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 24, 10, 0, 0, TimeSpan.Zero);
    }
}
