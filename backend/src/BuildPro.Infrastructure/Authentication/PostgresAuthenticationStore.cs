using System.Data;
using System.Data.Common;
using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.Authentication;

public sealed class PostgresAuthenticationStore(IDbContextFactory<BuildProDbContext> factory,
    ISessionClock clock, SessionPolicy policy) : IAuthenticationStore
{
    public Task<string> CanonicalizeEmailAsync(string email, CancellationToken ct) => Guard(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Database.SqlQuery<string>($"SELECT lower(btrim({email}, {EmailNormalization.TrimCharacters})) AS \"Value\"").SingleAsync(ct);
    });

    public Task<LoginAccount?> FindAccountAsync(string email, CancellationToken ct) => Guard(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await Accounts(db, db.Users.Where(x => x.Email == email)).SingleOrDefaultAsync(ct);
    });

    public Task<CurrentSession?> CreateAsync(LoginAccount verified, byte[] digest, SessionTransport transport,
        byte[]? replacedWebDigest, CancellationToken ct) => Guard<CurrentSession?>(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (verified.User.OrganizationId is Guid organization)
            await db.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organization} FOR SHARE").ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {verified.User.Id} FOR UPDATE").ToListAsync(ct);
        var current = await Accounts(db, db.Users.Where(x => x.Id == verified.User.Id)).SingleOrDefaultAsync(ct);
        if (current is null || !current.Eligible || current.User.OrganizationId != verified.User.OrganizationId
            || current.PasswordHash != verified.PasswordHash) return null;
        if (transport == SessionTransport.WebCookie && replacedWebDigest is not null)
        {
            var prior = await db.AuthenticationSessions.AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == replacedWebDigest, ct);
            if (prior is not null)
            {
                if (prior.Transport != SessionTransport.WebCookie) throw new AuthenticationTransportException();
                await LockAsync(db, prior.Id, ct);
                var revoked = await clock.UtcNowAsync(ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE authentication_sessions SET revoked_at = {revoked} WHERE session_id = {prior.Id} AND revoked_at IS NULL", ct);
            }
        }
        var now = await clock.UtcNowAsync(ct);
        var row = AuthenticationSession.Create(current.User.Id, digest, transport, now, policy);
        db.AuthenticationSessions.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(row, current.User);
    });

    public Task<CurrentSession?> ValidateAsync(byte[] digest, SessionTransport transport, bool activity, CancellationToken ct)
        => Guard<CurrentSession?>(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var state = await StateAsync(db, digest, ct);
        var now = await clock.UtcNowAsync(ct);
        if (!Valid(state, transport, now)) return null;
        var interval = TimeSpan.FromTicks(Math.Min(policy.ActivityWriteInterval.Ticks,
            TimeSpan.FromSeconds(state!.Row.IdleTimeoutSeconds).Ticks / 2));
        if (!activity || now - state.Row.LastActivityAt < interval) return View(state.Row, state.Account.User);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await LockAsync(db, state.Row.Id, ct);
        state = await StateAsync(db, digest, ct); // Fresh snapshot AFTER the row-lock wait.
        now = await clock.UtcNowAsync(ct);
        if (!Valid(state, transport, now)) return null;
        if (now - state!.Row.LastActivityAt >= interval)
        {
            var cutoff = now - interval;
            var carrier = transport == SessionTransport.WebCookie ? "WEB_COOKIE" : "MOBILE_BEARER";
            var updated = await db.Database.SqlQuery<DateTime>($"""
                UPDATE authentication_sessions AS s SET last_activity_at = {now}
                WHERE session_id = {state.Row.Id} AND transport = {carrier} AND revoked_at IS NULL
                  AND absolute_expires_at > {now}
                  AND last_activity_at + make_interval(secs => idle_timeout_seconds) > {now}
                  AND last_activity_at <= {cutoff}
                  AND EXISTS (SELECT 1 FROM users u LEFT JOIN organizations o ON o.organization_id = u.organization_id
                    WHERE u.user_id = s.user_id AND u.status = 'ACTIVE'
                      AND ((u.organization_id IS NOT NULL AND o.status = 'ACTIVE') OR
                        (u.organization_id IS NULL AND EXISTS (SELECT 1 FROM user_roles ur JOIN roles r ON r.role_id = ur.role_id
                          WHERE ur.user_id = u.user_id AND r.code = 'SYSTEM_ADMINISTRATOR'))))
                RETURNING last_activity_at AS "Value"
                """).ToListAsync(ct);
            state = await StateAsync(db, digest, ct);
            if (updated.Count != 1 && !Valid(state, transport, await clock.UtcNowAsync(ct))) return null;
        }
        await tx.CommitAsync(ct);
        return state is null ? null : View(state.Row, state.Account.User);
    });

    public async Task RevokeAsync(byte[] digest, SessionTransport transport, CancellationToken ct) => await Guard(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var row = await db.AuthenticationSessions.AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == digest, ct);
        if (row is null) return true;
        if (row.Transport != transport) throw new AuthenticationTransportException();
        await LockAsync(db, row.Id, ct);
        var now = await clock.UtcNowAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE authentication_sessions SET revoked_at = {now} WHERE session_id = {row.Id} AND revoked_at IS NULL", ct);
        await tx.CommitAsync(ct);
        return true;
    });

    private static Task<List<Guid>> LockAsync(BuildProDbContext db, Guid id, CancellationToken ct)
        => db.Database.SqlQuery<Guid>($"SELECT session_id AS \"Value\" FROM authentication_sessions WHERE session_id = {id} FOR UPDATE").ToListAsync(ct);

    private static IQueryable<LoginAccount> Accounts(BuildProDbContext db, IQueryable<User> users)
        => users.AsNoTracking().AsSingleQuery().Select(user => new LoginAccount
        {
            User = new AuthenticatedUser(user.Id, user.FullName, user.OrganizationId, user.Roles.Select(x => x.Role.Code).OrderBy(x => x).ToArray()),
            PasswordHash = user.PasswordHash, Status = user.Status,
            OrganizationStatus = db.Organizations.Where(x => x.Id == user.OrganizationId).Select(x => (OrganizationStatus?)x.Status).FirstOrDefault()
        });

    private static Task<State?> StateAsync(BuildProDbContext db, byte[] digest, CancellationToken ct)
        => (from row in db.AuthenticationSessions.AsNoTracking()
            join user in db.Users.AsNoTracking() on row.UserId equals user.Id
            where row.TokenHash == digest
            select new State
            {
                Row = row,
                Account = new LoginAccount
                {
                    User = new AuthenticatedUser(user.Id, user.FullName, user.OrganizationId, user.Roles.Select(x => x.Role.Code).OrderBy(x => x).ToArray()),
                    PasswordHash = "", Status = user.Status,
                    OrganizationStatus = db.Organizations.Where(x => x.Id == user.OrganizationId).Select(x => (OrganizationStatus?)x.Status).FirstOrDefault()
                }
            }).AsSingleQuery().SingleOrDefaultAsync(ct);

    private static bool Valid(State? state, SessionTransport transport, DateTime now)
    {
        if (state is not null && state.Row.Transport != transport) throw new AuthenticationTransportException();
        return state is not null && state.Account.Eligible && state.Row.RevokedAt is null
            && now < state.Row.AbsoluteExpiresAt && now < state.Row.LastActivityAt.AddSeconds(state.Row.IdleTimeoutSeconds);
    }

    private static CurrentSession View(AuthenticationSession row, AuthenticatedUser user) => new(user,
        new SessionDeadlines(row.AbsoluteExpiresAt, new[] { row.AbsoluteExpiresAt, row.LastActivityAt.AddSeconds(row.IdleTimeoutSeconds) }.Min()));

    private static async Task<T> Guard<T>(Func<Task<T>> operation)
    {
        try { return await operation(); }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_authentication_sessions_token_hash" })
        {
            throw new SessionDigestCollisionException();
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException or TimeoutException)
        {
            // No attached storage exception: its detail could contain credential parameters.
            throw new AuthenticationUnavailableException();
        }
    }

    private sealed class State
    {
        public required AuthenticationSession Row { get; init; }
        public required LoginAccount Account { get; init; }
    }
}
