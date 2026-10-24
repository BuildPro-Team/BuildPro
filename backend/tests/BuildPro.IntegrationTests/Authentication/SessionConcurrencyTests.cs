using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.IntegrationTests.Authentication;

[Collection("PostgreSQL")]
public sealed class SessionConcurrencyTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Login_waiting_for_committed_deactivation_cannot_issue_a_session()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync();
        var before = await h.Store.FindAccountAsync("auth@example.test", default);
        await using var writer = fixture.CreateContext(); await using var tx = await writer.Database.BeginTransactionAsync();
        (await writer.Users.SingleAsync(x => x.Id == user.Id)).ChangeStatus(UserStatus.Inactive);
        await writer.SaveChangesAsync();
        SessionSecret.TryDigest(SessionSecret.Generate(), out var digest);
        var pending = h.Store.CreateAsync(before!, digest, SessionTransport.MobileBearer, null, default);
        await WaitForLockAsync(); await tx.CommitAsync();
        Assert.Null(await pending.WaitAsync(TimeSpan.FromSeconds(10)));
        await using var verify = fixture.CreateContext(); Assert.False(await verify.AuthenticationSessions.AnyAsync());
    }

    [PostgresFact]
    public async Task Organization_disable_waits_for_new_user_then_denies_its_login()
    {
        var h = new AuthenticationHarness(fixture); var existing = await h.SeedAsync(); var issued = await h.LoginAsync();
        await using var creator = fixture.CreateContext(); await using var tx = await creator.Database.BeginTransactionAsync();
        var organization = await creator.Organizations.SingleAsync(x => x.Id == existing.OrganizationId);
        var role = await creator.Roles.SingleAsync();
        var user = User.CreateBusinessUser(organization, "Concurrent fixture", "created@example.test",
            new PasswordHashingService().Hash(AuthenticationHarness.Password), UserStatus.Active, TimeProvider.System);
        user.AssignRole(role, TimeProvider.System); creator.Add(user); await creator.SaveChangesAsync();
        await using var writer = fixture.CreateContext();
        (await writer.Organizations.SingleAsync(x => x.Id == existing.OrganizationId)).ChangeStatus(OrganizationStatus.Inactive);
        var disabling = writer.SaveChangesAsync();
        await WaitForLockAsync(); await tx.CommitAsync(); await disabling.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Null(await h.Service.LoginAsync("created@example.test", AuthenticationHarness.Password, SessionTransport.MobileBearer, null, default));
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Failed_identity_invariant_rolls_back_revocation_to_the_callers_savepoint()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync("platform@example.test", platform: true);
        var issued = await h.LoginAsync("platform@example.test");
        await using var writer = fixture.CreateContext(); await using var tx = await writer.Database.BeginTransactionAsync();
        writer.Add(Organization.Create("Retained outer work", OrganizationType.Supplier, OrganizationStatus.Active, TimeProvider.System));
        await writer.SaveChangesAsync();
        writer.UserRoles.Remove(await writer.UserRoles.SingleAsync(x => x.UserId == user.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.SaveChangesAsync());
        writer.ChangeTracker.Clear();
        Assert.False(await writer.AuthenticationSessions.AnyAsync(x => x.RevokedAt != null));
        Assert.Single(await writer.UserRoles.ToListAsync());
        await tx.CommitAsync();
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Existing_guarded_organization_reassignment_revokes_sessions_without_a_new_endpoint()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync(); var other = await h.SeedAsync("other@example.test");
        var issued = await h.LoginAsync();
        await using (var writer = fixture.CreateContext())
        {
            var stored = await writer.Users.SingleAsync(x => x.Id == user.Id);
            writer.Entry(stored).Property(x => x.OrganizationId).CurrentValue = other.OrganizationId;
            await writer.SaveChangesAsync();
        }
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
        var fresh = await h.LoginAsync(); Assert.Equal(other.OrganizationId, fresh.Current.User.OrganizationId);
    }

    [PostgresFact]
    public async Task Identity_writer_retries_if_membership_changes_while_waiting_for_the_user_lock()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync();
        var other = await h.SeedAsync("other@example.test");
        await using var mover = fixture.CreateContext(); await using var tx = await mover.Database.BeginTransactionAsync();
        var moved = await mover.Users.SingleAsync(x => x.Id == user.Id);
        mover.Entry(moved).Property(x => x.OrganizationId).CurrentValue = other.OrganizationId;
        await mover.SaveChangesAsync();
        await using var writer = fixture.CreateContext();
        (await writer.Users.SingleAsync(x => x.Id == user.Id)).ChangeStatus(UserStatus.Inactive);
        var pending = writer.SaveChangesAsync();
        await WaitForLockAsync(); await tx.CommitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
        await using var verify = fixture.CreateContext(); var stored = await verify.Users.SingleAsync(x => x.Id == user.Id);
        Assert.Equal(other.OrganizationId, stored.OrganizationId); Assert.Equal(UserStatus.Active, stored.Status);
    }

    [PostgresFact]
    public async Task Web_reauthentication_revokes_presented_session_and_uses_database_email_normalization()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync("\vÜSERİ@EXAMPLE.TEST\t");
        var email = await h.Store.CanonicalizeEmailAsync("\vÜSERİ@EXAMPLE.TEST\t", default);
        var first = await h.LoginAsync(email, SessionTransport.WebCookie);
        var next = await h.Service.LoginAsync(email, AuthenticationHarness.Password, SessionTransport.WebCookie, AuthenticationHarness.Digest(first), default);
        Assert.NotNull(next);
        Assert.Null(await h.Store.ValidateAsync(AuthenticationHarness.Digest(first), SessionTransport.WebCookie, false, default));
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(next), SessionTransport.WebCookie, false, default));
    }

    [PostgresFact]
    public async Task Digest_collision_and_direct_tracked_session_mutation_cannot_replace_an_issued_session()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(); var issued = await h.LoginAsync();
        var account = await h.Store.FindAccountAsync("auth@example.test", default);
        await Assert.ThrowsAsync<SessionDigestCollisionException>(() => h.Store.CreateAsync(account!, AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, null, default));
        await using var writer = fixture.CreateContext(); var row = await writer.AuthenticationSessions.SingleAsync();
        writer.Entry(row).Property(x => x.LastActivityAt).CurrentValue = row.CreatedAt.AddMinutes(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.SaveChangesAsync());
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Concurrent_due_activity_commits_one_write_and_read_only_validation_commits_none()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(); var issued = await h.LoginAsync();
        var digest = AuthenticationHarness.Digest(issued);
        for (var i = 0; i < 3; i++) await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default);
        Assert.Equal(0, h.Factory.Writes.ActivityWrites);
        h.Clock.Advance(TimeSpan.FromMinutes(2));
        await h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, false, default);
        Assert.Equal(0, h.Factory.Writes.ActivityWrites);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => h.Store.ValidateAsync(digest, SessionTransport.MobileBearer, true, default)));
        Assert.All(results, Assert.NotNull);
        Assert.Equal(1, h.Factory.Writes.ActivityWrites);
    }

    [PostgresFact]
    public async Task Production_clock_reads_utc_from_primary_and_database_constraints_reject_invalid_session_data()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(); var issued = await h.LoginAsync();
        var now = await new BuildPro.Infrastructure.Authentication.PostgresSessionClock(h.Factory).UtcNowAsync(default);
        Assert.Equal(DateTimeKind.Utc, now.Kind); Assert.InRange(Math.Abs((DateTime.UtcNow - now).TotalSeconds), 0, 5);
        await using var db = fixture.CreateContext(); var row = await db.AuthenticationSessions.SingleAsync();
        var invalid = new byte[31];
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE authentication_sessions SET token_hash = {invalid} WHERE session_id = {row.Id}"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE authentication_sessions SET last_activity_at = absolute_expires_at WHERE session_id = {row.Id}"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE authentication_sessions SET transport = {'X'} WHERE session_id = {row.Id}"));
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
    }

    private async Task WaitForLockAsync()
    {
        await using var db = fixture.CreateContext(); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname=current_database() AND wait_event_type='Lock'").AnyAsync(x => x > 0, timeout.Token))
            await Task.Delay(10, timeout.Token);
    }
}
