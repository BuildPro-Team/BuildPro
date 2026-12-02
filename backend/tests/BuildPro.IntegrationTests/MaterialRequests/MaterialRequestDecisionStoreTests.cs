using System.Data;
using System.Data.Common;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.MaterialRequests;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace BuildPro.IntegrationTests.MaterialRequests;

[Collection("PostgreSQL")]
public sealed class MaterialRequestDecisionStoreTests(DecisionPostgresFixture fixture) : IClassFixture<DecisionPostgresFixture>
{
    private readonly DecisionClock _clock = new();
    private PostgresMaterialRequestStore Store => new(new DecisionPostgresFixture.Factory(fixture), _clock);
    private PostgresMaterialRequestQueries Queries => new(new DecisionPostgresFixture.Factory(fixture));
    private sealed record Scenario(Project Project, User Manager, User Engineer, User Peer, User ForeignManager, MaterialRequest Request);

    [PostgresFact]
    public async Task Committed_decisions_round_trip_and_history_is_paginated_and_resource_scoped()
    {
        var data = await SeedAsync();
        var revision = await RevisionAsync(data);
        var empty = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 1, 25, default);
        Assert.Equal(new MaterialRequestPageMetadata(1, 25, 0, 0), empty.Value!.Page);
        Assert.Empty(empty.Value.Data);
        Assert.Equal(new MaterialRequestError(MaterialRequestErrorKind.InvalidRequest, "page"),
            (await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, int.MaxValue, 25, default)).Error);
        var returned = await DecideAsync(data, revision, MaterialRequestDecisionKind.ModificationRequested, "  Check quantity  ");
        Assert.True(returned.IsSuccess);
        Assert.Equal("MODIFICATION_REQUESTED", returned.Value!.Value.Status);
        Assert.NotEqual(revision, returned.Value.Revision);

        var submitted = await Store.SubmitAsync(Actor(data.Engineer), data.Request.Id, returned.Value.Revision, default);
        Assert.True(submitted.IsSuccess);
        _clock.Advance();
        var approved = await DecideAsync(data, submitted.Value!.Revision);
        Assert.True(approved.IsSuccess);
        Assert.Equal("APPROVED", approved.Value!.Value.Status);
        Assert.Equal(approved.Value.Revision, await RevisionAsync(data));

        var manager = await Queries.HistoryAsync(Actor(data.Manager), data.Request.Id, 1, 1, default);
        var older = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 2, 1, default);
        Assert.True(manager.IsSuccess);
        Assert.True(older.IsSuccess);
        Assert.Equal(new MaterialRequestPageMetadata(1, 1, 2, 2), manager.Value!.Page);
        Assert.Equal(new MaterialRequestPageMetadata(2, 1, 2, 2), older.Value!.Page);
        var final = Assert.Single(manager.Value.Data);
        var earlier = Assert.Single(older.Value.Data);
        Assert.Equal(data.Request.Id, final.MaterialRequestId);
        Assert.Equal(data.Manager.Id, final.DecidedByUserId);
        Assert.Equal(7, final.Id.Version);
        Assert.NotEqual(earlier.Id, final.Id);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, final.DecidedAt);
        Assert.Equal(DateTimeKind.Utc, final.DecidedAt.Kind);
        Assert.Equal(MaterialRequestDecisionKind.Approved, final.Kind);
        Assert.Null(final.Comments);
        Assert.Equal(MaterialRequestDecisionKind.ModificationRequested, earlier.Kind);
        Assert.Equal("Check quantity", earlier.Comments);

        Assert.True((await Queries.DetailAsync(Actor(data.Peer), data.Request.Id, default)).IsSuccess);
        foreach (var denied in new[] { data.Peer, data.ForeignManager })
        {
            var history = await Queries.HistoryAsync(Actor(denied), data.Request.Id, 1, 25, default);
            Assert.Equal(MaterialRequestErrorKind.NotFound, history.Error?.Kind);
            Assert.Null(history.Value);
        }
        Assert.Equal(MaterialRequestErrorKind.InvalidTransition, (await DecideAsync(data, approved.Value.Revision)).Error?.Kind);
        Assert.Equal(MaterialRequestErrorKind.InvalidTransition,
            (await Store.UpdateHeaderAsync(Actor(data.Engineer), data.Request.Id, approved.Value.Revision, new(null), default)).Error?.Kind);

        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.Include(x => x.Members).SingleAsync(x => x.Id == data.Project.Id);
            db.ProjectMembers.Remove(project.RemoveMember(data.Engineer.Id));
            await db.SaveChangesAsync();
        }
        Assert.Equal(MaterialRequestErrorKind.NotFound,
            (await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 1, 25, default)).Error?.Kind);
    }

    [PostgresFact]
    public async Task Decision_policy_rejects_self_decisions_and_missing_reasons()
    {
        var data = await SeedAsync();
        var revision = await RevisionAsync(data);
        foreach (var kind in new[] { MaterialRequestDecisionKind.Rejected, MaterialRequestDecisionKind.ModificationRequested })
            Assert.Equal(new MaterialRequestError(MaterialRequestErrorKind.Validation, "comments"),
                (await DecideAsync(data, revision, kind, " \t ")).Error);
        Assert.Equal(new MaterialRequestError(MaterialRequestErrorKind.Validation, "comments"),
            (await DecideAsync(data, revision, comments: new string('x', 2001))).Error);
        Assert.Equal(MaterialRequestErrorKind.InvalidRequest, (await DecideAsync(data, "*")).Error?.Kind);
        Assert.Equal(MaterialRequestErrorKind.Forbidden,
            (await Store.DecideAsync(Actor(data.Engineer), data.Request.Id, revision, MaterialRequestDecisionKind.Approved, null, default)).Error?.Kind);
        Assert.Equal(MaterialRequestErrorKind.NotFound,
            (await Store.DecideAsync(Actor(data.ForeignManager), data.Request.Id, revision, MaterialRequestDecisionKind.Approved, null, default)).Error?.Kind);

        await using (var db = fixture.CreateContext())
        {
            var originator = await db.Users.Include(x => x.Roles).SingleAsync(x => x.Id == data.Engineer.Id);
            originator.AssignRole(await db.Roles.SingleAsync(x => x.Code == RoleCodes.Manager), _clock);
            await db.SaveChangesAsync();
        }
        Assert.Equal(MaterialRequestErrorKind.Forbidden,
            (await Store.DecideAsync(Actor(data.Engineer), data.Request.Id, revision, MaterialRequestDecisionKind.Approved, null, default)).Error?.Kind);

        Assert.Equal(revision, await RevisionAsync(data));
        await AssertStateAsync(data, MaterialRequestStatus.PendingApproval, 0);
    }

    [PostgresFact]
    public async Task Decision_comment_limits_count_unicode_scalars_and_do_not_change_the_revision_on_failure()
    {
        var data = await SeedAsync();
        var revision = await RevisionAsync(data);
        var atLimit = string.Concat(Enumerable.Repeat("🌍", 2000));
        foreach (var invalid in new[] { atLimit + "x", "bad\0reason", "\ud800" })
            Assert.Equal(new MaterialRequestError(MaterialRequestErrorKind.Validation, "comments"),
                (await DecideAsync(data, revision, MaterialRequestDecisionKind.Rejected, invalid)).Error);
        Assert.Equal(revision, await RevisionAsync(data));
        await AssertStateAsync(data, MaterialRequestStatus.PendingApproval, 0);

        var result = await DecideAsync(data, revision, MaterialRequestDecisionKind.Rejected,
            "\u0085" + atLimit + "\u3000");
        Assert.True(result.IsSuccess);
        var history = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 1, 25, default);
        Assert.Equal(atLimit, Assert.Single(history.Value!.Data).Comments);
    }

    [PostgresFact]
    public async Task A_decision_waiting_on_the_project_rechecks_eligibility_after_completion()
    {
        var data = await SeedAsync();
        var revision = await RevisionAsync(data);
        await using var db = fixture.CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var project = await db.Projects.SingleAsync(x => x.Id == data.Project.Id);
        project.Complete();
        await db.SaveChangesAsync();

        var queued = DecideAsync(data, revision);
        await WaitForLockWaitersAsync(1);
        await transaction.CommitAsync();

        Assert.Equal(MaterialRequestErrorKind.InvalidTransition, (await queued).Error?.Kind);
        Assert.Equal(revision, await RevisionAsync(data));
        await AssertStateAsync(data, MaterialRequestStatus.PendingApproval, 0);
    }

    [PostgresFact]
    public async Task Reject_is_terminal_and_preserves_reason()
    {
        var data = await SeedAsync();
        var result = await DecideAsync(data, await RevisionAsync(data), MaterialRequestDecisionKind.Rejected, "Wrong specification");
        Assert.True(result.IsSuccess);
        Assert.Equal(MaterialRequestErrorKind.InvalidTransition,
            (await Store.SubmitAsync(Actor(data.Engineer), data.Request.Id, result.Value!.Revision, default)).Error?.Kind);
        await AssertStateAsync(data, MaterialRequestStatus.Rejected, 1);
        var history = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 1, 25, default);
        Assert.Equal("Wrong specification", Assert.Single(history.Value!.Data).Comments);
    }

    [PostgresFact]
    public async Task History_paginates_timestamp_ties_by_descending_decision_id()
    {
        var data = await SeedAsync();
        var returned = await DecideAsync(data, await RevisionAsync(data),
            MaterialRequestDecisionKind.ModificationRequested, "Check quantity");
        Assert.True(returned.IsSuccess);
        var submitted = await Store.SubmitAsync(Actor(data.Engineer), data.Request.Id, returned.Value!.Revision, default);
        Assert.True(submitted.IsSuccess);
        Assert.True((await DecideAsync(data, submitted.Value!.Revision)).IsSuccess);

        var first = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 1, 1, default);
        var second = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 2, 1, default);
        var beyond = await Queries.HistoryAsync(Actor(data.Engineer), data.Request.Id, 3, 1, default);
        var later = Assert.Single(first.Value!.Data);
        var earlier = Assert.Single(second.Value!.Data);
        Assert.Equal(later.DecidedAt, earlier.DecidedAt);
        Assert.True(later.Id.CompareTo(earlier.Id) > 0);
        Assert.Empty(beyond.Value!.Data);
        Assert.Equal(new MaterialRequestPageMetadata(3, 1, 2, 2), beyond.Value.Page);
    }

    [PostgresFact]
    public async Task A_revision_for_a_different_pending_request_cannot_authorize_a_decision()
    {
        var source = await SeedAsync();
        var target = await SeedAsync();
        var tag = await RevisionAsync(source);
        var current = await RevisionAsync(target);

        var result = await DecideAsync(target, tag);

        Assert.Equal(MaterialRequestErrorKind.StaleRevision, result.Error?.Kind);
        Assert.Equal(current, await RevisionAsync(target));
        await AssertStateAsync(source, MaterialRequestStatus.PendingApproval, 0);
        await AssertStateAsync(target, MaterialRequestStatus.PendingApproval, 0);
    }

    [PostgresFact]
    public async Task Approval_migration_preserves_existing_requests_revisions_and_decisions_on_reapply()
    {
        var upgrade = new DecisionPostgresFixture();
        try
        {
            Scenario? existing = null;
            string? before = null;
            await upgrade.InitializeAsync(async db =>
            {
                existing = await SeedAsync(db, beforeTaskMigration: true);
                var request = existing.Request;
                var item = Assert.Single(request.Items);
                var requestVersion = await db.Database.SqlQuery<long>(
                    $"SELECT xmin::text::bigint AS \"Value\" FROM material_requests WHERE material_request_id = {request.Id}").SingleAsync();
                var itemVersion = await db.Database.SqlQuery<long>(
                    $"SELECT xmin::text::bigint AS \"Value\" FROM material_request_items WHERE material_request_item_id = {item.Id}").SingleAsync();
                var line = new MaterialRequestItemView(item.Id, item.MaterialId, "Fixture cement",
                    RequestedQuantity.FromStored(item.RequestedQuantity).ToString(), item.Unit, item.Specification);
                var header = new MaterialRequestView(request.Id, request.ProjectId, request.RequestedByUserId, existing.Engineer.FullName,
                    MaterialRequestStatusCodes.ToCode(request.Status), request.RequiredDate, request.CreatedAt, [line], null);
                before = MaterialRequestRevision.For(header, (uint)requestVersion, [new(line, (uint)itemVersion)]);
            });

            Assert.NotNull(existing);
            Assert.NotNull(before);
            var factory = new DecisionPostgresFixture.Factory(upgrade);
            var queries = new PostgresMaterialRequestQueries(factory);
            var detail = await queries.DetailAsync(Actor(existing.Engineer), existing.Request.Id, default);
            Assert.Equal(before, detail.Value!.Revision);
            Assert.Equal("PENDING_APPROVAL", detail.Value.Value.Status);
            Assert.Single(detail.Value.Value.Items);
            var store = new PostgresMaterialRequestStore(factory, _clock);
            Assert.True((await store.DecideAsync(Actor(existing.Manager), existing.Request.Id, before,
                MaterialRequestDecisionKind.Approved, null, default)).IsSuccess);

            await using (var db = upgrade.CreateContext())
            {
                await db.Database.MigrateAsync();
                Assert.False(db.Database.HasPendingModelChanges());
                // The upgrade fixture is disposable. Keep the approval history under test
                // while removing the synthetic inbox records produced by this decision.
                await db.Database.ExecuteSqlRawAsync("TRUNCATE notification_links, notifications");
                var migrator = db.GetService<IMigrator>();
                await migrator.MigrateAsync("20261123165723_AddMaterialRequestDecisions");
                var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
                var rollback = await Assert.ThrowsAsync<PostgresException>(() =>
                    migrator.MigrateAsync("20261119140000_AddSupplierCatalog"));
                Assert.Equal(PostgresErrorCodes.RaiseException, rollback.SqlState);
                Assert.Equal(pending, await db.Database.GetPendingMigrationsAsync());
                await migrator.MigrateAsync();
            }
            var history = await queries.HistoryAsync(Actor(existing.Engineer), existing.Request.Id, 1, 25, default);
            Assert.Equal(MaterialRequestDecisionKind.Approved, Assert.Single(history.Value!.Data).Kind);
        }
        finally
        {
            await upgrade.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Decision_table_checks_vocabulary_and_restricts_deletion_of_the_audit_actor()
    {
        var data = await SeedAsync();
        Assert.True((await DecideAsync(data, await RevisionAsync(data))).IsSuccess);
        await using var db = fixture.CreateContext();
        const string invalidDecision = "PENDING_APPROVAL";
        var vocabulary = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE material_request_decisions SET decision = {invalidDecision} WHERE material_request_id = {data.Request.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, vocabulary.SqlState);
        Assert.Equal("ck_material_request_decisions_decision", vocabulary.ConstraintName);

        var absentRequest = Guid.CreateVersion7();
        var request = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE material_request_decisions SET material_request_id = {absentRequest} WHERE material_request_id = {data.Request.Id}"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, request.SqlState);
        Assert.Equal("fk_material_request_decisions_requests", request.ConstraintName);

        var manager = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == data.Manager.Id);
        manager.RemoveRole(Assert.Single(manager.Roles).RoleId);
        await db.SaveChangesAsync();
        var actor = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM users WHERE user_id = {data.Manager.Id}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, actor.SqlState);
        Assert.Equal("fk_material_request_decisions_users", actor.ConstraintName);
        await AssertStateAsync(data, MaterialRequestStatus.Approved, 1);
    }

    [PostgresFact]
    public async Task Simultaneous_approvals_commit_exactly_one_decision_and_reject_the_stale_tag()
    {
        var data = await SeedAsync();
        var tag = await RevisionAsync(data);
        await using var gate = fixture.CreateContext();
        await using var transaction = await LockRequestAsync(gate, data.Request.Id);
        var first = DecideAsync(data, tag);
        var second = DecideAsync(data, tag);
        await WaitForLockWaitersAsync(2);
        await transaction.CommitAsync();

        var outcomes = await Task.WhenAll(first, second);
        var winner = Assert.Single(outcomes, x => x.IsSuccess);
        var loser = Assert.Single(outcomes, x => !x.IsSuccess);
        Assert.Equal(MaterialRequestErrorKind.StaleRevision, loser.Error!.Kind);
        Assert.Equal(winner.Value!.Revision, await RevisionAsync(data));
        await AssertStateAsync(data, MaterialRequestStatus.Approved, 1);
    }

    [PostgresFact]
    public async Task Concurrent_submission_cannot_let_a_manager_decide_an_unreviewed_draft_revision()
    {
        var data = await SeedAsync(pending: false);
        var draftTag = await RevisionAsync(data);
        await using var gate = fixture.CreateContext();
        await using var transaction = await LockRequestAsync(gate, data.Request.Id);
        var submission = Store.SubmitAsync(Actor(data.Engineer), data.Request.Id, draftTag, default);
        var approval = DecideAsync(data, draftTag);
        await WaitForLockWaitersAsync(2);
        await transaction.CommitAsync();

        Assert.True((await submission).IsSuccess);
        Assert.Contains((await approval).Error!.Kind, new[] { MaterialRequestErrorKind.StaleRevision, MaterialRequestErrorKind.InvalidTransition });
        await AssertStateAsync(data, MaterialRequestStatus.PendingApproval, 0);
    }

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_manager_waiting_on_identity_locks_cannot_decide_after_revocation_or_deactivation(bool deactivate)
    {
        var data = await SeedAsync();
        var tag = await RevisionAsync(data);
        await using var db = fixture.CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var manager = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == data.Manager.Id);
        if (deactivate)
            manager.ChangeStatus(UserStatus.Inactive);
        else
            manager.RemoveRole(Assert.Single(manager.Roles).RoleId);
        await db.SaveChangesAsync();

        var queued = DecideAsync(data, tag);
        await WaitForLockWaitersAsync(1);
        await transaction.CommitAsync();
        Assert.Equal(MaterialRequestErrorKind.NotFound, (await queued).Error?.Kind);
        await AssertStateAsync(data, MaterialRequestStatus.PendingApproval, 0);
    }

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Storage_failure_or_cancellation_after_save_rolls_back_status_and_history(bool cancel)
    {
        var data = await SeedAsync();
        var tag = await RevisionAsync(data);
        using var cancellation = new CancellationTokenSource();
        var failure = new InterruptAfterSave(data.Request.Id, cancel ? cancellation : null);
        var store = new PostgresMaterialRequestStore(new DecisionPostgresFixture.Factory(fixture, failure), _clock);
        var decision = store.DecideAsync(Actor(data.Manager), data.Request.Id, tag,
            MaterialRequestDecisionKind.Approved, null, cancellation.Token);
        if (cancel)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => decision);
        else
            Assert.Equal(MaterialRequestErrorKind.Unavailable, (await decision).Error?.Kind);
        Assert.True(failure.ObservedUncommittedWrites);
        await AssertStateAsync(data, MaterialRequestStatus.PendingApproval, 0);
        Assert.Equal(tag, await RevisionAsync(data));

        Assert.True((await DecideAsync(data, tag)).IsSuccess);
        await AssertStateAsync(data, MaterialRequestStatus.Approved, 1);
    }

    [PostgresFact]
    public async Task Runtime_grants_allow_decision_and_history_but_prevent_history_mutation()
    {
        var data = await SeedAsync();
        var tag = await RevisionAsync(data);
        await using var connection = await fixture.Target.OpenAsync();
        var role = $"decision_runtime_{Guid.NewGuid():N}";
        await using (var setup = await connection.BeginTransactionAsync())
        {
            // PostgreSQL row locks require UPDATE as well as SELECT on the locked tables.
            await ExecuteAsync($"""
                CREATE ROLE "{role}" NOLOGIN;
                GRANT "{role}" TO CURRENT_USER WITH SET TRUE;
                GRANT SELECT, UPDATE ON organizations, users, projects, material_requests TO "{role}";
                GRANT SELECT ON user_roles, roles, project_members, materials, material_request_items TO "{role}";
                GRANT SELECT, INSERT ON material_request_decisions, notification_links, notifications TO "{role}";
                GRANT UPDATE (is_read) ON notifications TO "{role}";
                """, setup);
            await setup.CommitAsync();
        }
        try
        {
            var runtime = new DecisionPostgresFixture.Factory(fixture, new DatabaseRole(role));
            var store = new PostgresMaterialRequestStore(runtime, _clock);
            var reads = new PostgresMaterialRequestQueries(runtime);
            var result = await store.DecideAsync(Actor(data.Manager), data.Request.Id, tag,
                MaterialRequestDecisionKind.Approved, null, default);
            Assert.True(result.IsSuccess);
            var history = await reads.HistoryAsync(Actor(data.Engineer), data.Request.Id, 1, 25, default);
            Assert.True(history.IsSuccess);
            Assert.Equal(MaterialRequestDecisionKind.Approved, Assert.Single(history.Value!.Data).Kind);

            await using var transaction = await connection.BeginTransactionAsync();
            await ExecuteAsync($"""SET LOCAL ROLE "{role}" """, transaction);
            foreach (var statement in new[]
            {
                "UPDATE material_request_decisions SET comments = NULL",
                "DELETE FROM material_request_decisions",
                "TRUNCATE material_request_decisions",
                "UPDATE notifications SET content = 'changed'",
                "DELETE FROM notifications",
                "UPDATE notification_links SET resource_id = notification_id"
            })
            {
                await transaction.SaveAsync("privilege_probe");
                var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(statement, transaction));
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
                await transaction.RollbackAsync("privilege_probe");
                await transaction.ReleaseAsync("privilege_probe");
            }
            await transaction.RollbackAsync();
            await AssertStateAsync(data, MaterialRequestStatus.Approved, 1);
        }
        finally
        {
            // The generated role belongs only to this test and has grants only in the disposable database.
            await ExecuteAsync($"""
                REVOKE ALL PRIVILEGES ON ALL TABLES IN SCHEMA public FROM "{role}";
                DROP ROLE "{role}";
                """);
        }

        async Task ExecuteAsync(string sql, NpgsqlTransaction? transaction = null)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }
    }

    private Task<MaterialRequestOutcome<VersionedMaterialRequest>> DecideAsync(Scenario data, string tag,
        MaterialRequestDecisionKind kind = MaterialRequestDecisionKind.Approved, string? comments = null) =>
        Store.DecideAsync(Actor(data.Manager), data.Request.Id, tag, kind, comments, default);

    private async Task<string> RevisionAsync(Scenario data)
    {
        var result = await Queries.DetailAsync(Actor(data.Engineer), data.Request.Id, default);
        Assert.True(result.IsSuccess);
        return result.Value!.Revision;
    }

    private async Task<Scenario> SeedAsync(bool pending = true)
    {
        await using var db = fixture.CreateContext();
        return await SeedAsync(db, pending);
    }

    private async Task<Scenario> SeedAsync(BuildProDbContext db, bool pending = true, bool beforeTaskMigration = false)
    {
        var organization = Organization.Create("Approval fixture buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, _clock);
        var foreign = Organization.Create("Approval fixture other tenant", OrganizationType.ConstructionCompany, OrganizationStatus.Active, _clock);
        var managerRole = await RoleAsync(RoleCodes.Manager);
        var engineerRole = await RoleAsync(RoleCodes.SiteEngineer);
        var creator = CreateUser(organization, managerRole);
        var manager = CreateUser(organization, managerRole);
        var engineer = CreateUser(organization, engineerRole);
        var peer = CreateUser(organization, engineerRole);
        var foreignManager = CreateUser(foreign, managerRole);
        var project = Project.Create(organization, creator, "Decision fixture", _clock);
        project.AddMember(engineer, _clock);
        project.AddMember(peer, _clock);
        var catalog = MaterialCategory.Create("Decision fixture " + Guid.NewGuid().ToString("N"));
        var material = Material.Create(catalog.Id, "Fixture cement", "bag", null);
        var request = MaterialRequest.Create(project.Id, engineer.Id, null, _clock);
        request.AddItem(material, RequestedQuantity.FromStored(1m), null);
        if (pending) request.Submit();
        db.AddRange(organization, foreign, creator, manager, engineer, peer, foreignManager, project, catalog, material);
        if (!beforeTaskMigration) db.Add(request);
        await db.SaveChangesAsync();
        if (beforeTaskMigration)
        {
            var line = Assert.Single(request.Items);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO material_requests (material_request_id, project_id, requested_by_user_id, status, created_at)
                VALUES ({request.Id}, {request.ProjectId}, {request.RequestedByUserId}, {MaterialRequestStatusCodes.ToCode(request.Status)}, {request.CreatedAt})
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit)
                VALUES ({line.Id}, {request.Id}, {line.MaterialId}, {line.RequestedQuantity}, {line.Unit})
                """);
        }
        return new(project, manager, engineer, peer, foreignManager, request);

        async Task<Role> RoleAsync(string code) =>
            await db.Roles.SingleOrDefaultAsync(x => x.Code == code) ?? Role.Create(code, code);

        User CreateUser(Organization tenant, Role role)
        {
            var user = User.CreateBusinessUser(tenant, "Approval fixture account", Guid.NewGuid().ToString("N") + "@example.test",
                PostgresFixture.Hash, UserStatus.Active, _clock);
            user.AssignRole(role, _clock);
            return user;
        }
    }

    private async Task AssertStateAsync(Scenario data, MaterialRequestStatus status, int decisionCount)
    {
        await using var db = fixture.CreateContext();
        Assert.Equal(status, await db.MaterialRequests.Where(x => x.Id == data.Request.Id).Select(x => x.Status).SingleAsync());
        Assert.Equal(decisionCount, await db.Set<MaterialRequestDecision>().CountAsync(x => x.MaterialRequestId == data.Request.Id));
    }

    private static MaterialRequestActor Actor(User user) => new(user.Id, user.OrganizationId);

    private static async Task<IDbContextTransaction> LockRequestAsync(BuildProDbContext db, Guid requestId)
    {
        var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await db.Database.SqlQuery<Guid>(
            $"SELECT material_request_id AS \"Value\" FROM material_requests WHERE material_request_id = {requestId} FOR UPDATE").ToListAsync();
        return transaction;
    }

    private async Task WaitForLockWaitersAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand("""
            SELECT count(*) FROM pg_stat_activity WHERE datname = current_database()
            AND wait_event_type = 'Lock' AND pid <> pg_backend_pid()
            """, connection);
        while ((long)(await command.ExecuteScalarAsync(timeout.Token))! < count)
            await Task.Delay(25, timeout.Token);
    }

    private sealed class DecisionClock : TimeProvider
    {
        private DateTimeOffset _time = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _time;
        public void Advance() => _time = _time.AddSeconds(1);
    }

    private sealed class DatabaseRole(string role) : DbConnectionInterceptor
    {
        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData data,
            CancellationToken ct = default)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"""SET ROLE "{role}" """;
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class InterruptAfterSave(Guid requestId, CancellationTokenSource? cancellation) : SaveChangesInterceptor
    {
        public bool ObservedUncommittedWrites { get; private set; }

        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data, int result, CancellationToken ct = default)
        {
            var db = (BuildProDbContext)data.Context!;
            var state = await db.MaterialRequests.AsNoTracking().Where(x => x.Id == requestId).Select(x => x.Status).SingleAsync(ct);
            var history = await db.Set<MaterialRequestDecision>().AsNoTracking().CountAsync(x => x.MaterialRequestId == requestId, ct);
            ObservedUncommittedWrites = state == MaterialRequestStatus.Approved && history == 1;
            if (cancellation is null)
                throw new NpgsqlException("Synthetic storage failure after both writes.");
            cancellation.Cancel();
            return result;
        }
    }
}
