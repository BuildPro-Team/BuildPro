using BuildPro.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BuildPro.Infrastructure.Persistence;

public sealed partial class BuildProDbContext
{
    private async Task<Guid[]> LockIdentityChangesAsync(EntityEntry[] changes, Guid[] changedUsers, CancellationToken ct)
    {
        var exclusiveOrganizations = changes.Where(x => x.Entity is Organization && x.State == EntityState.Modified
            && x.Property(nameof(Organization.Status)).IsModified).Select(x => ((Organization)x.Entity).Id).ToArray();
        var before = await Users.AsNoTracking().Where(x => changedUsers.Contains(x.Id)).Select(x => new { x.Id, x.OrganizationId }).ToArrayAsync(ct);
        var organizations = before.Where(x => x.OrganizationId.HasValue).Select(x => x.OrganizationId!.Value)
            .Concat(changes.Where(x => x.Entity is User).Select(x => ((User)x.Entity).OrganizationId)
                .Where(x => x.HasValue).Select(x => x!.Value)).Concat(exclusiveOrganizations).Distinct().Order().ToArray();
        foreach (var organization in organizations)
        {
            if (exclusiveOrganizations.Contains(organization))
                await Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organization} FOR UPDATE").ToListAsync(ct);
            else
                await Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organization} FOR SHARE").ToListAsync(ct);
        }
        var after = await Users.AsNoTracking().Where(x => changedUsers.Contains(x.Id)).Select(x => new { x.Id, x.OrganizationId }).ToArrayAsync(ct);
        if (after.Any(x => x.OrganizationId.HasValue && !organizations.Contains(x.OrganizationId.Value)))
            throw new InvalidOperationException("Identity changed during lock acquisition; retry the operation.");
        var disabledOrganizations = changes.Where(x => x.Entity is Organization org && x.State == EntityState.Modified
            && x.Property(nameof(Organization.Status)).IsModified && org.Status == OrganizationStatus.Inactive)
            .Select(x => ((Organization)x.Entity).Id).ToArray();
        var organizationUsers = await Users.AsNoTracking().Where(x => x.OrganizationId.HasValue
            && disabledOrganizations.Contains(x.OrganizationId.Value)).Select(x => x.Id).ToArrayAsync(ct);
        foreach (var userId in changedUsers.Concat(organizationUsers).Distinct().Order())
            await Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {userId} FOR UPDATE").ToListAsync(ct);
        // A competing reassignment can commit while we wait for an account lock.
        // Do not acquire its new parent out of order; retry with a fresh lock plan.
        var locked = await Users.AsNoTracking().Where(x => changedUsers.Contains(x.Id)).Select(x => x.OrganizationId).ToArrayAsync(ct);
        if (locked.Any(x => x.HasValue && !organizations.Contains(x.Value)))
            throw new InvalidOperationException("Identity changed during lock acquisition; retry the operation.");
        return changes.Where(x => x.Entity is UserRole || x.Entity is User && x.State == EntityState.Modified
                && new[] { nameof(User.PasswordHash), nameof(User.Status), nameof(User.Email), nameof(User.OrganizationId) }
                    .Any(p => x.Property(p).IsModified))
            .Select(x => x.Entity is User user ? user.Id : ((UserRole)x.Entity).UserId)
            .Concat(organizationUsers).Distinct().ToArray();
    }

    private async Task RevokeIdentitySessionsAsync(Guid[] users, CancellationToken ct)
    {
        if (users.Length == 0) return;
        var sessions = await AuthenticationSessions.AsNoTracking().Where(x => users.Contains(x.UserId) && x.RevokedAt == null)
            .Select(x => x.Id).OrderBy(x => x).ToArrayAsync(ct);
        foreach (var session in sessions)
            await Database.SqlQuery<Guid>($"SELECT session_id AS \"Value\" FROM authentication_sessions WHERE session_id = {session} FOR UPDATE").ToListAsync(ct);
        var now = await Database.SqlQuery<DateTime>($"SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
        foreach (var session in sessions)
            await Database.ExecuteSqlInterpolatedAsync($"UPDATE authentication_sessions SET revoked_at = {now} WHERE session_id = {session} AND revoked_at IS NULL", ct);
    }
}
