using System.Data;
using BuildPro.Application.Identity;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.AccountProvisioning;

internal static class ProvisioningActions
{
    public const string RolesInitialize = "roles.initialize";
    public const string OrganizationCreate = "org.create";
    public const string UserCreate = "user.create";
    public const string UserSetRoles = "user.set-roles";
    public const string UserSuspend = "user.suspend";
    public const string UserReplacePassword = "user.replace-password";
}

internal sealed record CommandResult(Guid CorrelationId, Guid? OrganizationId, Guid? UserId, int RevokedSessions);

/// <summary>
/// Operator commands over the existing BuildPro domain and persistence. Every write goes through
/// <see cref="BuildProDbContext.SaveChangesAsync(bool, CancellationToken)"/>, which canonicalizes email, takes the
/// sorted organization/user locks and revokes affected sessions inside the caller's READ COMMITTED transaction.
/// No direct SQL is used for any provisioning write.
/// </summary>
internal sealed class ProvisioningCommands(
    Func<BuildProDbContext> contexts,
    IPasswordHashingService hasher,
    TimeProvider clock,
    OperatorAuditLog audit,
    AuditContext auditContext,
    CredentialInput operatorInput)
{
    private string Label => auditContext.Target.TargetLabel;

    public Task<CommandResult> InitializeBusinessRolesAsync(CancellationToken ct)
    {
        operatorInput.Confirm("Initialize the four BuildPro business roles on this pilot database.", Label);
        return ExecuteAsync(ProvisioningActions.RolesInitialize, null, null, BusinessRoleCatalog.InitializationCodes, async db =>
        {
            await BusinessRoleCatalog.InitializeAsync(db, ct);
            return 0;
        }, ct);
    }

    public async Task<CommandResult> CreateOrganizationAsync(string name, OrganizationType type, CancellationToken ct)
    {
        name = ProvisioningRules.RequiredName(name, "--name");
        await using (var db = contexts())
            await EnsureOrganizationNameFreeAsync(db, name, ct);
        var organization = Organization.Create(name, type, OrganizationStatus.Active, clock);
        operatorInput.Confirm($"Create an active {Describe(type)} organization with id {organization.Id}.", Label);

        return await ExecuteAsync(ProvisioningActions.OrganizationCreate, organization.Id, null, null, async db =>
        {
            // Use the Admin API's lock so the name check and insert serialize across both entry points.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_catalog.pg_advisory_xact_lock(1628314987, 3)", ct);
            await EnsureOrganizationNameFreeAsync(db, name, ct);
            db.Organizations.Add(organization);
            await db.SaveChangesAsync(ct);
            return 0;
        }, ct);
    }

    public async Task<CommandResult> CreateUserAsync(Guid organizationId, string fullName, string email,
        IReadOnlyList<string> roleCodes, CancellationToken ct)
    {
        fullName = ProvisioningRules.RequiredName(fullName, "--full-name");
        email = ProvisioningRules.RequiredEmail(email);
        Organization organization;
        await using (var db = contexts())
        {
            organization = await EligibleOrganizationAsync(db, organizationId, roleCodes, tracked: false, ct);
            await RequireRolesAsync(db, roleCodes, ct);
        }

        var password = operatorInput.ReadNewPassword(email, fullName);
        var user = User.CreateBusinessUser(organization, fullName, email, hasher.Hash(password), UserStatus.Active, clock);
        operatorInput.Confirm($"Create an active account {user.Id} in organization {organizationId} with roles {string.Join(", ", roleCodes)}.", Label);

        return await ExecuteAsync(ProvisioningActions.UserCreate, organizationId, user.Id, roleCodes, async db =>
        {
            await EligibleOrganizationAsync(db, organizationId, roleCodes, tracked: true, ct);
            var roles = await RequireRolesAsync(db, roleCodes, ct);
            db.Users.Add(user);
            foreach (var role in roles) user.AssignRole(role, clock);
            // ux_users_email on the PostgreSQL-canonical email is the authoritative, race-free duplicate check.
            await db.SaveChangesAsync(ct);
            await RecheckOrganizationAsync(db, organizationId, roleCodes, ct);
            return 0;
        }, ct);
    }

    public async Task<CommandResult> SetRolesAsync(Guid userId, Guid expectedOrganizationId, IReadOnlyList<string> roleCodes,
        CancellationToken ct)
    {
        await using (var db = contexts())
        {
            var current = await ManageableUserAsync(db, userId, expectedOrganizationId, tracked: false, ct);
            RequireActive(current);
            await EligibleOrganizationAsync(db, expectedOrganizationId, roleCodes, tracked: false, ct);
            await RequireRolesAsync(db, roleCodes, ct);
            if (current.Roles.Select(r => r.Role.Code).ToHashSet().SetEquals(roleCodes))
                throw ProvisioningFailure.Rejected("no-change", "The account already has exactly these roles; nothing was changed.");
        }
        operatorInput.Confirm($"Replace the roles of account {userId} with {string.Join(", ", roleCodes)} and revoke its sessions.", Label);

        return await ExecuteAsync(ProvisioningActions.UserSetRoles, expectedOrganizationId, userId, roleCodes, async db =>
        {
            var user = await ManageableUserAsync(db, userId, expectedOrganizationId, tracked: true, ct);
            RequireActive(user);
            await EligibleOrganizationAsync(db, expectedOrganizationId, roleCodes, tracked: true, ct);
            var roles = await RequireRolesAsync(db, roleCodes, ct);
            var currentCodes = user.Roles.Select(r => r.Role.Code).ToHashSet(StringComparer.Ordinal);
            if (currentCodes.SetEquals(roleCodes))
                throw ProvisioningFailure.Rejected("no-change", "The account already has exactly these roles; nothing was changed.");
            foreach (var assignment in user.Roles.Where(r => !roleCodes.Contains(r.Role.Code)).ToArray())
                user.RemoveRole(assignment.RoleId);
            foreach (var role in roles.Where(r => !currentCodes.Contains(r.Code)))
                user.AssignRole(role, clock);
            var sessions = await ActiveSessionsAsync(db, userId, ct);
            await db.SaveChangesAsync(ct);
            await RecheckOrganizationAsync(db, expectedOrganizationId, roleCodes, ct);
            return sessions;
        }, ct);
    }

    public async Task<CommandResult> SuspendAsync(Guid userId, Guid expectedOrganizationId, CancellationToken ct)
    {
        await using (var db = contexts())
        {
            var current = await ManageableUserAsync(db, userId, expectedOrganizationId, tracked: false, ct);
            if (current.Status == UserStatus.Suspended)
                throw ProvisioningFailure.Rejected("already-suspended", "The account is already suspended; nothing was changed.");
        }
        operatorInput.Confirm($"Suspend account {userId} and revoke its sessions. Roles, project memberships and history are kept.", Label);

        return await ExecuteAsync(ProvisioningActions.UserSuspend, expectedOrganizationId, userId, null, async db =>
        {
            var user = await ManageableUserAsync(db, userId, expectedOrganizationId, tracked: true, ct);
            if (user.Status == UserStatus.Suspended)
                throw ProvisioningFailure.Rejected("already-suspended", "The account is already suspended; nothing was changed.");
            user.ChangeStatus(UserStatus.Suspended);
            var sessions = await ActiveSessionsAsync(db, userId, ct);
            await db.SaveChangesAsync(ct);
            return sessions;
        }, ct);
    }

    public async Task<CommandResult> ReplacePasswordAsync(Guid userId, Guid expectedOrganizationId, CancellationToken ct)
    {
        User current;
        await using (var db = contexts())
            current = await ManageableUserAsync(db, userId, expectedOrganizationId, tracked: false, ct);

        var password = operatorInput.ReadNewPassword(current.Email, current.FullName);
        if (hasher.Verify(password, PasswordHash.FromEncoded(current.PasswordHash)))
            throw ProvisioningFailure.Rejected("password-reuse", "The new password must differ from the current one.");
        var hash = hasher.Hash(password);
        operatorInput.Confirm($"Replace the password of account {userId} (status {current.Status} is kept) and revoke its sessions.", Label);

        return await ExecuteAsync(ProvisioningActions.UserReplacePassword, expectedOrganizationId, userId, null, async db =>
        {
            var user = await ManageableUserAsync(db, userId, expectedOrganizationId, tracked: true, ct);
            if (hasher.Verify(password, PasswordHash.FromEncoded(user.PasswordHash)))
                throw ProvisioningFailure.Rejected("password-reuse", "The new password must differ from the current one.");
            var status = user.Status;
            user.ChangePassword(hash);
            var sessions = await ActiveSessionsAsync(db, userId, ct);
            await db.SaveChangesAsync(ct);
            if (user.Status != status) throw new InvalidOperationException("Account status must be preserved.");
            return sessions;
        }, ct);
    }

    /// <summary>Closes an unresolved intent after the operator has checked the database. Contradictions are refused.</summary>
    public async Task ReconcileAsync(Guid correlationId, bool applied, CancellationToken ct)
    {
        var intent = audit.UnresolvedIntents().SingleOrDefault(r => r.CorrelationId == correlationId)
            ?? throw ProvisioningFailure.Rejected("not-unresolved", "No unresolved intent has that correlation id.");
        if (intent.TargetLabel != Label || intent.SystemIdentifier != auditContext.Target.SystemIdentifier
            || intent.DatabaseOid != auditContext.Target.DatabaseOid)
            throw ProvisioningFailure.Rejected("reconcile-target-mismatch", "The intent was recorded for a different target.");
        if ((intent.Action == ProvisioningActions.RolesInitialize) != auditContext.Target.InitializesRoles)
            throw ProvisioningFailure.Rejected("reconcile-approval-mismatch", "Reconcile this intent with its approved role-catalog or account-provisioning manifest.");

        bool? present;
        await using (var db = contexts())
        {
            present = intent.Action switch
            {
                ProvisioningActions.RolesInitialize => await BusinessRoleCatalog.MatchesInitializationIntentAsync(db, intent.Roles, ct),
                ProvisioningActions.OrganizationCreate => await db.Organizations.AsNoTracking().AnyAsync(o => o.Id == intent.OrganizationId, ct),
                ProvisioningActions.UserCreate => await db.Users.AsNoTracking().AnyAsync(u => u.Id == intent.UserId, ct),
                ProvisioningActions.UserSuspend => await db.Users.AsNoTracking().AnyAsync(u => u.Id == intent.UserId && u.Status == UserStatus.Suspended, ct),
                ProvisioningActions.UserSetRoles => (await db.UserRoles.AsNoTracking().Where(r => r.UserId == intent.UserId)
                    .Select(r => r.Role.Code).ToListAsync(ct)).ToHashSet().SetEquals(intent.Roles ?? []),
                _ => null // A password replacement cannot be observed without handling credentials.
            };
        }
        if (present is { } observed && observed != applied)
            throw ProvisioningFailure.Rejected("reconcile-contradiction",
                $"The database shows the change as {(observed ? "applied" : "not applied")}; record that resolution instead.");
        if (present is null)
            operatorInput.Confirm("A password replacement cannot be verified from the database. If in doubt, record not-applied and run replace-password again.", Label);
        else
            operatorInput.Confirm($"Record {intent.Action} {correlationId} as {(applied ? "applied" : "not applied")}.", Label);
        audit.RecordReconciliation(auditContext, intent, applied ? AuditOutcome.Applied : AuditOutcome.NotApplied);
    }

    internal async Task<CommandResult> ExecuteAsync(string action, Guid? organizationId, Guid? userId,
        IReadOnlyList<string>? roleCodes, Func<BuildProDbContext, Task<int>> work, CancellationToken ct)
    {
        // Intent first: if it cannot be durably recorded, no database work is attempted.
        var intent = audit.RecordIntent(auditContext, action, organizationId, userId, roleCodes);
        var commitStarted = false;
        int revoked;
        try
        {
            await using var db = contexts();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            revoked = await work(db);
            commitStarted = true;
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            var failure = FailureSanitizer.Sanitize(exception);
            var outcome = commitStarted ? AuditOutcome.Unknown
                : failure.ExitCode == ExitCode.Rejected ? AuditOutcome.Rejected : AuditOutcome.Failed;
            var recorded = audit.TryRecordOutcome(auditContext, intent, outcome, failure.Code);
            if (commitStarted || !recorded)
                throw new ProvisioningFailure(ExitCode.ReconciliationRequired, failure.Code,
                    $"{failure.Message} The database outcome of {intent.CorrelationId} must be reconciled before further changes.");
            throw failure;
        }

        if (!audit.TryRecordOutcome(auditContext, intent, AuditOutcome.Succeeded, null))
            throw new ProvisioningFailure(ExitCode.ReconciliationRequired, "audit-outcome-unrecorded",
                $"The change was committed but its outcome could not be audited. Reconcile {intent.CorrelationId} as applied.");
        return new(intent.CorrelationId, organizationId, userId, revoked);
    }

    private static async Task EnsureOrganizationNameFreeAsync(BuildProDbContext db, string name, CancellationToken ct)
    {
        var pattern = name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        if (await db.Organizations.AsNoTracking().AnyAsync(o => EF.Functions.ILike(o.Name, pattern, @"\"), ct))
            throw ProvisioningFailure.Rejected("duplicate-organization-name", "An organization with this name already exists.");
    }

    private static async Task<Organization> EligibleOrganizationAsync(BuildProDbContext db, Guid organizationId,
        IReadOnlyList<string> roleCodes, bool tracked, CancellationToken ct)
    {
        var query = tracked ? db.Organizations : db.Organizations.AsNoTracking();
        var organization = await query.SingleOrDefaultAsync(o => o.Id == organizationId, ct)
            ?? throw ProvisioningFailure.Rejected("organization-not-found", "The organization does not exist.");
        if (organization.Status != OrganizationStatus.Active)
            throw ProvisioningFailure.Rejected("organization-inactive", "The organization is inactive; accounts cannot be created or re-roled in it.");
        ProvisioningRules.EnsureCompatible(organization.Type, roleCodes);
        return organization;
    }

    /// <summary>Runs after SaveChanges holds BuildPro's shared organization lock, so the result cannot change before commit.</summary>
    private static async Task RecheckOrganizationAsync(BuildProDbContext db, Guid organizationId, IReadOnlyList<string> roleCodes,
        CancellationToken ct)
    {
        var state = await db.Organizations.AsNoTracking().Where(o => o.Id == organizationId)
            .Select(o => new { o.Status, o.Type }).SingleOrDefaultAsync(ct)
            ?? throw ProvisioningFailure.Rejected("organization-not-found", "The organization does not exist.");
        if (state.Status != OrganizationStatus.Active)
            throw ProvisioningFailure.Rejected("organization-inactive", "The organization became inactive; the change was rolled back.");
        ProvisioningRules.EnsureCompatible(state.Type, roleCodes);
    }

    private static async Task<IReadOnlyList<Role>> RequireRolesAsync(BuildProDbContext db, IReadOnlyList<string> roleCodes,
        CancellationToken ct)
    {
        var roles = await db.Roles.Where(r => roleCodes.Contains(r.Code)).ToListAsync(ct);
        if (roles.Count != roleCodes.Count)
            throw ProvisioningFailure.Rejected("role-catalog-incomplete",
                "The target's role catalog lacks a requested business role. Role catalog setup is outside this tool.");
        return roles;
    }

    private static async Task<User> ManageableUserAsync(BuildProDbContext db, Guid userId, Guid expectedOrganizationId,
        bool tracked, CancellationToken ct)
    {
        if (tracked)
        {
            // Lock before loading the role/status/password snapshot. SaveChanges acquires these same
            // locks later, which alone cannot protect a replacement computed from stale assignments.
            // Follow the shared identity persistence order: organization first, then user.
            await db.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {expectedOrganizationId} FOR SHARE").ToListAsync(ct);
            await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {userId} FOR UPDATE").ToListAsync(ct);
        }
        var query = db.Users.Include(u => u.Roles).ThenInclude(r => r.Role);
        var user = await (tracked ? query : query.AsNoTracking()).SingleOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw ProvisioningFailure.Rejected("user-not-found", "The account does not exist.");
        if (user.OrganizationId is null || user.Roles.Any(r => r.Role.Code == RoleCodes.SystemAdministrator))
            throw ProvisioningFailure.Rejected("administrator-not-manageable", "System Administrator accounts are outside this tool.");
        if (user.OrganizationId != expectedOrganizationId)
            throw ProvisioningFailure.Rejected("organization-mismatch", "The account does not belong to the expected organization.");
        return user;
    }

    private static void RequireActive(User user)
    {
        if (user.Status != UserStatus.Active)
            throw ProvisioningFailure.Rejected("account-not-active", "Only active accounts can have their roles changed.");
    }

    private static Task<int> ActiveSessionsAsync(BuildProDbContext db, Guid userId, CancellationToken ct) =>
        db.AuthenticationSessions.AsNoTracking().CountAsync(s => s.UserId == userId && s.RevokedAt == null, ct);

    private static string Describe(OrganizationType type) =>
        type == OrganizationType.Supplier ? "supplier" : "construction";
}
