using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using BuildPro.Application.Authentication;
using BuildPro.Application.Projects;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.Projects;

[Collection("PostgreSQL")]
public sealed class ProjectPersistenceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Baseline = "20261026150639_AddMaterialCatalogConcurrency";
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Fresh_schema_has_exact_business_columns_restrictive_keys_system_tokens_and_model_parity()
    {
        await using var db = fixture.CreateContext();
        await db.Database.MigrateAsync();
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        var columns = await db.Database.SqlQueryRaw<string>("""
            SELECT table_name || '.' || column_name AS "Value" FROM information_schema.columns
            WHERE table_schema='public' AND table_name IN ('projects','project_members') ORDER BY 1
            """).ToListAsync();
        Assert.Equal(["project_members.joined_at", "project_members.project_id", "project_members.user_id",
            "projects.created_at", "projects.name", "projects.organization_id", "projects.project_id", "projects.status"], columns);
        Assert.Equal(3, await db.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM pg_constraint
            WHERE conrelid IN ('projects'::regclass,'project_members'::regclass) AND contype='f' AND confdeltype='r'
            """).SingleAsync());
        foreach (var type in new[] { typeof(Project), typeof(ProjectMember) })
        {
            var property = db.Model.FindEntityType(type)!.FindProperty("xmin")!;
            Assert.True(property.IsShadowProperty());
            Assert.True(property.IsConcurrencyToken);
        }
        var sql = db.GetService<IMigrator>().GenerateScript(Baseline);
        Assert.DoesNotContain("\"xmin\"", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DROP TABLE", sql, StringComparison.OrdinalIgnoreCase);
        var indexes = await db.Database.SqlQueryRaw<string>("""
            SELECT indexname AS "Value" FROM pg_indexes WHERE tablename IN ('projects','project_members') ORDER BY 1
            """).ToListAsync();
        Assert.Contains("ix_projects_organization_name_id", indexes);
        Assert.Contains("ix_project_members_user_project", indexes);
        Assert.DoesNotContain(indexes, x => x.StartsWith("ux_", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task Create_is_atomic_enrolls_creator_and_round_trips_unicode_duplicate_names_and_revisions()
    {
        var seed = await SeedAsync();
        var store = Store();
        var name = string.Concat(Enumerable.Repeat("😀", 199)) + "é";
        var first = await store.CreateAsync(seed.Actor, "\u3000" + name + "\t");
        var second = await store.CreateAsync(seed.Actor, name);
        Assert.True(first.IsSuccess); Assert.True(second.IsSuccess);
        Assert.NotEqual(first.Value!.Project.Value.ProjectId, second.Value!.Project.Value.ProjectId);
        await using var db = fixture.CreateContext();
        var projects = await db.Projects.Include(x => x.Members).ToListAsync();
        Assert.Equal(2, projects.Count);
        Assert.All(projects, p =>
        {
            Assert.Equal(7, p.Id.Version);
            Assert.Equal(name, p.Name);
            Assert.Equal(seed.Organization.Id, p.OrganizationId);
            Assert.Equal(ProjectStatus.Active, p.Status);
            Assert.Equal(seed.Manager.Id, Assert.Single(p.Members).UserId);
            Assert.Equal(DateTimeKind.Utc, p.CreatedAt.Kind);
        });
        var view = first.Value.Project.Value;
        var loaded = projects.Single(x => x.Id == view.ProjectId);
        Assert.Equal(first.Value.Project.Revision, ProjectRevision.ForProject(view with { CreatedAt = loaded.CreatedAt },
            db.Entry(loaded).Property<uint>("xmin").CurrentValue));
        Assert.Equal(view.CreatedAt, loaded.CreatedAt);
    }

    [PostgresFact]
    public async Task Failed_creator_insert_rolls_back_both_project_and_membership()
    {
        var seed = await SeedAsync();
        await using var db = fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_project_member_fixture() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Synthetic membership failure' USING ERRCODE='23514'; END $$;
            CREATE TRIGGER reject_project_member_fixture BEFORE INSERT ON project_members
              FOR EACH ROW EXECUTE FUNCTION reject_project_member_fixture();
            """);
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => Store().CreateAsync(seed.Actor, "Must roll back"));
            Assert.Empty(await db.Projects.ToListAsync());
            Assert.Empty(await db.ProjectMembers.ToListAsync());
            Assert.Single(await db.Users.ToListAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER reject_project_member_fixture ON project_members;
                DROP FUNCTION reject_project_member_fixture();
                """);
        }
    }

    [PostgresFact]
    public async Task Keys_required_name_status_and_deletion_constraints_are_enforced_by_postgresql()
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Site")).Value!;
        var id = created.Project.Value.ProjectId;
        await using var db = fixture.CreateContext();
        await PgError(PostgresErrorCodes.UniqueViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO project_members (project_id,user_id,joined_at) VALUES ({id},{seed.Manager.Id},{DateTime.UtcNow})"));
        await PgError(PostgresErrorCodes.ForeignKeyViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO project_members (project_id,user_id,joined_at) VALUES ({Guid.CreateVersion7()},{seed.Manager.Id},{DateTime.UtcNow})"));
        await PgError(PostgresErrorCodes.ForeignKeyViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO project_members (project_id,user_id,joined_at) VALUES ({id},{Guid.CreateVersion7()},{DateTime.UtcNow})"));
        await PgError(PostgresErrorCodes.ForeignKeyViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE projects SET organization_id={Guid.CreateVersion7()} WHERE project_id={id}"));
        await PgError(PostgresErrorCodes.NotNullViolation, () => db.Database.ExecuteSqlRawAsync("UPDATE projects SET name=NULL"));
        await PgError(PostgresErrorCodes.NotNullViolation, () => db.Database.ExecuteSqlRawAsync("UPDATE project_members SET joined_at=NULL"));
        await PgError(PostgresErrorCodes.CheckViolation, () => db.Database.ExecuteSqlRawAsync("UPDATE projects SET status='CANCELLED'"));
        await PgError(PostgresErrorCodes.CheckViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE projects SET project_id={Guid.Empty} WHERE project_id={id}"));
        foreach (var invalid in new[] { "", " Site", "Site\u3000", "A\tB", "A\u007FB", "A\u009FB" })
            await PgError(PostgresErrorCodes.CheckViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE projects SET name={invalid} WHERE project_id={id}"));
        await PgError(PostgresErrorCodes.StringDataRightTruncation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE projects SET name={new string('a', 201)} WHERE project_id={id}"));
        await PgError(PostgresErrorCodes.CharacterNotInRepertoire, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE projects SET name={"A\0B"} WHERE project_id={id}"));
        await PgError(PostgresErrorCodes.RestrictViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM projects WHERE project_id={id}"));
        await PgError(PostgresErrorCodes.RestrictViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM users WHERE user_id={seed.Manager.Id}"));
        await PgError(PostgresErrorCodes.RestrictViolation, () => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM organizations WHERE organization_id={seed.Organization.Id}"));
    }

    [PostgresFact]
    public async Task Store_rejects_cross_tenant_and_ineligible_candidates_without_changing_membership()
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Site")).Value!;
        var id = created.Project.Value.ProjectId;
        var otherOrganization = Organization.Create("Other", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
        await using (var db = fixture.CreateContext()) { db.Add(otherOrganization); await db.SaveChangesAsync(); }
        var other = await UserAsync(otherOrganization, RoleCodes.SiteEngineer);
        var inactive = await UserAsync(seed.Organization, RoleCodes.SiteEngineer, UserStatus.Inactive);
        var supplierOnly = await UserAsync(seed.Organization, RoleCodes.Supplier);
        var administratorOnly = await UserAsync(seed.Organization, RoleCodes.SystemAdministrator);
        foreach (var candidate in new[] { other.Id, inactive.Id, supplierOnly.Id, administratorOnly.Id, Guid.CreateVersion7() })
            Assert.Equal(ProjectFailure.NotFound, (await Store().AddMemberAsync(seed.Actor, id, candidate)).Failure);
        var foreignManager = await UserAsync(otherOrganization, RoleCodes.Manager);
        Assert.Equal(ProjectFailure.NotFound, (await Store().RenameAsync(
            new(foreignManager.Id, otherOrganization.Id), id, created.Project.Revision, "Leak")).Failure);
        Assert.Equal(ProjectFailure.Forbidden, (await Store().CreateAsync(new(other.Id, seed.Organization.Id), "Spoof")).Failure);
        Assert.Equal(ProjectFailure.Forbidden, (await Store().CreateAsync(new(seed.Manager.Id, null), "No organization")).Failure);
        await using var verify = fixture.CreateContext();
        Assert.Single(await verify.ProjectMembers.ToListAsync());
    }

    [PostgresFact]
    public async Task Invalid_actor_roles_organization_types_and_inactive_organization_cannot_create()
    {
        var seed = await SeedAsync();
        foreach (var role in new[] { RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer, RoleCodes.Supplier, RoleCodes.SystemAdministrator })
        {
            var user = await UserAsync(seed.Organization, role);
            Assert.Equal(ProjectFailure.Forbidden, (await Store().CreateAsync(new(user.Id, seed.Organization.Id), "Denied")).Failure);
        }
        var supplier = Organization.Create("Supplier", OrganizationType.Supplier, OrganizationStatus.Active, TimeProvider.System);
        await using (var db = fixture.CreateContext()) { db.Add(supplier); await db.SaveChangesAsync(); }
        var misplacedManager = await UserAsync(supplier, RoleCodes.Manager);
        Assert.Equal(ProjectFailure.Forbidden, (await Store().CreateAsync(new(misplacedManager.Id, supplier.Id), "Denied")).Failure);
        await using (var db = fixture.CreateContext())
        {
            var organization = await db.Organizations.SingleAsync(x => x.Id == seed.Organization.Id);
            organization.ChangeStatus(OrganizationStatus.Inactive);
            await db.SaveChangesAsync();
        }
        Assert.Equal(ProjectFailure.Forbidden, (await Store().CreateAsync(seed.Actor, "Denied")).Failure);
    }

    [PostgresFact]
    public async Task No_op_preserves_project_token_stale_rename_and_complete_are_rejected()
    {
        var seed = await SeedAsync();
        var store = Store();
        var created = (await store.CreateAsync(seed.Actor, "Site")).Value!;
        var id = created.Project.Value.ProjectId;
        var noOp = await store.RenameAsync(seed.Actor, id, created.Project.Revision, " Site ");
        Assert.Equal(created.Project.Revision, noOp.Value!.Project.Revision);
        var renamed = await store.RenameAsync(seed.Actor, id, created.Project.Revision, "Renamed");
        Assert.True(renamed.IsSuccess);
        Assert.NotEqual(created.Project.Revision, renamed.Value!.Project.Revision);
        Assert.Equal(ProjectFailure.StaleRevision, (await store.RenameAsync(seed.Actor, id, created.Project.Revision, "Stale")).Failure);
        Assert.Equal(ProjectFailure.StaleRevision, (await store.CompleteAsync(seed.Actor, id, created.Project.Revision)).Failure);
        var completed = await store.CompleteAsync(seed.Actor, id, renamed.Value.Project.Revision);
        Assert.Equal("COMPLETED", completed.Value!.Project.Value.Status);
        Assert.Equal(ProjectFailure.InvalidTransition, (await store.RenameAsync(seed.Actor, id, completed.Value.Project.Revision, "Forbidden")).Failure);
        Assert.Equal(ProjectFailure.InvalidTransition, (await store.CompleteAsync(seed.Actor, id, completed.Value.Project.Revision)).Failure);
        Assert.Equal(created.Project.Value.CreatedAt, completed.Value.Project.Value.CreatedAt);
        Assert.Equal(created.Project.Value.OrganizationId, completed.Value.Project.Value.OrganizationId);
    }

    [PostgresFact]
    public async Task Completed_membership_changes_and_manager_self_removal_preserve_org_authority()
    {
        var seed = await SeedAsync();
        var store = Store();
        var created = (await store.CreateAsync(seed.Actor, "Site")).Value!;
        var id = created.Project.Value.ProjectId;
        var completed = (await store.CompleteAsync(seed.Actor, id, created.Project.Revision)).Value!;
        var engineer = await UserAsync(seed.Organization, RoleCodes.SiteEngineer);
        var added = await store.AddMemberAsync(seed.Actor, id, engineer.Id);
        Assert.True(added.IsSuccess);
        Assert.True((await store.RemoveMemberAsync(seed.Actor, id, engineer.Id, added.Value!.Member!.Revision)).IsSuccess);
        Assert.True((await store.RemoveMemberAsync(seed.Actor, id, seed.Manager.Id, created.Member!.Revision)).IsSuccess);
        Assert.True((await store.AddMemberAsync(seed.Actor, id, engineer.Id)).IsSuccess);
        Assert.Equal(completed.Project.Revision, added.Value.Project.Revision); // Child mutations do not version the parent.
        await using var db = fixture.CreateContext();
        Assert.Equal(ProjectStatus.Completed, await db.Projects.Select(x => x.Status).SingleAsync());
        Assert.Single(await db.Users.Where(x => x.Id == seed.Manager.Id).ToListAsync());
    }

    [PostgresFact]
    public async Task Deactivation_retains_membership_and_explicit_removal_does_not_restore_on_reactivation()
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Site")).Value!;
        var engineer = await UserAsync(seed.Organization, RoleCodes.SiteEngineer);
        var added = (await Store().AddMemberAsync(seed.Actor, created.Project.Value.ProjectId, engineer.Id)).Value!;
        await ChangeStatus(engineer.Id, UserStatus.Inactive);
        await using (var verify = fixture.CreateContext())
            Assert.Equal(2, await verify.ProjectMembers.CountAsync());
        Assert.True((await Store().RemoveMemberAsync(seed.Actor, created.Project.Value.ProjectId, engineer.Id, added.Member!.Revision)).IsSuccess);
        await ChangeStatus(engineer.Id, UserStatus.Active);
        await using var after = fixture.CreateContext();
        Assert.False(await after.ProjectMembers.AnyAsync(x => x.UserId == engineer.Id));
    }

    [PostgresFact]
    public async Task Removed_and_readded_grants_reject_stale_member_tokens()
    {
        var seed = await SeedAsync();
        var store = Store();
        var created = (await store.CreateAsync(seed.Actor, "Site")).Value!;
        var id = created.Project.Value.ProjectId;
        var engineer = await UserAsync(seed.Organization, RoleCodes.SiteEngineer);
        var old = (await store.AddMemberAsync(seed.Actor, id, engineer.Id)).Value!.Member!;
        Assert.True((await store.RemoveMemberAsync(seed.Actor, id, engineer.Id, old.Revision)).IsSuccess);
        var current = (await store.AddMemberAsync(seed.Actor, id, engineer.Id)).Value!.Member!;
        Assert.NotEqual(old.Revision, current.Revision);
        Assert.Equal(ProjectFailure.StaleRevision, (await store.RemoveMemberAsync(seed.Actor, id, engineer.Id, old.Revision)).Failure);
        Assert.Equal(ProjectFailure.StaleRevision, (await store.RemoveMemberAsync(seed.Actor, id, engineer.Id, created.Project.Revision)).Failure);
        await using var db = fixture.CreateContext();
        Assert.True(await db.ProjectMembers.AnyAsync(x => x.UserId == engineer.Id));
    }

    [PostgresFact]
    public async Task Real_xmin_checks_protect_tracked_project_updates_and_membership_deletes()
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Site")).Value!;
        await using var first = fixture.CreateContext();
        await using var stale = fixture.CreateContext();
        var a = await first.Projects.SingleAsync();
        var b = await stale.Projects.SingleAsync();
        a.Rename("First"); b.Rename("Second");
        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
        stale.ChangeTracker.Clear();
        var oldMember = await stale.ProjectMembers.SingleAsync();
        var oldToken = created.Member!.Revision;
        Assert.True((await Store().RemoveMemberAsync(seed.Actor, a.Id, seed.Manager.Id, oldToken)).IsSuccess);
        Assert.True((await Store().AddMemberAsync(seed.Actor, a.Id, seed.Manager.Id)).IsSuccess);
        stale.Remove(oldMember);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Concurrent_same_revision_renames_duplicate_adds_and_removals_commit_once()
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Site")).Value!;
        var id = created.Project.Value.ProjectId;
        var results = await Race(
            () => Store().RenameAsync(seed.Actor, id, created.Project.Revision, "One"),
            () => Store().RenameAsync(seed.Actor, id, created.Project.Revision, "Two"));
        Assert.Single(results, x => x.IsSuccess);
        Assert.Single(results, x => x.Failure == ProjectFailure.StaleRevision);
        var user = await UserAsync(seed.Organization, RoleCodes.ProcurementOfficer);
        var added = await Race(() => Store().AddMemberAsync(seed.Actor, id, user.Id),
            () => Store().AddMemberAsync(seed.Actor, id, user.Id));
        Assert.Single(added, x => x.IsSuccess);
        Assert.Single(added, x => x.Failure == ProjectFailure.MemberExists);
        var revision = added.Single(x => x.IsSuccess).Value!.Member!.Revision;
        var removed = await Race(() => Store().RemoveMemberAsync(seed.Actor, id, user.Id, revision),
            () => Store().RemoveMemberAsync(seed.Actor, id, user.Id, revision));
        Assert.Single(removed, x => x.IsSuccess);
        Assert.Single(removed, x => x.Failure == ProjectFailure.NotFound);
    }

    [PostgresTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Eligibility_is_rechecked_after_waiting_for_identity_locks(bool revokeManager, bool removeRole)
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Site")).Value!;
        var target = await UserAsync(seed.Organization, RoleCodes.SiteEngineer);
        var blockedUser = revokeManager ? seed.Manager.Id : target.Id;
        await using var blocker = fixture.CreateContext();
        await using var transaction = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var user = await blocker.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == blockedUser);
        if (removeRole) user.RemoveRole(user.Roles.Single().RoleId);
        else user.ChangeStatus(UserStatus.Inactive);
        await blocker.SaveChangesAsync();
        var observer = new UserLockObserver(blockedUser);
        var pending = new PostgresProjectStore(new Factory(fixture.ConnectionString, observer), TimeProvider.System)
            .AddMemberAsync(seed.Actor, created.Project.Value.ProjectId, target.Id);
        await observer.Attempted.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(pending.IsCompleted);
        await transaction.CommitAsync();
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(revokeManager ? ProjectFailure.Forbidden : ProjectFailure.NotFound, result.Failure);
        await using var db = fixture.CreateContext();
        Assert.False(await db.ProjectMembers.AnyAsync(x => x.UserId == target.Id));
    }

    [PostgresFact]
    public async Task Upgrade_from_catalog_baseline_on_separate_owned_database_preserves_all_existing_slices()
    {
        var builder = IsolatedDatabaseGuard.Validate(fixture.ConnectionString);
        var name = "buildpro_test_projects_upgrade_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(fixture.ConnectionString);
        await admin.OpenAsync();
        await using (var ownership = new NpgsqlCommand("SELECT pg_get_userbyid(datdba)=current_user FROM pg_database WHERE datname=current_database()", admin))
            Assert.Equal(true, await ownership.ExecuteScalarAsync());
        // Identifier is generated here from a fixed safe prefix and hexadecimal UUID.
        await using (var create = new NpgsqlCommand("CREATE DATABASE \"" + name + "\"", admin))
            await create.ExecuteNonQueryAsync();
        try
        {
            builder.Database = name; builder.Pooling = false;
            IsolatedDatabaseGuard.Validate(builder.ConnectionString);
            await using var db = new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(builder.ConnectionString).Options);
            await db.Database.OpenConnectionAsync();
            Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT pg_get_userbyid(datdba)=current_user AS \"Value\" FROM pg_database WHERE datname=current_database()").SingleAsync());
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(Baseline);
            var organization = Organization.Create("Preserved buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
            var role = Role.Create(RoleCodes.Manager, "Manager");
            var user = User.CreateBusinessUser(organization, "Preserved Manager", "preserved@example.test", PostgresFixture.Hash, UserStatus.Active, TimeProvider.System);
            user.AssignRole(role, TimeProvider.System);
            var category = MaterialCategory.Create("Preserved category");
            var material = Material.Create(category.Id, "Preserved material", "unit", null);
            db.AddRange(organization, role, user, category, material);
            await db.SaveChangesAsync();
            var digest = RandomNumberGenerator.GetBytes(32);
            var authentication = new PostgresAuthenticationStore(new Factory(builder.ConnectionString),
                new BuildPro.IntegrationTests.Authentication.TestSessionClock(), new SessionPolicy());
            Assert.NotNull(await authentication.CreateAsync(new LoginAccount
            {
                User = new(user.Id, user.FullName, organization.Id, [RoleCodes.Manager]),
                PasswordHash = user.PasswordHash,
                Status = UserStatus.Active,
                OrganizationStatus = OrganizationStatus.Active
            }, digest, SessionTransport.MobileBearer, null, default));
            await migrator.MigrateAsync();
            await migrator.MigrateAsync();
            db.ChangeTracker.Clear();
            Assert.Equal(user.Id, await db.Users.Select(x => x.Id).SingleAsync());
            Assert.Equal(organization.Id, await db.Organizations.Select(x => x.Id).SingleAsync());
            Assert.Single(await db.UserRoles.ToListAsync());
            var preservedSession = await db.AuthenticationSessions.SingleAsync();
            Assert.True(CryptographicOperations.FixedTimeEquals(digest, preservedSession.TokenHash));
            Assert.Equal(material.Id, await db.Materials.Select(x => x.Id).SingleAsync());
            Assert.Equal(category.Id, await db.MaterialCategories.Select(x => x.Id).SingleAsync());
            Assert.Empty(await db.Projects.ToListAsync());
            Assert.Empty(await db.ProjectMembers.ToListAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        }
        finally
        {
            await using var drop = new NpgsqlCommand("DROP DATABASE \"" + name + "\"", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private PostgresProjectStore Store() => new(new Factory(fixture.ConnectionString), TimeProvider.System);

    [PostgresFact]
    public async Task Wrapped_storage_failure_is_unavailable_without_replaying_or_partial_creation()
    {
        var seed = await SeedAsync();
        var failure = new FailingProjectWrite();
        var store = new PostgresProjectStore(new Factory(fixture.ConnectionString, failure), TimeProvider.System);
        var result = await store.CreateAsync(seed.Actor, "Unavailable");
        Assert.Equal(ProjectFailure.Unavailable, result.Failure);
        Assert.Equal(1, failure.Attempts);
        await using var db = fixture.CreateContext();
        Assert.Empty(await db.Projects.ToListAsync());
        Assert.Empty(await db.ProjectMembers.ToListAsync());
    }

    [PostgresFact]
    public async Task EF_rejects_changes_to_persisted_ownership_and_event_timestamps()
    {
        var seed = await SeedAsync();
        var created = (await Store().CreateAsync(seed.Actor, "Immutable metadata")).Value!;
        foreach (var name in new[] { "OrganizationId", "CreatedAt", "JoinedAt" })
        {
            await using var db = fixture.CreateContext();
            var entry = name == "JoinedAt"
                ? db.Entry((object)await db.ProjectMembers.SingleAsync())
                : db.Entry((object)await db.Projects.SingleAsync());
            entry.Property(name).CurrentValue = name == "OrganizationId"
                ? (object)Guid.CreateVersion7() : DateTime.UtcNow.AddDays(1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using var after = fixture.CreateContext();
        var project = await after.Projects.SingleAsync();
        Assert.Equal(created.Project.Value.OrganizationId, project.OrganizationId);
        Assert.Equal(created.Project.Value.CreatedAt, project.CreatedAt);
        Assert.Equal(created.Member!.Value.JoinedAt, (await after.ProjectMembers.SingleAsync()).JoinedAt);
    }
    private async Task<(Organization Organization, User Manager, ProjectActor Actor)> SeedAsync()
    {
        var (organization, user, _) = await fixture.SeedAsync();
        return (organization, user, new(user.Id, organization.Id));
    }
    private async Task<User> UserAsync(Organization organization, string code, UserStatus status = UserStatus.Active)
    {
        await using var db = fixture.CreateContext();
        var role = await db.Roles.SingleOrDefaultAsync(x => x.Code == code) ?? Role.Create(code, code);
        var user = User.CreateBusinessUser(organization, "Eligible buyer", Guid.NewGuid().ToString("N") + "@example.test", PostgresFixture.Hash, status, TimeProvider.System);
        user.AssignRole(role, TimeProvider.System);
        db.Add(user); await db.SaveChangesAsync();
        return user;
    }
    private async Task ChangeStatus(Guid id, UserStatus status)
    {
        await using var db = fixture.CreateContext();
        var user = await db.Users.SingleAsync(x => x.Id == id);
        user.ChangeStatus(status); await db.SaveChangesAsync();
    }
    private static async Task PgError(string state, Func<Task<int>> command)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(command);
        Assert.Equal(state, error.SqlState);
    }
    private static async Task<ProjectResult[]> Race(Func<Task<ProjectResult>> first, Func<Task<ProjectResult>> second)
    {
        using var barrier = new Barrier(2);
        async Task<ProjectResult> Start(Func<Task<ProjectResult>> action)
        {
            Assert.True(await Task.Run(() => barrier.SignalAndWait(TimeSpan.FromSeconds(15))));
            return await action();
        }
        return await Task.WhenAll(Start(first), Start(second));
    }
    private sealed class Factory(string connection, DbCommandInterceptor? interceptor = null) : IDbContextFactory<BuildProDbContext>
    {
        public BuildProDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            return new(options.Options);
        }
        public Task<BuildProDbContext> CreateDbContextAsync(CancellationToken ct = default) => Task.FromResult(CreateDbContext());
    }
    private sealed class UserLockObserver(Guid target) : DbCommandInterceptor
    {
        public TaskCompletionSource Attempted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM users", StringComparison.Ordinal)
                && command.CommandText.Contains("FOR SHARE", StringComparison.Ordinal)
                && command.Parameters.Cast<DbParameter>().Any(x => x.Value is Guid id && id == target))
                Attempted.TrySetResult();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailingProjectWrite : DbCommandInterceptor
    {
        public int Attempts { get; private set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO projects", StringComparison.Ordinal))
            {
                Attempts++;
                throw new NpgsqlException("Synthetic Project storage outage.", new TimeoutException());
            }
            return ValueTask.FromResult(result);
        }
    }
}
