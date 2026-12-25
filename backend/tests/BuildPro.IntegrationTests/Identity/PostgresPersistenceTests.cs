using System.Data;
using BuildPro.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

#pragma warning disable EF1002 // SQL identifiers are fixed InlineData below; data values remain parameterized.

namespace BuildPro.IntegrationTests.Identity;

[Collection("PostgreSQL")]
public sealed class PostgresPersistenceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Migration_schema_contains_all_integrated_slices()
    {
        await using var db = fixture.CreateContext();
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var tables = await db.Database.SqlQueryRaw<string>("""
            SELECT table_name AS "Value" FROM information_schema.tables
            WHERE table_schema = 'public' ORDER BY table_name
            """).ToListAsync();
        Assert.Equal(["__EFMigrationsHistory", "authentication_sessions", "conversation_participants", "conversations", "deliveries", "delivery_discrepancies", "delivery_items", "material_categories", "material_request_decisions", "material_request_items", "material_requests", "materials", "messages", "notification_links", "notifications", "organizations", "project_members", "projects", "purchase_order_items", "purchase_orders", "quotation_items", "quotations", "rfq_item_sources", "rfq_items", "rfq_suppliers", "rfqs", "roles", "supplier_materials", "suppliers", "task_material_requirements", "tasks", "user_roles", "users"], tables);
        Assert.Equal(175, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name NOT IN ('__EFMigrationsHistory', 'authentication_sessions')
            """).SingleAsync());
        Assert.Equal(["conversations.context_id", "deliveries.delivered_at", "deliveries.dispatched_at", "deliveries.expected_delivery_date",
            "delivery_discrepancies.attachment_url", "delivery_discrepancies.description", "delivery_items.accepted_quantity",
            "delivery_items.received_at", "delivery_items.received_by_user_id", "delivery_items.received_quantity",
            "material_request_decisions.comments", "material_request_items.specification", "material_requests.required_date", "material_requests.task_id", "materials.image_key", "materials.specification", "messages.client_message_id", "organizations.image_key", "projects.image_key", "quotation_items.estimated_delivery_days", "quotations.payment_terms", "quotations.submitted_at", "rfq_items.required_delivery_date", "rfq_items.specification", "supplier_materials.availability_status", "supplier_materials.image_key", "supplier_materials.product_description", "supplier_materials.supplier_product_code", "tasks.assigned_to_user_id", "tasks.due_date", "users.image_key", "users.organization_id"], await db.Database.SqlQueryRaw<string>("""
            SELECT table_name || '.' || column_name AS "Value" FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name NOT IN ('__EFMigrationsHistory', 'authentication_sessions') AND is_nullable = 'YES'
            ORDER BY table_name, column_name
            """).ToListAsync());
        Assert.Equal(5, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM information_schema.columns
            WHERE table_schema = 'public' AND column_name = 'image_key'
                AND is_nullable = 'YES' AND data_type = 'character varying'
                AND character_maximum_length = 36
            """).SingleAsync());
        Assert.Equal(51, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM pg_constraint
            WHERE connamespace = 'public'::regnamespace AND contype = 'f' AND confdeltype = 'r' AND conrelid <> 'authentication_sessions'::regclass
            """).SingleAsync());
        Assert.Equal(["ux_delivery_discrepancies_item_type", "ux_delivery_items_delivery_order_item", "ux_material_categories_name_normalized", "ux_material_request_items_request_material", "ux_materials_category_name_normalized", "ux_messages_sender_retry", "ux_purchase_order_items_order_quotation_item", "ux_purchase_orders_number", "ux_purchase_orders_quotation", "ux_quotation_items_quotation_rfq_item", "ux_quotations_rfq_supplier", "ux_roles_code", "ux_supplier_materials_supplier_material", "ux_supplier_materials_supplier_sku_normalized", "ux_suppliers_organization_id", "ux_task_material_requirements_task_material", "ux_users_email"], await db.Database.SqlQueryRaw<string>("""
            SELECT indexname AS "Value" FROM pg_indexes
            WHERE schemaname = 'public' AND tablename <> 'authentication_sessions' AND indexname LIKE 'ux_%' ORDER BY indexname
            """).ToListAsync());
        Assert.Equal(21, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name <> 'authentication_sessions' AND data_type = 'timestamp with time zone'
            """).SingleAsync());
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name <> '__EFMigrationsHistory' AND column_default IS NOT NULL
                AND NOT (table_name = 'notifications' AND column_name = 'is_read' AND column_default = 'false')
            """).SingleAsync());
    }

    [PostgresFact]
    public async Task Relationships_multiple_roles_hash_and_UTC_timestamps_round_trip()
    {
        var (organization, user, _) = await fixture.SeedAsync();
        await using (var db = fixture.CreateContext())
        {
            var stored = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync();
            stored.AssignRole(Role.Create(RoleCodes.ProcurementOfficer, "Procurement"), PostgresFixture.Clock);
            await db.SaveChangesAsync();
        }
        await using var verify = fixture.CreateContext();
        var reloaded = await verify.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync();
        Assert.Equal(user.Id, reloaded.Id);
        Assert.Equal(organization.Id, reloaded.OrganizationId);
        Assert.Equal(2, reloaded.Roles.Count);
        Assert.Equal(DateTimeKind.Utc, reloaded.CreatedAt.Kind);
        Assert.InRange((reloaded.CreatedAt - user.CreatedAt).Duration(), TimeSpan.Zero, TimeSpan.FromMicroseconds(1));
        Assert.Equal(PostgresFixture.Hash.Encoded, reloaded.PasswordHash);
        Assert.DoesNotContain("integration-test-only secret", reloaded.PasswordHash);
        Assert.All(reloaded.Roles, assignment => Assert.Equal(DateTimeKind.Utc, assignment.AssignedAt.Kind));
    }

    [PostgresTheory]
    [InlineData(" \tMIXED@EXAMPLE.TEST\r\n")]
    [InlineData(" ÜSERİ@EXAMPLE.TEST ")]
    [InlineData("ΣΟΣ@EXAMPLE.TEST")]
    [InlineData("\vVICKY@EXAMPLE.TEST\v")]
    [InlineData("\u00a0USER@EXAMPLE.TEST\u00a0")]
    public async Task Application_and_database_email_normalization_use_identical_rules(string input)
    {
        await using var db = fixture.CreateContext();
        var expected = await db.Database.SqlQuery<string>(
            $"SELECT lower(btrim({input}, {" \t\n\r\f\v"})) AS \"Value\"").SingleAsync();
        var organization = Organization.Create("Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, PostgresFixture.Clock);
        var user = User.CreateBusinessUser(organization, "Test", input, PostgresFixture.Hash, UserStatus.Active, PostgresFixture.Clock);
        db.AddRange(organization, user);
        await db.SaveChangesAsync();
        Assert.Equal(expected, user.Email);
        db.ChangeTracker.Clear();
        Assert.Equal(expected, (await db.Users.SingleAsync()).Email);
        // A caller bypassing the application cannot store noncanonical data.
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET email = {input} WHERE user_id = {user.Id}"),
            "ck_users_email_canonical");
    }

    [PostgresFact]
    public async Task Unique_email_is_global_across_organizations_and_enforced_by_database()
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        var organization = Organization.Create("Other tenant", OrganizationType.Supplier, OrganizationStatus.Active, PostgresFixture.Clock);
        db.Add(organization);
        db.Add(User.CreateBusinessUser(organization, "Other", " BUYER@EXAMPLE.TEST ", PostgresFixture.Hash, UserStatus.Active, PostgresFixture.Clock));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertPostgresError(error, PostgresErrorCodes.UniqueViolation, "ux_users_email");
        db.ChangeTracker.Clear();
        Assert.Equal(1, await db.Organizations.CountAsync()); // The whole failed save rolled back.
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [PostgresFact]
    public async Task Concurrent_duplicate_emails_allow_exactly_one_insert()
    {
        var (organization, _, _) = await fixture.SeedAsync();
        using var gate = new Barrier(2);
        async Task<bool> Attempt(string email)
        {
            await using var db = fixture.CreateContext();
            db.Users.Add(User.CreateBusinessUser(organization, "Concurrent", email, PostgresFixture.Hash, UserStatus.Active, PostgresFixture.Clock));
            Assert.True(await Task.Run(() => gate.SignalAndWait(TimeSpan.FromSeconds(15))), "Concurrent callers did not reach the barrier.");
            try { await db.SaveChangesAsync(); return true; }
            catch (DbUpdateException error)
            {
                AssertPostgresError(error, PostgresErrorCodes.UniqueViolation, "ux_users_email");
                return false;
            }
        }
        var results = await Task.WhenAll(Attempt("RACE@example.test"), Attempt(" race@EXAMPLE.TEST "));
        Assert.Single(results, x => x);
    }

    [PostgresFact]
    public async Task Duplicate_role_codes_and_composite_assignments_are_database_rejected()
    {
        var (_, user, role) = await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        db.Roles.Add(Role.Create(RoleCodes.Manager, "Another label"));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertPostgresError(error, PostgresErrorCodes.UniqueViolation, "ux_roles_code");
        db.ChangeTracker.Clear();
        await ExpectPostgresErrorAsync(PostgresErrorCodes.UniqueViolation,
            () => db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO user_roles (user_id, role_id, assigned_at) VALUES ({user.Id}, {role.Id}, {DateTime.UtcNow})"),
            "pk_user_roles");
    }

    [PostgresTheory]
    [InlineData("organizations", "organization_id")]
    [InlineData("organizations", "name")]
    [InlineData("organizations", "organization_type")]
    [InlineData("organizations", "status")]
    [InlineData("organizations", "created_at")]
    [InlineData("users", "user_id")]
    [InlineData("users", "full_name")]
    [InlineData("users", "email")]
    [InlineData("users", "password_hash")]
    [InlineData("users", "status")]
    [InlineData("users", "created_at")]
    [InlineData("roles", "role_id")]
    [InlineData("roles", "code")]
    [InlineData("roles", "name")]
    [InlineData("user_roles", "user_id")]
    [InlineData("user_roles", "role_id")]
    [InlineData("user_roles", "assigned_at")]
    public async Task Every_required_column_rejects_null_at_database_level(string table, string column)
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        // Identifiers come only from the fixed test cases above, never application input.
        await ExpectPostgresErrorAsync(PostgresErrorCodes.NotNullViolation,
            () => db.Database.ExecuteSqlRawAsync($"UPDATE {table} SET {column} = NULL"));
    }

    [PostgresTheory]
    [InlineData("users", "organization_id", "fk_users_organizations")]
    [InlineData("user_roles", "user_id", "fk_user_roles_users")]
    [InlineData("user_roles", "role_id", "fk_user_roles_roles")]
    public async Task Every_foreign_key_rejects_orphans(string table, string column, string constraint)
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        await ExpectPostgresErrorAsync(PostgresErrorCodes.ForeignKeyViolation,
            () => db.Database.ExecuteSqlRawAsync($"UPDATE {table} SET {column} = {{0}}", Guid.CreateVersion7()), constraint);
    }

    [PostgresTheory]
    [InlineData("organizations", "fk_users_organizations")]
    [InlineData("users", "fk_user_roles_users")]
    [InlineData("roles", "fk_user_roles_roles")]
    public async Task Every_foreign_key_restricts_parent_deletion(string table, string constraint)
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        await ExpectPostgresErrorAsync(PostgresErrorCodes.RestrictViolation,
            () => db.Database.ExecuteSqlRawAsync($"DELETE FROM {table}"), constraint);
    }

    [PostgresTheory]
    [InlineData("organizations", "organization_type", "OTHER", "ck_organizations_type")]
    [InlineData("organizations", "status", "OTHER", "ck_organizations_status")]
    [InlineData("organizations", "name", "", "ck_organizations_name")]
    [InlineData("users", "status", "OTHER", "ck_users_status")]
    [InlineData("users", "full_name", "", "ck_users_full_name")]
    [InlineData("users", "email", "", "ck_users_email_not_empty")]
    [InlineData("users", "password_hash", "", "ck_users_password_hash")]
    [InlineData("users", "password_hash", "plaintext secret", "ck_users_password_hash")]
    [InlineData("roles", "code", "SUPERUSER", "ck_roles_code")]
    [InlineData("roles", "name", "", "ck_roles_name")]
    public async Task Database_checks_reject_invalid_values(string table, string column, string value, string constraint)
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlRawAsync($"UPDATE {table} SET {column} = {{0}}", value), constraint);
    }

    [PostgresTheory]
    [InlineData("organizations", "organization_id", "ck_organizations_id")]
    [InlineData("users", "user_id", "ck_users_id")]
    [InlineData("roles", "role_id", "ck_roles_id")]
    public async Task Empty_identifiers_are_database_rejected(string table, string column, string constraint)
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        await ExpectPostgresErrorAsync(PostgresErrorCodes.CheckViolation,
            () => db.Database.ExecuteSqlRawAsync($"UPDATE {table} SET {column} = {{0}}", Guid.Empty), constraint);
    }

    [PostgresFact]
    public async Task Organization_less_admin_persists_with_explicit_role()
    {
        await using var db = fixture.CreateContext();
        var role = Role.Create(RoleCodes.SystemAdministrator, "System Administrator");
        var user = User.CreatePlatformAdministrator("Admin", "admin@example.test", PostgresFixture.Hash, UserStatus.Active, role, PostgresFixture.Clock);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync();
        Assert.Null(stored.OrganizationId);
        Assert.Equal(RoleCodes.SystemAdministrator, Assert.Single(stored.Roles).Role.Code);
    }

    [PostgresFact]
    public async Task Persistence_rejects_forged_organization_less_account_and_rolls_back()
    {
        var (_, user, _) = await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        var stored = await db.Users.SingleAsync();
        db.Entry(stored).Property(x => x.OrganizationId).CurrentValue = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.Equal(user.OrganizationId, (await db.Users.SingleAsync()).OrganizationId);
    }

    [PostgresFact]
    public async Task Removing_admin_assignment_cannot_leave_organization_less_user_even_inside_outer_transaction()
    {
        await using var db = fixture.CreateContext();
        var role = Role.Create(RoleCodes.SystemAdministrator, "Admin");
        db.Add(User.CreatePlatformAdministrator("Admin", "admin@example.test", PostgresFixture.Hash, UserStatus.Active, role, PostgresFixture.Clock));
        await db.SaveChangesAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var organization = Organization.Create("Outer transaction survives", OrganizationType.Supplier, OrganizationStatus.Active, PostgresFixture.Clock);
        db.Add(organization);
        await db.SaveChangesAsync();
        db.UserRoles.Remove(await db.UserRoles.SingleAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.Single(await db.UserRoles.ToListAsync());
        await transaction.CommitAsync();
        Assert.Single(await db.Organizations.ToListAsync());
    }

    [PostgresFact]
    public async Task Concurrent_organization_removal_and_admin_revocation_cannot_both_commit()
    {
        await fixture.SeedAsync(administrator: true);
        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();
        var user = await first.Users.SingleAsync();
        first.Entry(user).Property(x => x.OrganizationId).CurrentValue = null;
        second.UserRoles.Remove(await second.UserRoles.SingleAsync());
        using var gate = new Barrier(2);
        async Task<bool> Attempt(DbContext db)
        {
            Assert.True(await Task.Run(() => gate.SignalAndWait(TimeSpan.FromSeconds(15))), "Concurrent callers did not reach the barrier.");
            try { await db.SaveChangesAsync(); return true; }
            catch (InvalidOperationException error)
            {
                Assert.Equal("An organization-less user must have an explicit System Administrator role.", error.Message);
                return false;
            }
        }
        var results = await Task.WhenAll(Attempt(first), Attempt(second));
        Assert.Single(results, x => x);
        await using var verify = fixture.CreateContext();
        Assert.False(await verify.Users.AnyAsync(x => x.OrganizationId == null
            && !x.Roles.Any(r => r.Role.Code == RoleCodes.SystemAdministrator)));
    }

    [PostgresFact]
    public async Task Sync_save_also_enforces_transactional_invariant()
    {
        var (_, user, _) = await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        var stored = await db.Users.SingleAsync();
        db.Entry(stored).Property(x => x.OrganizationId).CurrentValue = null;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        Assert.Equal(user.OrganizationId, (await db.Users.SingleAsync()).OrganizationId);
    }

    [PostgresFact]
    public async Task Save_rejects_non_UTC_timestamps_and_mutating_role_codes()
    {
        await fixture.SeedAsync();
        await using var db = fixture.CreateContext();
        var user = await db.Users.SingleAsync();
        db.Entry(user).Property(x => x.CreatedAt).CurrentValue = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var role = await db.Roles.SingleAsync();
        db.Entry(role).Property(x => x.Code).CurrentValue = RoleCodes.Supplier;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    private static async Task ExpectPostgresErrorAsync(string code, Func<Task<int>> action, string? constraint = null)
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
