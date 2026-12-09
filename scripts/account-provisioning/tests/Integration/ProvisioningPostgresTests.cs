using System.Data.Common;
using System.Security.Cryptography;
using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildPro.AccountProvisioning.Tests.Integration;

/// <summary>
/// PREPARED, NOT EXECUTED in this change: these tests run only when a disposable PostgreSQL 18 database is
/// separately verified and authorized (see <see cref="ProvisioningPostgresFactAttribute"/>).
/// </summary>
[Collection(ProvisioningPostgresCollection.Name)]
public sealed class ProvisioningPostgresTests(ProvisioningPostgresFixture fixture) : IAsyncLifetime, IDisposable
{
    private const string OtherPassword = "Distinct-Granite-Meadow-8812";
    private static readonly TimeProvider Clock = TimeProvider.System;
    private static readonly PasswordHashingService Hasher = new();
    private static readonly PasswordHash SeedHash = Hasher.Hash("Seeded-Account-Passphrase-31");
    private readonly TempDirectory _temp = new();
    private readonly List<OperatorAuditLog> _logs = [];

    public async Task InitializeAsync()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ProvisioningPostgresFactAttribute.Variable)))
            await fixture.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        foreach (var log in _logs) log.Dispose();
        _temp.Dispose();
    }

    private (ProvisioningCommands Commands, OperatorAuditLog Audit) Tool(Func<BuildProDbContext>? contexts = null,
        params string[] secrets)
    {
        var audit = new OperatorAuditLog(_temp.Child("audit-" + Guid.NewGuid().ToString("N")), null, Clock);
        audit.Open();
        _logs.Add(audit);
        var console = new FakeConsole();
        foreach (var secret in secrets) console.Secret(secret);
        for (var i = 0; i < 4; i++) console.Line(Manifests.Label);
        return (new ProvisioningCommands(contexts ?? (() => fixture.CreateContext()), Hasher, Clock, audit,
            Manifests.Context(), new CredentialInput(console)), audit);
    }

    private static string[] Twice(string password) => [password, password];

    private async Task<Organization> OrganizationAsync(OrganizationType type, OrganizationStatus status = OrganizationStatus.Active)
    {
        var organization = Organization.Create($"Org {Guid.NewGuid():N}"[..12], type, status, Clock);
        await using var db = fixture.CreateContext();
        db.Add(organization);
        await db.SaveChangesAsync();
        return organization;
    }

    private async Task<User> UserAsync(Organization organization, string email, params string[] roles)
    {
        await using var db = fixture.CreateContext();
        var tracked = await db.Organizations.SingleAsync(o => o.Id == organization.Id);
        var user = User.CreateBusinessUser(tracked, "Seeded Person", email, SeedHash, UserStatus.Active, Clock);
        foreach (var role in await db.Roles.Where(r => roles.Contains(r.Code)).ToListAsync()) user.AssignRole(role, Clock);
        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<User> AdministratorAsync()
    {
        await using var db = fixture.CreateContext();
        var role = await db.Roles.SingleAsync(r => r.Code == RoleCodes.SystemAdministrator);
        var admin = User.CreatePlatformAdministrator("Platform Admin", "admin@pilot.example", SeedHash, UserStatus.Active, role, Clock);
        db.Add(admin);
        await db.SaveChangesAsync();
        return admin;
    }

    private async Task<User> ReloadAsync(Guid id)
    {
        await using var db = fixture.CreateContext();
        return await db.Users.AsNoTracking().Include(u => u.Roles).ThenInclude(r => r.Role).SingleAsync(u => u.Id == id);
    }

    private async Task LoginAsync(User user)
    {
        var store = new PostgresAuthenticationStore(fixture, new PostgresSessionClock(fixture), new SessionPolicy());
        var account = await store.FindAccountAsync(user.Email, default) ?? throw new InvalidOperationException("Account missing.");
        Assert.NotNull(await store.CreateAsync(account, SHA256.HashData(RandomNumberGenerator.GetBytes(32)),
            SessionTransport.MobileBearer, null, default));
    }

    private async Task<int> ActiveSessionsAsync(Guid userId)
    {
        await using var db = fixture.CreateContext();
        return await db.AuthenticationSessions.CountAsync(s => s.UserId == userId && s.RevokedAt == null);
    }

    private static string[] Codes(User user) => user.Roles.Select(r => r.Role.Code).Order(StringComparer.Ordinal).ToArray();

    [ProvisioningPostgresFact]
    public async Task Creates_construction_and_supplier_organizations()
    {
        await using (var setup = fixture.CreateContext())
        {
            setup.Roles.RemoveRange(await setup.Roles.Where(role => role.Code == RoleCodes.SiteEngineer
                || role.Code == RoleCodes.Supplier || role.Code == RoleCodes.SystemAdministrator).ToListAsync());
            await setup.SaveChangesAsync();
        }

        var (initializer, roleAudit) = Tool();
        await initializer.InitializeBusinessRolesAsync(default);
        await using var db = fixture.CreateContext();
        Assert.True(await BusinessRoleCatalog.IsCompleteAsync(db, default));
        var roleIds = await db.Roles.OrderBy(role => role.Code).Select(role => role.Id).ToListAsync();
        Assert.Equal(4, roleIds.Count);

        await initializer.InitializeBusinessRolesAsync(default);
        Assert.Equal(roleIds, await db.Roles.OrderBy(role => role.Code).Select(role => role.Id).ToListAsync());
        Assert.Equal(2, roleAudit.Records.Count(record => record.Action == ProvisioningActions.RolesInitialize
            && record.Outcome == AuditOutcome.Succeeded));

        var (tool, audit) = Tool();
        var construction = await tool.CreateOrganizationAsync("Acme Builders", OrganizationType.ConstructionCompany, default);
        var supplier = await tool.CreateOrganizationAsync("Acme Steel Supply", OrganizationType.Supplier, default);
        var stored = await db.Organizations.AsNoTracking().OrderBy(o => o.Name).ToListAsync();
        Assert.Equal(new[] { construction.OrganizationId!.Value, supplier.OrganizationId!.Value }, stored.Select(o => o.Id));
        Assert.Equal(new[] { OrganizationType.ConstructionCompany, OrganizationType.Supplier }, stored.Select(o => o.Type));
        Assert.All(stored, o => Assert.Equal(OrganizationStatus.Active, o.Status));
        Assert.Equal("duplicate-organization-name", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.CreateOrganizationAsync("ACME builders", OrganizationType.ConstructionCompany, default))).Code);
        Assert.Empty(audit.UnresolvedIntents());
    }

    [ProvisioningPostgresFact]
    public async Task Creates_an_account_with_canonical_email_hashed_password_and_roles()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var (tool, audit) = Tool(null, Twice(Manifests.GoodPassword));
        var result = await tool.CreateUserAsync(organization.Id, "Alice Engineer", "Alice.Engineer@Pilot.Example",
            [RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer], default);

        var user = await ReloadAsync(result.UserId!.Value);
        Assert.Equal("alice.engineer@pilot.example", user.Email);
        Assert.Equal(organization.Id, user.OrganizationId);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Equal(new[] { RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer }, Codes(user));
        Assert.DoesNotContain(Manifests.GoodPassword, user.PasswordHash, StringComparison.Ordinal);
        Assert.True(Hasher.Verify(Manifests.GoodPassword, PasswordHash.FromEncoded(user.PasswordHash)));
        Assert.Equal(new[] { AuditOutcome.Succeeded }, audit.Records.Where(r => r.Phase == AuditPhase.Outcome).Select(r => r.Outcome!));
        var auditText = await File.ReadAllTextAsync(audit.FilePath);
        Assert.DoesNotContain("pilot.example", auditText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(user.PasswordHash, auditText, StringComparison.Ordinal);
    }

    [ProvisioningPostgresFact]
    public async Task Rejects_incompatible_roles_inactive_organizations_and_missing_organizations_without_writes()
    {
        var supplier = await OrganizationAsync(OrganizationType.Supplier);
        var inactive = await OrganizationAsync(OrganizationType.ConstructionCompany, OrganizationStatus.Inactive);
        var (tool, audit) = Tool(null, Twice(Manifests.GoodPassword));
        Assert.Equal("role-organization-mismatch", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.CreateUserAsync(supplier.Id, "Sam Supplier", "sam@pilot.example", [RoleCodes.Manager], default))).Code);
        Assert.Equal("organization-inactive", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.CreateUserAsync(inactive.Id, "Ina Active", "ina@pilot.example", [RoleCodes.Manager], default))).Code);
        Assert.Equal("organization-not-found", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.CreateUserAsync(Guid.CreateVersion7(), "No Org", "none@pilot.example", [RoleCodes.Manager], default))).Code);
        await using var db = fixture.CreateContext();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Empty(audit.Records); // Rejected before intent: no database write was attempted.
    }

    [ProvisioningPostgresFact]
    public async Task Rejects_a_duplicate_canonical_email_and_records_the_rollback()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        await UserAsync(organization, "alice@pilot.example", RoleCodes.Manager);
        var (tool, audit) = Tool(null, Twice(Manifests.GoodPassword));
        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.CreateUserAsync(organization.Id, "Alice Again", "ALICE@Pilot.Example", [RoleCodes.Manager], default));
        Assert.Equal("duplicate-email", failure.Code);
        Assert.Equal(AuditOutcome.Rejected, audit.Records[^1].Outcome);
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [ProvisioningPostgresFact]
    public async Task Concurrent_creation_of_the_same_canonical_email_commits_exactly_once()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var first = Tool(null, Twice(Manifests.GoodPassword)).Commands;
        var second = Tool(null, Twice(OtherPassword)).Commands;
        var outcomes = await Task.WhenAll(
            Attempt(() => first.CreateUserAsync(organization.Id, "Racer One", "race@pilot.example", [RoleCodes.Manager], default)),
            Attempt(() => second.CreateUserAsync(organization.Id, "Racer Two", "RACE@pilot.example", [RoleCodes.SiteEngineer], default)));
        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o == "duplicate-email");
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.Users.CountAsync());

        static async Task<string?> Attempt(Func<Task<CommandResult>> action)
        {
            try { await action(); return null; }
            catch (ProvisioningFailure failure) { return failure.Code; }
        }
    }

    [ProvisioningPostgresFact]
    public async Task Set_roles_replaces_assignments_and_revokes_only_that_accounts_sessions()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var target = await UserAsync(organization, "target@pilot.example", RoleCodes.SiteEngineer);
        var bystander = await UserAsync(organization, "bystander@pilot.example", RoleCodes.Manager);
        await LoginAsync(target);
        await LoginAsync(target);
        await LoginAsync(bystander);

        var (tool, _) = Tool();
        var result = await tool.SetRolesAsync(target.Id, organization.Id, [RoleCodes.Manager, RoleCodes.ProcurementOfficer], default);
        Assert.Equal(2, result.RevokedSessions);
        Assert.Equal(new[] { RoleCodes.Manager, RoleCodes.ProcurementOfficer }, Codes(await ReloadAsync(target.Id)));
        Assert.Equal(0, await ActiveSessionsAsync(target.Id));
        Assert.Equal(1, await ActiveSessionsAsync(bystander.Id));
        Assert.Equal("no-change", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SetRolesAsync(target.Id, organization.Id, [RoleCodes.ProcurementOfficer, RoleCodes.Manager], default))).Code);
        Assert.Equal("role-organization-mismatch", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SetRolesAsync(target.Id, organization.Id, [RoleCodes.Supplier], default))).Code);
    }

    [ProvisioningPostgresFact]
    public async Task Modifications_enforce_organization_isolation_eligibility_and_administrator_exclusion()
    {
        var buyer = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var otherBuyer = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var user = await UserAsync(buyer, "isolated@pilot.example", RoleCodes.Manager);
        var admin = await AdministratorAsync();
        await LoginAsync(user);
        var (tool, _) = Tool(null, Twice(Manifests.GoodPassword));

        Assert.Equal("organization-mismatch", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SetRolesAsync(user.Id, otherBuyer.Id, [RoleCodes.SiteEngineer], default))).Code);
        Assert.Equal("organization-mismatch", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SuspendAsync(user.Id, otherBuyer.Id, default))).Code);
        Assert.Equal("organization-mismatch", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.ReplacePasswordAsync(user.Id, otherBuyer.Id, default))).Code);
        Assert.Equal("administrator-not-manageable", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SuspendAsync(admin.Id, buyer.Id, default))).Code);
        Assert.Equal("user-not-found", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SuspendAsync(Guid.CreateVersion7(), buyer.Id, default))).Code);

        Assert.Equal(1, await ActiveSessionsAsync(user.Id));
        Assert.Equal(UserStatus.Active, (await ReloadAsync(user.Id)).Status);
        Assert.Equal(UserStatus.Active, (await ReloadAsync(admin.Id)).Status);
    }

    [ProvisioningPostgresFact]
    public async Task Suspension_revokes_sessions_and_preserves_roles_memberships_and_history()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var manager = await UserAsync(organization, "manager@pilot.example", RoleCodes.Manager);
        var engineer = await UserAsync(organization, "engineer@pilot.example", RoleCodes.SiteEngineer);
        await using (var db = fixture.CreateContext())
        {
            var org = await db.Organizations.SingleAsync(o => o.Id == organization.Id);
            var creator = await db.Users.Include(u => u.Roles).ThenInclude(r => r.Role).SingleAsync(u => u.Id == manager.Id);
            var project = Project.Create(org, creator, "Pilot Tower", Clock);
            project.AddMember(await db.Users.Include(u => u.Roles).ThenInclude(r => r.Role).SingleAsync(u => u.Id == engineer.Id), Clock);
            db.Add(project);
            await db.SaveChangesAsync();
        }
        await LoginAsync(engineer);
        await LoginAsync(manager);

        var (tool, _) = Tool();
        var result = await tool.SuspendAsync(engineer.Id, organization.Id, default);
        Assert.Equal(1, result.RevokedSessions);
        var suspended = await ReloadAsync(engineer.Id);
        Assert.Equal(UserStatus.Suspended, suspended.Status);
        Assert.Equal(new[] { RoleCodes.SiteEngineer }, Codes(suspended));
        Assert.Equal(0, await ActiveSessionsAsync(engineer.Id));
        Assert.Equal(1, await ActiveSessionsAsync(manager.Id));
        await using (var db = fixture.CreateContext())
        {
            Assert.True(await db.ProjectMembers.AnyAsync(m => m.UserId == engineer.Id));
            Assert.Equal(1, await db.AuthenticationSessions.CountAsync(s => s.UserId == engineer.Id)); // Revoked, not deleted.
        }
        Assert.Equal("already-suspended", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SuspendAsync(engineer.Id, organization.Id, default))).Code);
        Assert.Equal("account-not-active", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.SetRolesAsync(engineer.Id, organization.Id, [RoleCodes.Manager], default))).Code);
    }

    [ProvisioningPostgresFact]
    public async Task Password_replacement_keeps_suspended_status_rejects_reuse_and_revokes_sessions()
    {
        var organization = await OrganizationAsync(OrganizationType.Supplier);
        var user = await UserAsync(organization, "supplier.rep@pilot.example", RoleCodes.Supplier);
        var bystander = await UserAsync(organization, "supplier.other@pilot.example", RoleCodes.Supplier);
        await LoginAsync(user);
        await LoginAsync(bystander);
        await Tool().Commands.SuspendAsync(user.Id, organization.Id, default);
        await LoginAsync(bystander);

        var (tool, _) = Tool(null, [.. Twice(Manifests.GoodPassword), .. Twice(Manifests.GoodPassword)]);
        await tool.ReplacePasswordAsync(user.Id, organization.Id, default);
        var stored = await ReloadAsync(user.Id);
        Assert.Equal(UserStatus.Suspended, stored.Status);
        Assert.True(Hasher.Verify(Manifests.GoodPassword, PasswordHash.FromEncoded(stored.PasswordHash)));
        Assert.False(Hasher.Verify("Seeded-Account-Passphrase-31", PasswordHash.FromEncoded(stored.PasswordHash)));
        Assert.Equal(2, await ActiveSessionsAsync(bystander.Id));
        Assert.Equal("password-reuse", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.ReplacePasswordAsync(user.Id, organization.Id, default))).Code);
    }

    [ProvisioningPostgresFact]
    public async Task Failure_during_session_revocation_rolls_back_the_whole_change()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        var user = await UserAsync(organization, "rollback@pilot.example", RoleCodes.Manager);
        await LoginAsync(user);
        var (tool, audit) = Tool(() => fixture.CreateContext(new FailSessionRevocation()), Twice(Manifests.GoodPassword));

        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() => tool.ReplacePasswordAsync(user.Id, organization.Id, default));
        Assert.Equal(ExitCode.TargetRejected, failure.ExitCode);
        var stored = await ReloadAsync(user.Id);
        Assert.Equal(SeedHash.Encoded, stored.PasswordHash);
        Assert.Equal(1, await ActiveSessionsAsync(user.Id));
        Assert.Equal(AuditOutcome.Failed, audit.Records[^1].Outcome);
        Assert.Empty(audit.UnresolvedIntents());
    }

    [ProvisioningPostgresFact]
    public async Task Interrupted_audit_after_commit_requires_reconciliation_consistent_with_the_database()
    {
        var organization = await OrganizationAsync(OrganizationType.ConstructionCompany);
        OperatorAuditLog? log = null;
        var (tool, audit) = Tool(() => fixture.CreateContext(new BreakAuditAfterCommit(() => log!.FilePath)), Twice(Manifests.GoodPassword));
        log = audit;

        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.CreateUserAsync(organization.Id, "Late Audit", "late@pilot.example", [RoleCodes.Manager], default));
        Assert.Equal(ExitCode.ReconciliationRequired, failure.ExitCode);
        File.SetAttributes(audit.FilePath, FileAttributes.Normal);
        var intent = Assert.Single(audit.UnresolvedIntents());

        Assert.Equal("reconcile-contradiction", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            tool.ReconcileAsync(intent.CorrelationId, applied: false, default))).Code);
        await tool.ReconcileAsync(intent.CorrelationId, applied: true, default);
        Assert.Empty(audit.UnresolvedIntents());
        await using var db = fixture.CreateContext();
        Assert.True(await db.Users.AnyAsync(u => u.Id == intent.UserId));
    }

    [ProvisioningPostgresFact]
    public async Task Live_target_verification_rejects_unapproved_identities_and_logins()
    {
        var proof = fixture.Target.Proof;
        PilotTargetManifest Manifest(Func<PilotTargetManifest, PilotTargetManifest> change) => change(
            Manifests.Valid(_temp.Child("audit")) with
            {
                Host = proof.Host, Port = proof.Port, Database = proof.Database, OperatorLogin = proof.Owner,
                SystemIdentifier = proof.SystemIdentifier, DatabaseOid = proof.DatabaseOid
            });

        await using var connection = await fixture.Target.OpenAsync();
        async Task<string> Code(PilotTargetManifest manifest) =>
            (await Assert.ThrowsAsync<ProvisioningFailure>(() => PilotIdentityCheck.VerifyAsync(connection, manifest, default))).Code;

        Assert.Equal("target-database-oid", await Code(Manifest(m => m with { DatabaseOid = proof.DatabaseOid + 1 })));
        Assert.Equal("target-operator-login", await Code(Manifest(m => m with { OperatorLogin = "buildpro_provisioner_ops" })));
        Assert.Equal("target-system-identifier", await Code(Manifest(m => m with { SystemIdentifier = proof.SystemIdentifier + 1 })));
        // The disposable owner is correctly identified but must never be accepted as a least-privilege operator
        // (it fails on CREATEDB/CREATEROLE attributes or, without them, on database ownership).
        Assert.Contains(await Code(Manifest(m => m)), new[] { "target-operator-role-attributes", "target-operator-not-owner" });
    }

    [ProvisioningPostgresFact]
    public async Task Demo_markers_and_schema_drift_reject_the_target()
    {
        await using (var db = fixture.CreateContext())
        {
            await PilotSchema.VerifyAsync(db, db.Database.GetMigrations().Last(), default);
            await PilotSchema.RejectDemoMarkersAsync(db, default);
            Assert.Equal("schema-version-tool", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
                PilotSchema.VerifyAsync(db, "20261024110809_InitialIdentityOrganization", default))).Code);
        }

        var demo = Organization.Create("Graduation Builders", OrganizationType.ConstructionCompany, OrganizationStatus.Active, Clock);
        await using (var db = fixture.CreateContext())
        {
            db.Add(demo);
            await db.SaveChangesAsync();
            Assert.Equal("demo-target", (await Assert.ThrowsAsync<ProvisioningFailure>(() => PilotSchema.RejectDemoMarkersAsync(db, default))).Code);
        }
    }

    private sealed class FailSessionRevocation : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            command.CommandText.Contains("UPDATE authentication_sessions", StringComparison.Ordinal)
                ? throw new TimeoutException("Simulated failure during session revocation.")
                : ValueTask.FromResult(result);
    }

    private sealed class BreakAuditAfterCommit(Func<string> auditFile) : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            File.SetAttributes(auditFile(), FileAttributes.ReadOnly);
            return Task.CompletedTask;
        }
    }
}
