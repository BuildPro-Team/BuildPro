using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Suppliers;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.Suppliers;

[Collection("PostgreSQL")]
public sealed class SupplierCatalogPersistenceTests(PostgresFixture fixture)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Migrated_schema_has_supplier_tables_restrict_fks_and_xmin_model()
    {
        await using var db = fixture.CreateContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        var tableCount = await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*)::int AS "Value" FROM information_schema.tables
            WHERE table_schema = 'public' AND table_name IN ('suppliers', 'supplier_materials')
            """).SingleAsync();
        Assert.Equal(2, tableCount);

        var fks = await db.Database.SqlQueryRaw<string>("""
            SELECT conname AS "Value" FROM pg_constraint
            WHERE conname IN ('fk_suppliers_organizations',
                'fk_supplier_materials_suppliers', 'fk_supplier_materials_materials')
                AND contype = 'f' AND confdeltype = 'r' ORDER BY conname
            """).ToListAsync();
        Assert.Equal(3, fks.Count);
        Assert.Contains("fk_supplier_materials_materials", fks);

        foreach (var entity in new[] { typeof(Supplier), typeof(SupplierMaterial) })
        {
            var xmin = db.Model.FindEntityType(entity)!.FindProperty("xmin")!;
            Assert.True(xmin.IsShadowProperty());
            Assert.True(xmin.IsConcurrencyToken);
        }

        var skuIndex = await db.Database.SqlQueryRaw<string>("""
            SELECT indexdef AS "Value" FROM pg_indexes
            WHERE schemaname = 'public'
              AND indexname = 'ux_supplier_materials_supplier_sku_normalized'
            """).SingleAsync();
        Assert.Contains("UNIQUE INDEX", skuIndex, StringComparison.Ordinal);
        Assert.Contains("pg_unicode_fast", skuIndex, StringComparison.Ordinal);
        Assert.Contains("supplier_product_code IS NOT NULL", skuIndex, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Upgrade_from_project_baseline_preserves_prior_slices_and_rollback_protects_retained_rows()
    {
        const string projectBaseline = "20261027182341_AddProjectManagement";
        var auth = new AuthenticationHarness(fixture, beforeImageKeys: true);
        await using var db = fixture.CreateContext();
        var migrator = db.GetService<IMigrator>();
        var downSql = migrator.GenerateScript("20261119140000_AddSupplierCatalog", projectBaseline);
        var lockPosition = downSql.IndexOf("LOCK TABLE public.suppliers, public.supplier_materials IN ACCESS EXCLUSIVE MODE",
            StringComparison.Ordinal);
        Assert.True(lockPosition >= 0 && lockPosition < downSql.IndexOf("IF EXISTS", StringComparison.Ordinal),
            "Rollback must exclude concurrent Supplier Catalog writers before checking for retained rows.");
        await migrator.MigrateAsync(projectBaseline);
        try
        {
            var seeded = await auth.SeedAsync(roleCode: RoleCodes.Manager);
            var issued = await auth.LoginAsync();
            await using var before = new BeforeImageKeys(fixture.Target).CreateDbContext();
            var manager = await before.Users.Include(row => row.Roles).ThenInclude(row => row.Role)
                .SingleAsync(row => row.Id == seeded.Id);
            var organization = await before.Organizations.SingleAsync(row => row.Id == seeded.OrganizationId);
            var project = Project.Create(organization, manager, "Preserved project", TimeProvider.System);
            var category = MaterialCategory.Create("Preserved category");
            var material = Material.Create(category.Id, "Preserved Material", "unit", null);
            before.AddRange(project, category, material);
            await before.SaveChangesAsync();

            await migrator.MigrateAsync();
            await migrator.MigrateAsync();
            db.ChangeTracker.Clear();
            Assert.Equal(seeded.Id, (await auth.Store.ValidateAsync(AuthenticationHarness.Digest(issued),
                SessionTransport.MobileBearer, false, default))!.User.Id);
            Assert.Equal(organization.Id, await db.Organizations.Select(row => row.Id).SingleAsync());
            Assert.Equal(project.Id, await db.Projects.Select(row => row.Id).SingleAsync());
            Assert.Equal(seeded.Id, await db.ProjectMembers.Select(row => row.UserId).SingleAsync());
            Assert.Equal(material.Id, await db.Materials.Select(row => row.Id).SingleAsync());
            Assert.Equal(category.Id, await db.MaterialCategories.Select(row => row.Id).SingleAsync());
            Assert.False(db.Database.HasPendingModelChanges());

            var seller = Organization.Create("Retained seller", OrganizationType.Supplier,
                OrganizationStatus.Active, TimeProvider.System);
            var supplier = Supplier.Create(seller.Id, "Retained profile");
            var listing = SupplierMaterial.Create(supplier.Id, material.Id, null, null, null);
            db.AddRange(seller, supplier, listing);
            await db.SaveChangesAsync();

            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(projectBaseline));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Equal(supplier.Id, await db.Suppliers.Select(row => row.Id).SingleAsync());
            Assert.Equal(listing.Id, await db.SupplierMaterials.Select(row => row.Id).SingleAsync());
            // EF commits later empty rollback steps before Supplier rollback refuses.
            var supplierApplied = (await db.Database.GetAppliedMigrationsAsync()).Last();
            Assert.EndsWith("_AddSupplierCatalog", supplierApplied);
            Assert.Equal(db.Database.GetMigrations().SkipWhile(x => x != supplierApplied).Skip(1),
                await db.Database.GetPendingMigrationsAsync());
            await migrator.MigrateAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.Equal(listing.Id, await db.SupplierMaterials.Select(row => row.Id).SingleAsync());
        }
        finally
        {
            await migrator.MigrateAsync();
        }
    }

    [PostgresFact]
    public async Task Supplier_listing_references_and_nullable_fields_roundtrip()
    {
        var organization = Organization.Create("Example Supplier", OrganizationType.Supplier,
            OrganizationStatus.Active, TimeProvider.System);
        var category = MaterialCategory.Create("Cement");
        var material = Material.Create(category.Id, "Portland Cement", "bag", null);
        var supplier = Supplier.Create(organization.Id, "Example Supplier Display");
        var listing = SupplierMaterial.Create(supplier.Id, material.Id, null, null, null);

        await using var db = fixture.CreateContext();
        db.AddRange(organization, category, material, supplier, listing);
        await db.SaveChangesAsync();

        var stored = await db.SupplierMaterials.AsNoTracking().SingleAsync();
        Assert.Equal(supplier.Id, stored.SupplierId);
        Assert.Equal(material.Id, stored.MaterialId);
        Assert.Null(stored.SupplierProductCode);
        Assert.Null(stored.AvailabilityStatus);
        Assert.Null(stored.ProductDescription);

        supplier.Deactivate();
        await db.SaveChangesAsync();
        Assert.Equal(SupplierStatus.Inactive, (await db.Suppliers.AsNoTracking().SingleAsync()).Status);

        var restricted = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM materials WHERE material_id = {material.Id}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, restricted.SqlState);
        Assert.Equal("fk_supplier_materials_materials", restricted.ConstraintName);
    }

    [PostgresFact]
    public async Task Physical_indexes_prevent_duplicate_profiles_material_pairs_and_supplier_skus()
    {
        var organization = Organization.Create("Supplier", OrganizationType.Supplier,
            OrganizationStatus.Active, TimeProvider.System);
        var category = MaterialCategory.Create("Steel");
        var a = Material.Create(category.Id, "Rebar", "ton", null);
        var b = Material.Create(category.Id, "Mesh", "ton", null);
        var c = Material.Create(category.Id, "Beam", "ton", null);
        var supplier = Supplier.Create(organization.Id, "Supplier");
        await using (var seed = fixture.CreateContext())
        {
            seed.AddRange(organization, category, a, b, c, supplier);
            await seed.SaveChangesAsync();
            seed.SupplierMaterials.Add(SupplierMaterial.Create(supplier.Id, a.Id, "É-1", null, null));
            await seed.SaveChangesAsync();
        }

        await AssertNamedUniqueAsync(
            Supplier.Create(organization.Id, "Duplicate"),
            "ux_suppliers_organization_id");

        await AssertNamedUniqueAsync(
            SupplierMaterial.Create(supplier.Id, a.Id, "another", null, null),
            "ux_supplier_materials_supplier_material");

        await AssertNamedUniqueAsync(
            SupplierMaterial.Create(supplier.Id, b.Id, "é-1", null, null),
            "ux_supplier_materials_supplier_sku_normalized");

        await using var db = fixture.CreateContext();
        db.SupplierMaterials.Add(SupplierMaterial.Create(supplier.Id, b.Id, null, null, null));
        db.SupplierMaterials.Add(SupplierMaterial.Create(supplier.Id, c.Id, null, null, null));
        await db.SaveChangesAsync();
        Assert.Equal(3, await db.SupplierMaterials.CountAsync());
    }

    [PostgresFact]
    public async Task Database_rejects_out_of_range_status_and_noncanonical_sku()
    {
        var organization = Organization.Create("Supplier", OrganizationType.Supplier,
            OrganizationStatus.Active, TimeProvider.System);
        var category = MaterialCategory.Create("Steel");
        var material = Material.Create(category.Id, "Rebar", "ton", null);
        var supplier = Supplier.Create(organization.Id, "Supplier");
        await using var db = fixture.CreateContext();
        db.AddRange(organization, category, material, supplier);
        await db.SaveChangesAsync();

        async Task ExpectCheckAsync(string sku, string constraint)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO supplier_materials
                        (supplier_material_id, supplier_id, material_id, supplier_product_code)
                    VALUES ({Guid.CreateVersion7()}, {supplier.Id}, {material.Id}, {sku})
                    """));
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Equal(constraint, error.ConstraintName);
        }

        await ExpectCheckAsync("  bad  ", "ck_supplier_materials_sku");
        await ExpectCheckAsync("a\tb", "ck_supplier_materials_sku");
        var invalid = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE suppliers SET status = {"UNKNOWN"} WHERE supplier_id = {supplier.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
        Assert.Equal("ck_suppliers_status", invalid.ConstraintName);
    }

    private async Task AssertNamedUniqueAsync(object entity, string constraint)
    {
        await using var db = fixture.CreateContext();
        db.Add(entity);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}
