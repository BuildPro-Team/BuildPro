using System.Data;
using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.Authentication;

[Collection("PostgreSQL")]
public sealed class SessionPersistenceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Secrets_are_digest_only_and_transport_bound_with_independent_sessions()
    {
        var h = new AuthenticationHarness(fixture);
        await h.SeedAsync();
        var first = await h.LoginAsync(); var second = await h.LoginAsync();
        Assert.True(first.Secret != second.Secret);
        await using var db = fixture.CreateContext();
        Assert.Equal(2, await db.AuthenticationSessions.CountAsync());
        Assert.True((await db.AuthenticationSessions.ToListAsync()).All(x => x.TokenHash.Length == 32));
        await Assert.ThrowsAsync<AuthenticationTransportException>(() => h.Store.ValidateAsync(AuthenticationHarness.Digest(first), SessionTransport.WebCookie, false, default));
        await h.Store.RevokeAsync(AuthenticationHarness.Digest(first), SessionTransport.MobileBearer, default);
        await h.Store.RevokeAsync(AuthenticationHarness.Digest(first), SessionTransport.MobileBearer, default);
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(first), SessionTransport.MobileBearer, false, default));
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(second), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Idle_throttle_is_conservative_and_me_style_reads_never_renew()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        var issued = await h.LoginAsync(); var digest = AuthenticationHarness.Digest(issued);
        h.Clock.Advance(TimeSpan.FromSeconds(59));
        var early = await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default);
        Assert.Equal(issued.Current.Session.IdleExpiresAtUtc, early!.Session.IdleExpiresAtUtc);
        h.Clock.Advance(TimeSpan.FromSeconds(1));
        var due = await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default);
        Assert.Equal(issued.Current.Session.IdleExpiresAtUtc.AddMinutes(1), due!.Session.IdleExpiresAtUtc);
        h.Clock.Advance(TimeSpan.FromMinutes(29));
        Assert.NotNull(await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, false, default));
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default));
    }

    [PostgresFact]
    public async Task Absolute_expiry_is_never_extended_and_policy_is_snapshotted()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        var issued = await h.LoginAsync(); var digest = AuthenticationHarness.Digest(issued);
        h.Policy.IdleTimeout = TimeSpan.FromHours(2); h.Policy.AbsoluteLifetime = TimeSpan.FromDays(1);
        for (var i = 0; i < 16; i++)
        {
            h.Clock.Advance(TimeSpan.FromMinutes(29));
            var current = await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default);
            Assert.NotNull(current); Assert.Equal(issued.Current.Session.AbsoluteExpiresAtUtc, current.Session.AbsoluteExpiresAtUtc);
        }
        h.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Null(await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default));
    }

    [PostgresTheory]
    [InlineData("status")]
    [InlineData("password")]
    [InlineData("role")]
    [InlineData("role-add")]
    [InlineData("organization")]
    public async Task Every_supported_identity_change_revokes_all_sessions_only_for_affected_users(string kind)
    {
        var h = new AuthenticationHarness(fixture);
        var user = await h.SeedAsync(); await h.SeedAsync("other@example.test");
        var first = await h.LoginAsync(); var second = await h.LoginAsync(); var other = await h.LoginAsync("other@example.test");
        await using (var db = fixture.CreateContext())
        {
            var stored = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == user.Id);
            if (kind == "status") stored.ChangeStatus(UserStatus.Suspended);
            if (kind == "password") stored.ChangePassword(new BuildPro.Infrastructure.Identity.PasswordHashingService().Hash("replacement-fixture-only passphrase"));
            if (kind == "role") stored.RemoveRole(stored.Roles.Single().RoleId);
            if (kind == "role-add") stored.AssignRole(Role.Create(RoleCodes.Manager, "Manager fixture"), TimeProvider.System);
            if (kind == "organization") (await db.Organizations.SingleAsync(x => x.Id == user.OrganizationId)).ChangeStatus(OrganizationStatus.Inactive);
            await db.SaveChangesAsync();
        }
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(first), SessionTransport.MobileBearer, false, default));
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(second), SessionTransport.MobileBearer, false, default));
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(other), SessionTransport.MobileBearer, false, default));
        await using var reactivate = fixture.CreateContext();
        (await reactivate.Users.SingleAsync(x => x.Id == user.Id)).ChangeStatus(UserStatus.Active);
        (await reactivate.Organizations.SingleAsync(x => x.Id == user.OrganizationId)).ChangeStatus(OrganizationStatus.Active);
        await reactivate.SaveChangesAsync();
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(first), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Outer_transaction_rollback_preserves_identity_and_session()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync(); var issued = await h.LoginAsync();
        await using (var db = fixture.CreateContext())
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            (await db.Users.SingleAsync(x => x.Id == user.Id)).ChangeStatus(UserStatus.Inactive);
            await db.SaveChangesAsync();
            Assert.True(await db.AuthenticationSessions.AnyAsync(x => x.RevokedAt != null));
            await tx.RollbackAsync();
        }
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Login_rechecks_preverified_password_after_committed_change()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync();
        var before = await h.Store.FindAccountAsync("auth@example.test", default);
        await using (var db = fixture.CreateContext())
        {
            (await db.Users.SingleAsync(x => x.Id == user.Id)).ChangePassword(new BuildPro.Infrastructure.Identity.PasswordHashingService().Hash("new-fixture-only passphrase"));
            await db.SaveChangesAsync();
        }
        SessionSecret.TryDigest(SessionSecret.Generate(), out var digest);
        Assert.Null(await h.Store.CreateAsync(before!, digest, SessionTransport.MobileBearer, null, default));
        await using var verify = fixture.CreateContext(); Assert.False(await verify.AuthenticationSessions.AnyAsync());
    }

    [PostgresFact]
    public async Task Parallel_renewals_and_logout_never_resurrect_a_session()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(); var issued = await h.LoginAsync();
        var digest = AuthenticationHarness.Digest(issued); h.Clock.Advance(TimeSpan.FromMinutes(2));
        var renewals = Enumerable.Range(0, 8).Select(_ => h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default)).ToArray();
        await Task.WhenAll(renewals.Cast<Task>().Append(h.Store.RevokeAsync(digest, SessionTransport.MobileBearer, default)));
        Assert.Null(await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default));
        await using var db = fixture.CreateContext(); var stored = await db.AuthenticationSessions.SingleAsync();
        Assert.NotNull(stored.RevokedAt);
        Assert.True(stored.LastActivityAt >= stored.CreatedAt && stored.LastActivityAt < stored.AbsoluteExpiresAt);
    }

    [PostgresFact]
    public async Task Lock_wait_rechecks_time_and_cannot_renew_an_expired_session()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(); var issued = await h.LoginAsync();
        var digest = AuthenticationHarness.Digest(issued); h.Clock.Advance(TimeSpan.FromMinutes(2));
        await using var blocker = fixture.CreateContext(); await using var tx = await blocker.Database.BeginTransactionAsync();
        var id = await blocker.AuthenticationSessions.Select(x => x.Id).SingleAsync();
        await blocker.Database.SqlQuery<Guid>($"SELECT session_id AS \"Value\" FROM authentication_sessions WHERE session_id = {id} FOR UPDATE").ToListAsync();
        var pending = h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default);
        await WaitForLockAsync();
        h.Clock.Advance(TimeSpan.FromMinutes(28));
        await tx.CommitAsync();
        Assert.Null(await pending.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private async Task WaitForLockAsync()
    {
        await using var db = fixture.CreateContext();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname=current_database() AND wait_event_type='Lock'").AnyAsync(x => x > 0, timeout.Token))
            await Task.Delay(10, timeout.Token);
    }
}
