using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.MaterialRequests;

// Upgrade path: databases that already hold data from an earlier schema are migrated forward on
// their own disposable buildpro_test_*_upgrade* databases (created and dropped here; same guard).
[Collection("PostgreSQL")]
public sealed class MaterialRequestMigrationUpgradeTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private const string PriorSchema = "20261027182341_AddProjectManagement";
    private const string MaterialRequestsSchema = "20261119064048_AddMaterialRequests";
    private const string QuantityCorrection = "20261119133243_CorrectMaterialRequestQuantityScale";
    private const string SupplierSchema = "20261119140000_AddSupplierCatalog";
    private static readonly string[] PreservedTables =
        ["organizations", "roles", "users", "user_roles", "projects", "project_members", "material_categories", "materials"];

    private static BuildProDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connectionString).Options);

    private static async Task ExecuteAsync(string connectionString, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string?> ScalarAsync(string connectionString, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        return (await command.ExecuteScalarAsync())?.ToString();
    }

    private async Task<T> WithDatabaseAsync<T>(string suffix, Func<string, Task<T>> body)
    {
        var builder = IsolatedDatabaseGuard.Validate(fixture.ConnectionString);
        var name = $"{builder.Database}_upgrade_{suffix}";
        builder.Database = name;
        var connectionString = builder.ConnectionString;
        IsolatedDatabaseGuard.Validate(connectionString);
        // Identifier is composed from the guarded fixture name and a constant suffix only.
        await ExecuteAsync(fixture.ConnectionString, $"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
        await ExecuteAsync(fixture.ConnectionString, $"CREATE DATABASE \"{name}\"");
        try { return await body(connectionString); }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(fixture.ConnectionString, $"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
        }
    }

    private static async Task<(Project Project, User Engineer, Material Material)> SeedPriorDataAsync(string connectionString)
    {
        var clock = TimeProvider.System;
        var organization = Organization.Create("Upgrade Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, clock);
        var managerRole = Role.Create(RoleCodes.Manager, "Manager");
        var engineerRole = Role.Create(RoleCodes.SiteEngineer, "Site Engineer");
        var manager = User.CreateBusinessUser(organization, "Upgrade Manager", "upgrade-manager@example.test", PostgresFixture.Hash, UserStatus.Active, clock);
        var engineer = User.CreateBusinessUser(organization, "Upgrade Engineer", "upgrade-engineer@example.test", PostgresFixture.Hash, UserStatus.Active, clock);
        manager.AssignRole(managerRole, clock);
        engineer.AssignRole(engineerRole, clock);
        var project = Project.Create(organization, manager, "Pre-upgrade tower", clock);
        project.AddMember(engineer, clock);
        var category = MaterialCategory.Create("Pre-upgrade structural");
        var material = Material.Create(category.Id, "Pre-upgrade cement", "bag", "Type I");
        await using var db = Context(connectionString);
        db.AddRange(organization, managerRole, engineerRole, manager, engineer, project, category, material);
        await db.SaveChangesAsync();
        return (project, engineer, material);
    }

    /// <summary>Row count plus an order-independent digest of the columns present before the upgrade.</summary>
    private static async Task<Dictionary<string, string>> FingerprintAsync(
        string connectionString, IEnumerable<string>? tables = null)
    {
        var result = new Dictionary<string, string>();
        foreach (var table in tables ?? PreservedTables)
        {
            var row = table == "material_requests" ? "(to_jsonb(t) - 'task_id')::text" : "t::text";
            result[table] = (await ScalarAsync(connectionString,
                $"SELECT count(*)::text || ':' || coalesce(md5(string_agg({row}, '|' ORDER BY {row})), '') FROM {table} t"))!;
        }
        return result;
    }

    private static async Task<string?> QuantityConstraintAsync(string connectionString) =>
        await ScalarAsync(connectionString,
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_material_request_items_quantity'");

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Combined_upgrade_preserves_either_populated_feature_history(bool supplierFirst) =>
        WithDatabaseAsync(supplierFirst ? "combined_supplier" : "combined_request", async connectionString =>
        {
            await using var db = Context(connectionString);
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(supplierFirst ? PriorSchema : QuantityCorrection);
            if (supplierFirst)
            {
                // Only the original Supplier delta, which was authored from the Project baseline.
                await ExecuteAsync(connectionString, migrator.GenerateScript(QuantityCorrection, SupplierSchema));
            }
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            if (supplierFirst)
            {
                Assert.Contains(SupplierSchema, applied);
                Assert.DoesNotContain(MaterialRequestsSchema, applied);
                Assert.DoesNotContain(QuantityCorrection, applied);
            }
            else
            {
                Assert.Contains(QuantityCorrection, applied);
                Assert.DoesNotContain(SupplierSchema, applied);
            }

            var (project, engineer, material) = await SeedPriorDataAsync(connectionString);
            if (supplierFirst)
            {
                var organization = Organization.Create("Existing supplier", OrganizationType.Supplier,
                    OrganizationStatus.Active, TimeProvider.System);
                var supplier = Supplier.Create(organization.Id, "Preserved supplier");
                var listing = SupplierMaterial.Create(supplier.Id, material.Id, "Existing SKU",
                    SupplierAvailabilityStatus.Unavailable, "Preserved listing");
                db.AddRange(organization, supplier, listing);
            }
            else
            {
                var requestId = Guid.CreateVersion7();
                await ExecuteAsync(connectionString,
                    "INSERT INTO material_requests (material_request_id, project_id, requested_by_user_id, status, created_at) VALUES ($1, $2, $3, 'PENDING_APPROVAL', now())",
                    requestId, project.Id, engineer.Id);
                await ExecuteAsync(connectionString,
                    "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit, specification) VALUES ($1, $2, $3, 12.500, 'bag', 'Preserved request line')",
                    Guid.CreateVersion7(), requestId, material.Id);
            }
            await db.SaveChangesAsync();
            string[] featureTables = supplierFirst
                ? ["suppliers", "supplier_materials"]
                : ["material_requests", "material_request_items"];
            var tables = PreservedTables.Concat(featureTables).ToArray();
            var before = await FingerprintAsync(connectionString, tables);
            Assert.All(before.Values, value => Assert.False(value.StartsWith("0:", StringComparison.Ordinal)));

            await db.Database.MigrateAsync();
            Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Contains("scale(requested_quantity) <= 3", await QuantityConstraintAsync(connectionString));
            if (!supplierFirst)
                Assert.Equal("1", await ScalarAsync(connectionString, "SELECT count(*) FROM material_requests WHERE task_id IS NULL"));

            await ExecuteAsync(connectionString, migrator.GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent));
            await db.Database.MigrateAsync();
            Assert.Equal(before, await FingerprintAsync(connectionString, tables));
            return true;
        });

    [PostgresFact]
    public Task Upgrade_from_the_prior_schema_preserves_existing_data_and_creates_the_material_request_schema() =>
        WithDatabaseAsync("prior", async connectionString =>
        {
            await using (var db = Context(connectionString))
                await db.GetService<IMigrator>().MigrateAsync(PriorSchema);
            var (project, engineer, material) = await SeedPriorDataAsync(connectionString);
            var before = await FingerprintAsync(connectionString);
            Assert.All(before.Values, x => Assert.False(x.StartsWith("0:", StringComparison.Ordinal)));

            await using (var db = Context(connectionString))
            {
                await db.Database.MigrateAsync();
                Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.False(db.Database.HasPendingModelChanges());
                await db.Database.MigrateAsync();                               // reapplying is a no-op
            }
            Assert.Equal(before, await FingerprintAsync(connectionString));     // no existing row lost or changed

            var constraints = (await ScalarAsync(connectionString,
                "SELECT string_agg(conname, ',' ORDER BY conname) FROM pg_constraint WHERE contype IN ('p', 'f', 'c', 'u') " +
                "AND conrelid IN ('material_requests'::regclass, 'material_request_items'::regclass)"))!;   // PG18 also lists NOT NULL ('n')
            Assert.Equal(string.Join(',', new[]
            {
                "ck_material_request_items_id", "ck_material_request_items_quantity", "ck_material_request_items_specification", "ck_material_request_items_unit",
                "ck_material_requests_id", "ck_material_requests_status", "fk_material_request_items_material_requests", "fk_material_request_items_materials",
                "fk_material_requests_projects", "fk_material_requests_tasks_same_project", "fk_material_requests_users", "pk_material_request_items", "pk_material_requests"
            }.Order(StringComparer.Ordinal)), constraints);
            Assert.Contains("scale(requested_quantity) <= 3", await QuantityConstraintAsync(connectionString));
            Assert.Equal("1", await ScalarAsync(connectionString,
                "SELECT count(*) FROM pg_indexes WHERE indexname = 'ux_material_request_items_request_material' AND indexdef LIKE 'CREATE UNIQUE INDEX%'"));

            // The new schema works against pre-existing rows, and RESTRICT foreign keys protect them.
            var requestId = Guid.CreateVersion7();
            await ExecuteAsync(connectionString,
                "INSERT INTO material_requests (material_request_id, project_id, requested_by_user_id, status, required_date, created_at) VALUES ($1, $2, $3, 'DRAFT', NULL, now())",
                requestId, project.Id, engineer.Id);
            await ExecuteAsync(connectionString,
                "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit) VALUES ($1, $2, $3, 1.234, 'bag')",
                Guid.CreateVersion7(), requestId, material.Id);
            var tooPrecise = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connectionString,
                "UPDATE material_request_items SET requested_quantity = 1.0000 WHERE material_request_id = $1", requestId));
            Assert.Equal("ck_material_request_items_quantity", tooPrecise.ConstraintName);
            var restrict = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connectionString, "DELETE FROM materials WHERE material_id = $1", material.Id));
            Assert.Equal(PostgresErrorCodes.RestrictViolation, restrict.SqlState);         // ON DELETE RESTRICT, not a deferred NO ACTION
            Assert.Equal("fk_material_request_items_materials", restrict.ConstraintName);
            await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connectionString, "DELETE FROM projects WHERE project_id = $1", project.Id));
            return true;
        });

    [PostgresFact]
    public Task Quantity_correction_fails_closed_on_violating_rows_without_rewriting_data_and_applies_after_remediation() =>
        WithDatabaseAsync("scale", async connectionString =>
        {
            await using (var db = Context(connectionString))
                await db.GetService<IMigrator>().MigrateAsync(MaterialRequestsSchema);
            var (project, engineer, material) = await SeedPriorDataAsync(connectionString);
            var requestId = Guid.CreateVersion7();
            await ExecuteAsync(connectionString,
                "INSERT INTO material_requests (material_request_id, project_id, requested_by_user_id, status, required_date, created_at) VALUES ($1, $2, $3, 'DRAFT', NULL, now())",
                requestId, project.Id, engineer.Id);
            // Accepted by the original numeric-equality check: 1.0000 = round(1.0000, 3).
            await ExecuteAsync(connectionString,
                "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit) VALUES ($1, $2, $3, '1.0000'::numeric, 'bag')",
                Guid.CreateVersion7(), requestId, material.Id);
            var before = await FingerprintAsync(connectionString);

            await using (var db = Context(connectionString))
            {
                var failure = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync());
                Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
                var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
                Assert.Contains(MaterialRequestsSchema, applied);
                Assert.DoesNotContain(QuantityCorrection, applied);
                Assert.DoesNotContain(SupplierSchema, applied);
            }
            Assert.Contains("round(requested_quantity, 3)", await QuantityConstraintAsync(connectionString));  // original check still in force
            Assert.Equal("1.0000", await ScalarAsync(connectionString, "SELECT requested_quantity::text FROM material_request_items"));
            Assert.Equal(before, await FingerprintAsync(connectionString));

            // Remediation is an explicit data decision outside the migration; after it the correction applies.
            await ExecuteAsync(connectionString, "UPDATE material_request_items SET requested_quantity = '1.000'::numeric");
            await using (var db = Context(connectionString))
            {
                await db.Database.MigrateAsync();
                Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            }
            Assert.Contains("scale(requested_quantity) <= 3", await QuantityConstraintAsync(connectionString));
            Assert.Equal("1.000", await ScalarAsync(connectionString, "SELECT requested_quantity::text FROM material_request_items"));
            return true;
        });
}
