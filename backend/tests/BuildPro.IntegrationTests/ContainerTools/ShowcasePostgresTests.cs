using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.ContainerTools;

[Collection("PostgreSQL")]
public sealed class ShowcasePostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Inactive_supplier_without_an_account_leaves_all_users_and_organizations_unchanged()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await SeedOrganizationsAndRolesAsync(db, OrganizationStatus.Inactive);
        var before = await db.Organizations.CountAsync();
        using var accounts = CreateAccounts();

        var error = await Assert.ThrowsAsync<OperatorGuardException>(() => ShowcaseIdentities.EnsureAsync(db, accounts.RootElement));

        Assert.Equal("supplier-organization-inactive", error.Reason);
        Assert.Empty(db.ChangeTracker.Entries<User>());
        Assert.False(db.ChangeTracker.HasChanges());
        await using var read = fixture.CreateContext();
        Assert.False(await read.Users.AnyAsync());
        Assert.Equal(before, await read.Organizations.CountAsync());
    }

    [PostgresFact]
    public async Task Active_and_new_suppliers_allow_creation_and_exact_reuse()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await SeedOrganizationsAndRolesAsync(db, OrganizationStatus.Active);
        using var accounts = CreateAccounts();

        Assert.Equal((6, 0), await ShowcaseIdentities.EnsureAsync(db, accounts.RootElement));
        await db.SaveChangesAsync();

        await using var rerun = fixture.CreateContext();
        Assert.Equal((0, 6), await ShowcaseIdentities.EnsureAsync(rerun, accounts.RootElement));
        Assert.False(rerun.ChangeTracker.HasChanges());
        Assert.Equal(6, await rerun.Users.CountAsync());
    }

    [PostgresFact]
    public async Task Runtime_privilege_query_sees_public_and_direct_grants_across_databases()
    {
        await using var application = await DisposableTestDatabase.CreateAsync(fixture.Target);
        await using var other = await DisposableTestDatabase.CreateAsync(fixture.Target);
        await using var connection = await application.Target.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // Both databases are freshly created by this fixture. Roll back the synthetic role and all grant changes.
        var appName = Quote(application.Target.Proof.Database);
        var otherName = Quote(other.Target.Proof.Database);
        var role = Quote($"buildpro_test_runtime_{Guid.NewGuid():N}");

        await ExecuteAsync($"""
            CREATE ROLE {role} NOLOGIN;
            GRANT {role} TO CURRENT_USER WITH SET TRUE;
            REVOKE ALL ON DATABASE {appName} FROM PUBLIC;
            GRANT CONNECT ON DATABASE {appName} TO {role};
            GRANT USAGE ON SCHEMA public TO {role};
            CREATE TABLE public.users (id int);
            CREATE TABLE public."__EFMigrationsHistory" (id int);
            GRANT SELECT ON public.users TO {role};
            """);
        var defaults = await ReadAsRuntimeAsync();

        await ExecuteAsync($"REVOKE CONNECT, TEMPORARY ON DATABASE {otherName} FROM PUBLIC");
        var isolated = await ReadAsRuntimeAsync();
        Assert.Equal(isolated.OtherDatabaseConnectCount + 1, defaults.OtherDatabaseConnectCount);
        Assert.Equal(isolated.OtherDatabaseTemporaryCount + 1, defaults.OtherDatabaseTemporaryCount);
        Assert.Equal("other-database-connect", RuntimePrivileges.Violation(defaults));
        Assert.False(isolated.TemporaryOnDatabase);
        // Some test clusters keep default PUBLIC grants on their built-in databases.
        // Leave those databases alone and account for their effective privileges.
        var expected = isolated.OtherDatabaseConnectCount > 0 ? "other-database-connect"
            : isolated.OtherDatabaseTemporaryCount > 0 ? "other-database-temporary" : null;
        Assert.Equal(expected, RuntimePrivileges.Violation(isolated));

        await ExecuteAsync($"GRANT CONNECT ON DATABASE {otherName} TO {role}");
        Assert.Equal(isolated with { OtherDatabaseConnectCount = isolated.OtherDatabaseConnectCount + 1 },
            await ReadAsRuntimeAsync());

        await ExecuteAsync($"REVOKE CONNECT ON DATABASE {otherName} FROM {role}");
        await ExecuteAsync($"GRANT TEMPORARY ON DATABASE {otherName} TO {role}");
        Assert.Equal(isolated with { OtherDatabaseTemporaryCount = isolated.OtherDatabaseTemporaryCount + 1 },
            await ReadAsRuntimeAsync());

        await ExecuteAsync($"GRANT TEMPORARY ON DATABASE {appName} TO PUBLIC");
        var targetTemp = await ReadAsRuntimeAsync();
        Assert.True(targetTemp.TemporaryOnDatabase);
        Assert.Equal("database-temporary", RuntimePrivileges.Violation(targetTemp));

        async Task ExecuteAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        async Task<RuntimePrivilegeSnapshot> ReadAsRuntimeAsync()
        {
            await ExecuteAsync($"SET LOCAL ROLE {role}");
            var snapshot = await RuntimePrivileges.ReadAsync(connection);
            await ExecuteAsync("RESET ROLE");
            return snapshot;
        }
    }

    private static string Quote(string identifier) => new NpgsqlCommandBuilder().QuoteIdentifier(identifier);

    private static async Task SeedOrganizationsAndRolesAsync(BuildProDbContext db, OrganizationStatus supplierStatus)
    {
        var clock = TimeProvider.System;
        db.AddRange(
            Organization.Create("Graduation Builders", OrganizationType.ConstructionCompany, OrganizationStatus.Active, clock),
            Organization.Create("Harborview Electrical Supply", OrganizationType.Supplier, supplierStatus, clock),
            Role.Create(RoleCodes.SiteEngineer, "Site Engineer"),
            Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer"),
            Role.Create(RoleCodes.Supplier, "Supplier"));
        await db.SaveChangesAsync();
    }

    private static JsonDocument CreateAccounts()
    {
        string[] keys =
        [
            "siteEngineerLina", "siteEngineerOmar", "procurementOfficerRana",
            "supplierCrestline", "supplierMeridian", "supplierHarborview"
        ];
        var accounts = keys.ToDictionary(key => key, key => new
        {
            email = $"{key.ToLowerInvariant()}@buildpro.test",
            password = $"{Guid.NewGuid():N}{Guid.NewGuid():N}"
        });
        return JsonSerializer.SerializeToDocument(accounts);
    }
}
