using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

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
    internal const string Provisioner = "buildpro_provisioner_test";
    internal const string Initializer = "buildpro_role_initializer_test";
    internal const string Neighbor = "buildpro_test_provisioning_neighbor";
    internal const string NeighborOidVariable = "BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID";

    // Keep this independent of the verifier's permission table so the tests can catch a verifier regression.
    private const string ProfileGrants = """
        GRANT SELECT, INSERT ON public.organizations, public.users TO buildpro_provisioner_test;
        GRANT UPDATE (name) ON public.organizations TO buildpro_provisioner_test;
        GRANT UPDATE (password_hash, status) ON public.users TO buildpro_provisioner_test;
        GRANT SELECT, INSERT, DELETE ON public.user_roles TO buildpro_provisioner_test;
        GRANT SELECT ON public.roles, public."__EFMigrationsHistory" TO buildpro_provisioner_test;
        GRANT SELECT (session_id, user_id, revoked_at), UPDATE (revoked_at)
            ON public.authentication_sessions TO buildpro_provisioner_test;

        GRANT SELECT, INSERT ON public.roles TO buildpro_role_initializer_test;
        GRANT SELECT ON public."__EFMigrationsHistory" TO buildpro_role_initializer_test;
        GRANT SELECT (name) ON public.organizations TO buildpro_role_initializer_test;
        GRANT SELECT (user_id, organization_id, email) ON public.users TO buildpro_role_initializer_test;
        GRANT SELECT (user_id, role_id) ON public.user_roles TO buildpro_role_initializer_test;
        """;

    private IsolatedDatabaseTarget? _target;

    internal IsolatedDatabaseTarget Target => _target
        ?? throw new InvalidOperationException("No verified disposable PostgreSQL target is configured.");

    public BuildProDbContext CreateContext(params IInterceptor[] interceptors) => Target.CreateContext(interceptors);
    BuildProDbContext IDbContextFactory<BuildProDbContext>.CreateDbContext() => CreateContext();

    internal BuildProDbContext CreateRestrictedContext(bool initializesRoles)
    {
        var proof = Target.Proof;
        var login = initializesRoles ? Initializer : Provisioner;
        var settings = new NpgsqlConnectionStringBuilder(Target.ConnectionString)
        {
            Username = login,
            Pooling = false,
            Multiplexing = false,
            SearchPath = "public",
            IncludeErrorDetail = false
        };
        settings.Remove("Password");
        using var schema = Target.CreateContext();
        var manifest = new PilotTargetManifest(
            initializesRoles ? PilotTargetPolicy.RoleCatalogPurpose : PilotTargetPolicy.Purpose,
            "disposable-verification", proof.Host, proof.Port, proof.Database, login,
            proof.SystemIdentifier, proof.DatabaseOid, schema.Database.GetMigrations().Last(),
            settings.SslMode.ToString(), [], "disposable provisioning verification",
            DateTimeOffset.UtcNow.AddDays(1), "");
        // The disposable target guard verifies ownership. Each restricted connection separately uses
        // the production pilot identity and privilege interceptor.
        return new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>()
            .UseNpgsql(settings.ConnectionString)
            .AddInterceptors(new PilotDatabaseTarget.ConnectionGuard(manifest, TimeProvider.System))
            .Options);
    }

    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable(ProvisioningPostgresFactAttribute.Variable);
        if (string.IsNullOrWhiteSpace(connection)) return;
        var target = IsolatedDatabaseTarget.FromEnvironment(connection);
        if (!uint.TryParse(Environment.GetEnvironmentVariable(NeighborOidVariable), out var neighborOid)
            || neighborOid == 0 || neighborOid == target.Proof.DatabaseOid || target.Proof.Database == Neighbor)
            throw new InvalidOperationException("Set the verified OID of the disposable neighboring PostgreSQL database.");

        await using (var owner = await target.OpenAsync())
        {
            await using var verifyNeighbor = new NpgsqlCommand("""
                SELECT EXISTS (
                    SELECT FROM pg_catalog.pg_database d
                    WHERE d.oid::bigint = $1 AND d.datname = $2 AND d.datallowconn
                      AND pg_catalog.pg_get_userbyid(d.datdba) = current_user
                );
                """, owner);
            verifyNeighbor.Parameters.Add(new NpgsqlParameter { Value = (long)neighborOid });
            verifyNeighbor.Parameters.Add(new NpgsqlParameter { Value = Neighbor });
            if (await verifyNeighbor.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("The disposable neighboring database identity or owner does not match.");
        }
        await using var db = target.CreateContext();
        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync(ProfileGrants);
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
