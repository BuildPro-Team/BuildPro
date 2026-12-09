using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildPro.AccountProvisioning.Tests.Integration;

/// <summary>
/// Opt-in only. Runs solely against a disposable buildpro_test_* PostgreSQL 18 database proven by the existing
/// <see cref="IsolatedDatabaseTarget"/> guard (Linux proof file, owner, OID and system identifier). This fixture
/// MIGRATES AND TRUNCATES that database, so it must never point at a pilot, demo, development or shared database.
/// </summary>
public sealed class ProvisioningPostgresFactAttribute : FactAttribute
{
    public const string Variable = "BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING";

    public ProvisioningPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} and BUILDPRO_DISPOSABLE_POSTGRES_PROOF for a separately authorized disposable PostgreSQL 18 database.";
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProvisioningPostgresCollection : ICollectionFixture<ProvisioningPostgresFixture>
{
    public const string Name = "ProvisioningPostgreSQL";
}

public sealed class ProvisioningPostgresFixture : IAsyncLifetime, IDbContextFactory<BuildProDbContext>
{
    private IsolatedDatabaseTarget? _target;

    internal IsolatedDatabaseTarget Target => _target
        ?? throw new InvalidOperationException("No verified disposable PostgreSQL target is configured.");

    public BuildProDbContext CreateContext(params IInterceptor[] interceptors) => Target.CreateContext(interceptors);
    BuildProDbContext IDbContextFactory<BuildProDbContext>.CreateDbContext() => CreateContext();

    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable(ProvisioningPostgresFactAttribute.Variable);
        if (string.IsNullOrWhiteSpace(connection)) return;
        var target = IsolatedDatabaseTarget.FromEnvironment(connection);
        await using var db = target.CreateContext();
        await db.Database.MigrateAsync();
        _target = target;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Empties the disposable database and seeds the five role-catalog rows the tool expects to exist.</summary>
    public async Task ResetAsync()
    {
        await using var db = CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE notification_links, notifications, messages, conversation_participants, conversations, delivery_discrepancies, delivery_items, deliveries, purchase_order_items, purchase_orders, quotation_items, quotations, rfq_item_sources, rfq_suppliers, rfq_items, rfqs, material_request_decisions, material_request_items, material_requests, task_material_requirements, tasks, supplier_materials, suppliers, project_members, projects, materials, material_categories, authentication_sessions, user_roles, users, roles, organizations");
        db.Roles.AddRange(
            Role.Create(RoleCodes.Manager, "Manager"),
            Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer"),
            Role.Create(RoleCodes.SiteEngineer, "Site Engineer"),
            Role.Create(RoleCodes.Supplier, "Supplier"),
            Role.Create(RoleCodes.SystemAdministrator, "System Administrator"));
        await db.SaveChangesAsync();
    }
}
