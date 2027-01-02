using System.Data;
using System.Globalization;
using System.Text;
using BuildPro.Application.Admin;
using BuildPro.Application.Identity;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.Admin;

internal static class AdminRows
{
    public static Task<long> UserXminAsync(BuildProDbContext db, Guid userId, CancellationToken ct) =>
        db.Database.SqlQuery<long>($"SELECT xmin::text::bigint AS \"Value\" FROM users WHERE user_id = {userId}").SingleAsync(ct);

    public static Task<long> OrganizationXminAsync(BuildProDbContext db, Guid organizationId, CancellationToken ct) =>
        db.Database.SqlQuery<long>($"SELECT xmin::text::bigint AS \"Value\" FROM organizations WHERE organization_id = {organizationId}").SingleAsync(ct);
}

/// <summary>
/// Platform administration mutations over the existing domain and <see cref="BuildProDbContext"/>. Each command runs in one
/// READ COMMITTED transaction that (1) re-verifies, under a shared row lock, that the caller is an active organization-less
/// System Administrator, (2) locks the target in the same order as the identity persistence layer (organization, then
/// account), (3) compares the caller's If-Match revision with the locked state and (4) saves through the DbContext, which
/// canonicalizes email and revokes the affected sessions before commit. Platform accounts are never modified here.
/// </summary>
internal sealed class PostgresAdminCommands(IDbContextFactory<BuildProDbContext>? factory = null, TimeProvider? clock = null,
    IPasswordHashingService? hasher = null) : IAdminCommands
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<AdminCommandResult<AdminUser>> SetRolesAsync(AdminActor actor, Guid userId, string expectedRevision, AdminRoleChange change,
        CancellationToken ct)
    {
        var roles = change.Roles;
        if (roles is null || roles.Count == 0 || roles.Count > AdminCodes.Roles.Length || roles.Distinct(StringComparer.Ordinal).Count() != roles.Count
            || roles.Any(role => !AdminCodes.Roles.Contains(role)))
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "roles"));
        if (roles.Contains(RoleCodes.SystemAdministrator))
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleNotEligible, "roles"));

        return Execute<AdminUser>(actor, async db =>
        {
            var (user, failure) = await LockedBusinessUserAsync(db, userId, expectedRevision, ct);
            if (failure is not null) return AdminCommandResult<AdminUser>.Fail(failure.Value);
            if (user!.Status != UserStatus.Active) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.AccountNotActive);
            var organization = await db.Organizations.AsNoTracking().SingleAsync(org => org.Id == user.OrganizationId, ct);
            if (organization.Status != OrganizationStatus.Active) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.OrganizationInactive);
            if (!AdminRoleRules.IsEligible(organization.Type, roles))
                return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleNotEligible, "roles");
            var current = user.Roles.Select(assignment => assignment.Role.Code).ToHashSet(StringComparer.Ordinal);
            if (current.SetEquals(roles)) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.NoChange);
            var catalog = await db.Roles.Where(role => roles.Contains(role.Code)).ToListAsync(ct);
            if (catalog.Count != roles.Count) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleCatalogIncomplete);

            foreach (var assignment in user.Roles.Where(assignment => !roles.Contains(assignment.Role.Code)).ToArray())
                user.RemoveRole(assignment.RoleId);
            foreach (var role in catalog.Where(role => !current.Contains(role.Code)))
                user.AssignRole(role, _clock);
            await db.SaveChangesAsync(ct);
            return await UserResultAsync(db, userId, ct);
        }, ct);
    }

    public Task<AdminCommandResult<AdminUser>> SetUserStatusAsync(AdminActor actor, Guid userId, string expectedRevision, AdminStatusChange change,
        CancellationToken ct)
    {
        if (AdminCodes.ParseUserStatus(change.Status) is not UserStatus status)
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "status"));

        return Execute<AdminUser>(actor, async db =>
        {
            var (user, failure) = await LockedBusinessUserAsync(db, userId, expectedRevision, ct);
            if (failure is not null) return AdminCommandResult<AdminUser>.Fail(failure.Value);
            if (user!.Status == status) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.NoChange);
            if (status == UserStatus.Active && await db.Organizations.AsNoTracking()
                    .AnyAsync(org => org.Id == user.OrganizationId && org.Status != OrganizationStatus.Active, ct))
                return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.OrganizationInactive);

            user.ChangeStatus(status); // Persistence revokes every active session of this account in the same transaction.
            await db.SaveChangesAsync(ct);
            return await UserResultAsync(db, userId, ct);
        }, ct);
    }

    public Task<AdminCommandResult<AdminUser>> CreateUserAsync(AdminActor actor, AdminUserCreate input, CancellationToken ct)
    {
        var fullName = input.FullName?.Trim();
        if (string.IsNullOrEmpty(fullName) || fullName.Length > 200 || HasControl(fullName))
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "fullName"));
        if (!IsEmail(input.Email)) return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "email"));
        if (input.OrganizationId == Guid.Empty) return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "organizationId"));
        var roles = input.Roles;
        if (roles is null || roles.Count == 0 || roles.Count > AdminCodes.Roles.Length || roles.Distinct(StringComparer.Ordinal).Count() != roles.Count
            || roles.Any(role => !AdminCodes.Roles.Contains(role)))
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "roles"));
        if (roles.Contains(RoleCodes.SystemAdministrator))
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleNotEligible, "roles"));
        if (InitialPasswordPolicy.Problem(input.Password, input.Email, fullName) is { } reason)
            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.PasswordRejected, "password", reason));
        if (hasher is null) throw new AdminUnavailableException();
        var hash = hasher.Hash(input.Password); // The existing hashing service; the plaintext is not kept beyond this call.

        return Execute<AdminUser>(actor, async db =>
        {
            // Shared lock: the organization cannot be deactivated or retyped until the account and its roles commit.
            var locked = await db.Database.SqlQuery<Guid>(
                $"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {input.OrganizationId} FOR SHARE").ToListAsync(ct);
            if (locked.Count == 0) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "organizationId");
            var organization = await db.Organizations.SingleAsync(org => org.Id == input.OrganizationId, ct);
            if (organization.Status != OrganizationStatus.Active) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.OrganizationInactive);
            if (!AdminRoleRules.IsEligible(organization.Type, roles)) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleNotEligible, "roles");
            var catalog = await db.Roles.Where(role => roles.Contains(role.Code)).ToListAsync(ct);
            if (catalog.Count != roles.Count) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleCatalogIncomplete);

            var user = User.CreateBusinessUser(organization, fullName, input.Email, hash, UserStatus.Active, _clock);
            foreach (var role in catalog) user.AssignRole(role, _clock);
            db.Users.Add(user);
            try
            {
                // ux_users_email on the PostgreSQL-canonical email is the authoritative, race-free duplicate check.
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_users_email" })
            {
                return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.DuplicateEmail, "email");
            }
            return await UserResultAsync(db, user.Id, ct);
        }, ct);
    }

    public Task<AdminCommandResult<AdminOrganization>> CreateOrganizationAsync(AdminActor actor, AdminOrganizationCreate input, CancellationToken ct)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || HasControl(name))
            return Task.FromResult(AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.Invalid, "name"));
        if (AdminCodes.ParseOrganizationType(input.Type) is not OrganizationType type)
            return Task.FromResult(AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.Invalid, "type"));

        return Execute<AdminOrganization>(actor, async db =>
        {
            // The schema has no organization-name uniqueness rule. API creations are serialized so this best-effort,
            // case-insensitive check cannot race another administrator; the operator CLI performs the same check.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_catalog.pg_advisory_xact_lock(1628314987, 3)", ct);
            var pattern = name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
            if (await db.Organizations.AsNoTracking().AnyAsync(org => EF.Functions.ILike(org.Name, pattern, @"\"), ct))
                return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.DuplicateOrganizationName, "name");
            var organization = Organization.Create(name, type, OrganizationStatus.Active, _clock);
            db.Organizations.Add(organization);
            await db.SaveChangesAsync(ct);
            return await OrganizationResultAsync(db, organization.Id, ct);
        }, ct);
    }

    public Task<AdminCommandResult<AdminOrganization>> SetOrganizationStatusAsync(AdminActor actor, Guid organizationId, string expectedRevision,
        AdminStatusChange change, CancellationToken ct)
    {
        if (AdminCodes.ParseOrganizationStatus(change.Status) is not OrganizationStatus status)
            return Task.FromResult(AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.Invalid, "status"));

        return Execute<AdminOrganization>(actor, async db =>
        {
            var locked = await db.Database.SqlQuery<Guid>(
                $"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organizationId} FOR UPDATE").ToListAsync(ct);
            if (locked.Count == 0) return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.NotFound);
            var current = await PostgresAdminQueries.LoadOrganizationAsync(db, organizationId, ct);
            if (current is null) return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.NotFound);
            if (!AdminRevision.Matches(expectedRevision, current.Value.Revision))
                return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.StaleRevision);
            var organization = await db.Organizations.SingleAsync(org => org.Id == organizationId, ct);
            if (organization.Status == status) return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.NoChange);

            // Deactivation keeps accounts, roles, memberships and business records; the persistence layer revokes the
            // members' sessions and authentication refuses accounts of inactive organizations until reactivation.
            organization.ChangeStatus(status);
            await db.SaveChangesAsync(ct);
            return await OrganizationResultAsync(db, organizationId, ct);
        }, ct);
    }

    /// <summary>
    /// Locks the target account's organization (shared) and then the account (exclusive), in the persistence layer's order,
    /// and checks the If-Match revision against the locked state. Platform accounts and organization accounts that hold the
    /// administrator role are protected and never returned for modification.
    /// </summary>
    private static async Task<(User? User, AdminCommandStatus? Failure)> LockedBusinessUserAsync(BuildProDbContext db, Guid userId,
        string expectedRevision, CancellationToken ct)
    {
        var organizationId = await db.Users.AsNoTracking().Where(user => user.Id == userId).Select(user => new { user.OrganizationId })
            .SingleOrDefaultAsync(ct);
        if (organizationId is null) return (null, AdminCommandStatus.NotFound);
        if (organizationId.OrganizationId is not Guid organization) return (null, AdminCommandStatus.PlatformAccountProtected);
        await db.Database.SqlQuery<Guid>(
            $"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organization} FOR SHARE").ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {userId} FOR UPDATE").ToListAsync(ct);

        var user = await db.Users.Include(candidate => candidate.Roles).ThenInclude(assignment => assignment.Role)
            .SingleAsync(candidate => candidate.Id == userId, ct);
        if (user.OrganizationId != organization) return (null, AdminCommandStatus.StaleRevision); // Accounts never move; fail closed.
        if (user.Roles.Any(assignment => assignment.Role.Code == RoleCodes.SystemAdministrator))
            return (null, AdminCommandStatus.PlatformAccountProtected);
        var revision = AdminRevision.ForUser(user.Id, await AdminRows.UserXminAsync(db, user.Id, ct), user.OrganizationId,
            AdminCodes.Status(user.Status), user.Roles.Select(assignment => assignment.Role.Code));
        return AdminRevision.Matches(expectedRevision, revision) ? (user, null) : (null, AdminCommandStatus.StaleRevision);
    }

    private static async Task<AdminCommandResult<AdminUser>> UserResultAsync(BuildProDbContext db, Guid userId, CancellationToken ct)
    {
        var loaded = await PostgresAdminQueries.LoadUserAsync(db, userId, ct) ?? throw new InvalidOperationException("Saved account is missing.");
        return new(AdminCommandStatus.Success, loaded.User, loaded.Revision);
    }

    private static async Task<AdminCommandResult<AdminOrganization>> OrganizationResultAsync(BuildProDbContext db, Guid organizationId, CancellationToken ct)
    {
        var loaded = await PostgresAdminQueries.LoadOrganizationAsync(db, organizationId, ct)
            ?? throw new InvalidOperationException("Saved organization is missing.");
        return new(AdminCommandStatus.Success, loaded.Organization, loaded.Revision);
    }

    private async Task<AdminCommandResult<T>> Execute<T>(AdminActor actor, Func<BuildProDbContext, Task<AdminCommandResult<T>>> work,
        CancellationToken ct) where T : class
    {
        if (factory is null) throw new AdminUnavailableException();
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not null) return AdminCommandResult<T>.Fail(AdminCommandStatus.Forbidden);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            // Shared lock: the caller's status and roles cannot change until this command commits or rolls back.
            await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {actor.UserId} FOR SHARE").ToListAsync(ct);
            var authorized = await db.Users.AsNoTracking().AnyAsync(user => user.Id == actor.UserId && user.Status == UserStatus.Active
                && user.OrganizationId == null && user.Roles.Any(assignment => assignment.Role.Code == RoleCodes.SystemAdministrator), ct);
            if (!authorized) return AdminCommandResult<T>.Fail(AdminCommandStatus.Forbidden);

            var result = await work(db);
            if (result.IsSuccess) await transaction.CommitAsync(ct);
            else await transaction.RollbackAsync(CancellationToken.None);
            return result;
        }
        catch (Exception exception) when (IsConcurrencyConflict(exception))
        {
            return AdminCommandResult<T>.Fail(AdminCommandStatus.StaleRevision);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not AdminUnavailableException)
        {
            throw new AdminUnavailableException(exception);
        }
    }

    private static bool IsConcurrencyConflict(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => true,
        DbUpdateException { InnerException: PostgresException inner } => IsConflictState(inner.SqlState),
        PostgresException postgres => IsConflictState(postgres.SqlState),
        InvalidOperationException { Message: "Identity changed during lock acquisition; retry the operation." } => true,
        _ => false
    };

    private static bool IsConflictState(string state) => state is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;

    /// <summary>Syntactic screening only; canonicalization and uniqueness stay with PostgreSQL (lower/btrim, ux_users_email).</summary>
    private static bool IsEmail(string? value)
    {
        if (value is null) return false;
        var at = value.IndexOf('@');
        return value.Length is > 0 and <= 254 && at > 0 && at == value.LastIndexOf('@') && at < value.Length - 1
            && !value.Any(char.IsWhiteSpace) && !HasControl(value) && value[(at + 1)..].Contains('.');
    }

    private static bool HasControl(string value) => value.EnumerateRunes().Any(rune => Rune.IsControl(rune)
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned);
}
