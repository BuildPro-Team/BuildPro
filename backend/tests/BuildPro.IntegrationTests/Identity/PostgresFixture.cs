using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.Identity;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BUILDPRO_TEST_CONNECTION_STRING")))
            Skip = "Set BUILDPRO_TEST_CONNECTION_STRING to an isolated PostgreSQL 18 buildpro_test_* database.";
    }
}

public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BUILDPRO_TEST_CONNECTION_STRING")))
            Skip = "Set BUILDPRO_TEST_CONNECTION_STRING to an isolated PostgreSQL 18 buildpro_test_* database.";
    }
}

public sealed class PostgresFixture : IAsyncLifetime
{
    public string ConnectionString { get; private set; } = "";
    public static readonly TimeProvider Clock = TimeProvider.System;
    public static readonly PasswordHash Hash = new PasswordHashingService().Hash("integration-test-only secret");

    public BuildProDbContext CreateContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
        .UseNpgsql(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        ConnectionString = Environment.GetEnvironmentVariable("BUILDPRO_TEST_CONNECTION_STRING") ?? "";
        if (string.IsNullOrWhiteSpace(ConnectionString)) return;
        IsolatedDatabaseGuard.Validate(ConnectionString);
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var version = new NpgsqlCommand("SHOW server_version_num", connection);
        var number = int.Parse((string)(await version.ExecuteScalarAsync())!);
        Assert.InRange(number, 180000, 189999);
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        await db.Database.MigrateAsync(); // Reapplication must be harmless.
    }

    public async Task ResetAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) return;
        IsolatedDatabaseGuard.Validate(ConnectionString);
        await using var db = CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE notification_links, notifications, messages, conversation_participants, conversations, delivery_discrepancies, delivery_items, deliveries, purchase_order_items, purchase_orders, quotation_items, quotations, rfq_item_sources, rfq_suppliers, rfq_items, rfqs, material_request_decisions, material_request_items, material_requests, task_material_requirements, tasks, supplier_materials, suppliers, project_members, projects, materials, material_categories, authentication_sessions, user_roles, users, roles, organizations");
    }

    // Migration tests for earlier modules discard only the synthetic notifications
    // their setup produced so they can exercise the predecessor's own rollback guard.
    internal async Task ClearNotificationsAsync()
    {
        IsolatedDatabaseGuard.Validate(ConnectionString);
        await using var db = CreateContext();
        await db.Database.ExecuteSqlRawAsync("TRUNCATE notification_links, notifications");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public async Task<(Organization Organization, User User, Role Role)> SeedAsync(bool administrator = false)
    {
        var organization = Organization.Create("Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, Clock);
        var role = Role.Create(administrator ? RoleCodes.SystemAdministrator : RoleCodes.Manager, "Test role");
        var user = User.CreateBusinessUser(organization, "Test user", "buyer@example.test", Hash, UserStatus.Active, Clock);
        user.AssignRole(role, Clock);
        await using var db = CreateContext();
        db.AddRange(organization, role, user);
        await db.SaveChangesAsync();
        return (organization, user, role);
    }
}
