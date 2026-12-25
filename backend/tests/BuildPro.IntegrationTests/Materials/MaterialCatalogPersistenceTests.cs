using BuildPro.Application.Authentication;
using BuildPro.Domain.Materials;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.Materials;

[Collection("PostgreSQL")]
public sealed class MaterialCatalogPersistenceTests(PostgresFixture fixture)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string AuthenticationBaseline = "20261024181141_AuthenticationSessions";

    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Fresh_migration_and_reapplication_produce_the_current_model()
    {
        await using var db = fixture.CreateContext();
        await db.Database.MigrateAsync();

        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(2, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM information_schema.tables
            WHERE table_schema = 'public' AND table_name IN ('material_categories', 'materials')
            """).SingleAsync());
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value"
            FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name IN ('material_categories', 'materials')
              AND column_name = 'xmin'
            """).SingleAsync());
        Assert.Equal(2, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value"
            FROM pg_attribute attribute_row
            JOIN pg_class table_row ON table_row.oid = attribute_row.attrelid
            JOIN pg_namespace schema_row ON schema_row.oid = table_row.relnamespace
            WHERE schema_row.nspname = 'public'
              AND table_row.relname IN ('material_categories', 'materials')
              AND attribute_row.attname = 'xmin'
              AND attribute_row.attnum < 0
              AND NOT attribute_row.attisdropped
            """).SingleAsync());

        foreach (var entityType in new[] { typeof(MaterialCategory), typeof(Material) })
        {
            var xmin = db.Model.FindEntityType(entityType)!.FindProperty("xmin")!;
            Assert.True(xmin.IsShadowProperty());
            Assert.True(xmin.IsConcurrencyToken);
        }
    }

    [PostgresFact]
    public async Task Upgrade_from_authentication_baseline_preserves_identity_and_session_data()
    {
        await using var migrationContext = fixture.CreateContext();
        var migrator = migrationContext.GetService<IMigrator>();
        await migrator.MigrateAsync(AuthenticationBaseline);

        try
        {
            var harness = new AuthenticationHarness(fixture, beforeImageKeys: true);
            var user = await harness.SeedAsync();
            _ = await harness.LoginAsync(transport: SessionTransport.MobileBearer);
            await using var before = fixture.CreateContext();
            var organizationId = await before.Organizations.Select(x => x.Id).SingleAsync();
            var roleCode = await before.Roles.Select(x => x.Code).SingleAsync();
            var session = await before.AuthenticationSessions.AsNoTracking().SingleAsync();
            var sessionId = session.Id;
            var sessionDigest = session.TokenHash.ToArray();

            await migrator.MigrateAsync();

            await using var after = fixture.CreateContext();
            Assert.Equal(user.Id, await after.Users.Select(x => x.Id).SingleAsync());
            Assert.Equal(organizationId, await after.Organizations.Select(x => x.Id).SingleAsync());
            Assert.Equal(roleCode, await after.Roles.Select(x => x.Code).SingleAsync());
            Assert.Single(await after.UserRoles.ToListAsync());
            var preservedSession = await after.AuthenticationSessions.AsNoTracking().SingleAsync();
            Assert.Equal(sessionId, preservedSession.Id);
            Assert.Equal(sessionDigest, preservedSession.TokenHash);
            Assert.Empty(await after.MaterialCategories.ToListAsync());
            Assert.Empty(await after.Materials.ToListAsync());
        }
        finally
        {
            await migrator.MigrateAsync();
        }
    }

    [PostgresFact]
    public async Task Primary_foreign_required_and_nullable_contract_is_database_enforced()
    {
        var category = MaterialCategory.Create("Cement");
        var material = Material.Create(category.Id, "Portland Cement", "bag", null);
        await using var db = fixture.CreateContext();
        db.AddRange(category, material);
        await db.SaveChangesAsync();
        Assert.Null((await db.Materials.SingleAsync()).Specification);

        const string duplicateName = "Steel";
        await ExpectPostgresErrorAsync(PostgresErrorCodes.UniqueViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO material_categories (material_category_id, name) VALUES ({category.Id}, {duplicateName})"),
            "pk_material_categories");
        const string duplicateMaterialName = "Duplicate identifier";
        const string duplicateMaterialUnit = "unit";
        await ExpectPostgresErrorAsync(PostgresErrorCodes.UniqueViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO materials (material_id, material_category_id, name, default_unit) VALUES ({material.Id}, {category.Id}, {duplicateMaterialName}, {duplicateMaterialUnit})"),
            "pk_materials");
        const string orphanName = "Orphan";
        const string orphanUnit = "unit";
        await ExpectPostgresErrorAsync(PostgresErrorCodes.ForeignKeyViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO materials (material_id, material_category_id, name, default_unit) VALUES ({Guid.CreateVersion7()}, {Guid.CreateVersion7()}, {orphanName}, {orphanUnit})"),
            "fk_materials_material_categories");
        await ExpectPostgresErrorAsync(PostgresErrorCodes.NotNullViolation,
            () => db.Database.ExecuteSqlRawAsync("UPDATE materials SET name = NULL"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.NotNullViolation,
            () => db.Database.ExecuteSqlRawAsync("UPDATE materials SET material_category_id = NULL"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.NotNullViolation,
            () => db.Database.ExecuteSqlRawAsync("UPDATE materials SET default_unit = NULL"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.NotNullViolation,
            () => db.Database.ExecuteSqlRawAsync("UPDATE material_categories SET name = NULL"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET material_id = {Guid.Empty} WHERE material_id = {material.Id}"),
            "ck_materials_id");
    }

    [PostgresFact]
    public async Task Approved_lengths_use_postgresql_character_count_and_named_specification_check()
    {
        var category = MaterialCategory.Create(new string('c', MaterialCategory.MaxNameLength - 1) + "😀");
        var material = Material.Create(category.Id,
            new string('m', Material.MaxNameLength - 1) + "😀",
            new string('u', Material.MaxDefaultUnitLength - 1) + "²",
            new string('s', Material.MaxSpecificationLength - 1) + "😀");
        await using var db = fixture.CreateContext();
        db.AddRange(category, material);
        await db.SaveChangesAsync();

        Assert.Equal([100, 200, 32, 2000], await db.Database.SqlQueryRaw<int>("""
            SELECT length AS "Value" FROM (
                SELECT 1 AS ordinal, char_length(name)::int AS length FROM material_categories
                UNION ALL SELECT 2, char_length(name)::int FROM materials
                UNION ALL SELECT 3, char_length(default_unit)::int FROM materials
                UNION ALL SELECT 4, char_length(specification)::int FROM materials
            ) AS lengths ORDER BY ordinal
            """).ToListAsync());
        await ExpectPostgresErrorAsync(PostgresErrorCodes.StringDataRightTruncation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO material_categories (material_category_id, name) VALUES ({Guid.CreateVersion7()}, {new string('x', 101)})"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.StringDataRightTruncation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET name = {new string('m', 201)} WHERE material_id = {material.Id}"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.StringDataRightTruncation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET default_unit = {new string('u', 33)} WHERE material_id = {material.Id}"));
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET specification = {new string('s', 2001)} WHERE material_id = {material.Id}"),
            "ck_materials_specification");
    }

    [PostgresFact]
    public async Task Database_requires_canonical_approved_unicode_boundary_whitespace()
    {
        const string whitespace = "\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680" +
            "\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A" +
            "\u2028\u2029\u202F\u205F\u3000";
        await using var db = fixture.CreateContext();

        const string empty = "";
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO material_categories (material_category_id, name) VALUES ({Guid.CreateVersion7()}, {empty})"),
            "ck_material_categories_name");

        foreach (var boundary in whitespace)
        {
            await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
                () => db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO material_categories (material_category_id, name) VALUES ({Guid.CreateVersion7()}, {boundary + "Category"})"),
                "ck_material_categories_name");
        }

        var category = MaterialCategory.Create("Canonical category");
        var material = Material.Create(category.Id, "Canonical material", "m³", "Canonical specification");
        db.AddRange(category, material);
        await db.SaveChangesAsync();
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET name = {"\u00A0Material"} WHERE material_id = {material.Id}"),
            "ck_materials_name");
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET default_unit = {"unit\u3000"} WHERE material_id = {material.Id}"),
            "ck_materials_default_unit");
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET specification = {"\u202FSpecification"} WHERE material_id = {material.Id}"),
            "ck_materials_specification");
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE materials SET specification = {empty} WHERE material_id = {material.Id}"),
            "ck_materials_specification");
    }

    [PostgresFact]
    public async Task Default_unit_accepts_unicode_and_rejects_c0_c1_controls()
    {
        var category = MaterialCategory.Create("Units");
        var first = Material.Create(category.Id, "Area", "m²", null);
        var second = Material.Create(category.Id, "Volume", "m³", null);
        var third = Material.Create(category.Id, "Bag", "كيس", null);
        await using var db = fixture.CreateContext();
        db.AddRange(category, first, second, third);
        await db.SaveChangesAsync();
        var units = await db.Materials.Select(x => x.DefaultUnit).ToListAsync();
        Assert.Equal(3, units.Count);
        Assert.Contains("m²", units);
        Assert.Contains("m³", units);
        Assert.Contains("كيس", units);

        foreach (var control in new[] { '\u0001', '\t', '\n', '\u001F', '\u007F', '\u0085', '\u009F' })
        {
            await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
                () => db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO materials (material_id, material_category_id, name, default_unit) VALUES ({Guid.CreateVersion7()}, {category.Id}, {"Control " + (int)control}, {"u" + control + "nit"})"),
                "ck_materials_default_unit");
        }

        const string nulName = "Nul";
        const string nulUnit = "u\0nit";
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CharacterNotInRepertoire,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO materials (material_id, material_category_id, name, default_unit) VALUES ({Guid.CreateVersion7()}, {category.Id}, {nulName}, {nulUnit})"));
    }

    [PostgresFact]
    public async Task Normalized_duplicate_keys_are_case_insensitive_and_category_scoped()
    {
        var firstCategory = MaterialCategory.Create("Cement");
        var secondCategory = MaterialCategory.Create("Aggregates");
        await using var db = fixture.CreateContext();
        db.AddRange(firstCategory, secondCategory);
        await db.SaveChangesAsync();

        db.Add(MaterialCategory.Create("cement"));
        var categoryError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertPostgresError(categoryError, PostgresErrorCodes.UniqueViolation,
            "ux_material_categories_name_normalized");
        db.ChangeTracker.Clear();

        var first = Material.Create(firstCategory.Id, "Portland Cement", "bag", "Type I");
        db.Add(first);
        await db.SaveChangesAsync();
        db.Add(Material.Create(firstCategory.Id, "portland cement", "ton", "Different specification"));
        var materialError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertPostgresError(materialError, PostgresErrorCodes.UniqueViolation,
            "ux_materials_category_name_normalized");
        db.ChangeTracker.Clear();

        db.Add(Material.Create(secondCategory.Id, "PORTLAND CEMENT", "m³", null));
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.Materials.CountAsync());
    }

    [PostgresFact]
    public async Task Category_delete_is_restricted_while_material_exists()
    {
        var category = MaterialCategory.Create("Steel");
        var material = Material.Create(category.Id, "Rebar", "ton", null);
        await using var db = fixture.CreateContext();
        db.AddRange(category, material);
        await db.SaveChangesAsync();

        await ExpectPostgresErrorAsync(PostgresErrorCodes.RestrictViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM material_categories WHERE material_category_id = {category.Id}"),
            "fk_materials_material_categories");
    }

    [PostgresFact]
    public async Task Concurrent_normalized_material_duplicates_allow_exactly_one_insert()
    {
        var category = MaterialCategory.Create("Concrete");
        await using (var seed = fixture.CreateContext())
        {
            seed.Add(category);
            await seed.SaveChangesAsync();
        }

        using var gate = new Barrier(2);
        async Task<bool> Attempt(string name)
        {
            await using var db = fixture.CreateContext();
            db.Add(Material.Create(category.Id, name, "m³", null));
            Assert.True(await Task.Run(() => gate.SignalAndWait(TimeSpan.FromSeconds(15))),
                "Concurrent callers did not reach the barrier.");
            try
            {
                await db.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException error)
            {
                AssertPostgresError(error, PostgresErrorCodes.UniqueViolation,
                    "ux_materials_category_name_normalized");
                return false;
            }
        }

        var results = await Task.WhenAll(Attempt("Ready Mix"), Attempt("ready mix"));
        Assert.Single(results, x => x);
    }

    [PostgresFact]
    public async Task Approved_expression_indexes_have_explicit_names_and_normalization()
    {
        await using var db = fixture.CreateContext();
        var definitions = await db.Database.SqlQueryRaw<string>("""
            SELECT indexdef AS "Value" FROM pg_indexes
            WHERE schemaname = 'public'
              AND indexname IN ('ux_material_categories_name_normalized', 'ux_materials_category_name_normalized')
            ORDER BY indexname
            """).ToListAsync();

        Assert.Equal(2, definitions.Count);
        Assert.All(definitions, definition =>
        {
            Assert.Contains("UNIQUE INDEX", definition, StringComparison.Ordinal);
            Assert.Contains("lower(btrim(", definition, StringComparison.Ordinal);
        });
        Assert.Contains("material_category_id", definitions[1], StringComparison.Ordinal);
    }

    private static async Task ExpectPostgresErrorAsync(string code, Func<Task<int>> action,
        string? constraint = null)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(action);
        Assert.Equal(code, error.SqlState);
        if (constraint is not null) Assert.Equal(constraint, error.ConstraintName);
    }

    private static void AssertPostgresError(DbUpdateException error, string code, string constraint)
    {
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(code, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}
