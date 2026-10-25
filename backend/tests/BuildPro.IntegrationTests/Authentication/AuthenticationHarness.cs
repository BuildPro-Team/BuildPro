using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace BuildPro.IntegrationTests.Authentication;

[CollectionDefinition("PostgreSQL", DisableParallelization = true)]
public sealed class PostgresCollection;

public sealed class TestSessionClock : ISessionClock
{
    private long _ticks = DateTime.UtcNow.Ticks / 10 * 10; // PostgreSQL timestamp precision is one microsecond.
    public DateTime Now => new(Interlocked.Read(ref _ticks), DateTimeKind.Utc);
    public void Advance(TimeSpan duration) => Interlocked.Add(ref _ticks, duration.Ticks);
    public Task<DateTime> UtcNowAsync(CancellationToken ct) => Task.FromResult(Now);
}

public sealed class TestContextFactory(PostgresFixture fixture) : IDbContextFactory<BuildProDbContext>
{
    public SessionWriteCounter Writes { get; } = new();
    public BuildProDbContext CreateDbContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
        .UseNpgsql(fixture.ConnectionString).AddInterceptors(Writes).Options);
    public Task<BuildProDbContext> CreateDbContextAsync(CancellationToken ct = default) => Task.FromResult(CreateDbContext());
}

public sealed class SessionWriteCounter : DbCommandInterceptor
{
    private int _activityWrites;
    public int ActivityWrites => Volatile.Read(ref _activityWrites);
    public bool FailActivityWrites { get; set; }
    public bool FailSessionReads { get; set; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
    {
        if (command.CommandText.StartsWith("UPDATE authentication_sessions AS s SET last_activity_at", StringComparison.Ordinal))
        {
            if (FailActivityWrites) throw new Npgsql.NpgsqlException("Synthetic activity storage failure.");
            Interlocked.Increment(ref _activityWrites);
        }
        else if (FailSessionReads && command.CommandText.Contains("authentication_sessions", StringComparison.Ordinal))
            throw new Npgsql.NpgsqlException("Synthetic session read failure.");
        return ValueTask.FromResult(result);
    }
}

public sealed class AuthenticationHarness
{
    public const string Password = "authentication-fixture-only passphrase";
    private static readonly PasswordHash TestHash = new PasswordHashingService().Hash(Password);
    private readonly PostgresFixture _fixture;
    public SessionPolicy Policy { get; } = new();
    public TestSessionClock Clock { get; } = new();
    public TestContextFactory Factory { get; }
    public PostgresAuthenticationStore Store { get; }
    public AuthenticationService Service { get; }

    public AuthenticationHarness(PostgresFixture fixture)
    {
        _fixture = fixture;
        Factory = new(fixture);
        Store = new(Factory, Clock, Policy);
        var hashing = new PasswordHashingService();
        Service = new(Store, hashing, new DummyPassword(hashing), new LoginAttemptLimiter(Policy, TimeProvider.System));
    }

    public async Task<User> SeedAsync(string email = "auth@example.test", string roleCode = RoleCodes.ProcurementOfficer,
        UserStatus status = UserStatus.Active, OrganizationStatus organizationStatus = OrganizationStatus.Active, bool platform = false)
    {
        await using var db = _fixture.CreateContext();
        var code = platform ? RoleCodes.SystemAdministrator : roleCode;
        var role = await db.Roles.SingleOrDefaultAsync(x => x.Code == code) ?? Role.Create(code, "Fixture role");
        var organization = Organization.Create("Fixture tenant", OrganizationType.ConstructionCompany, organizationStatus, TimeProvider.System);
        var user = platform
            ? User.CreatePlatformAdministrator("Platform fixture", email, TestHash, status, role, TimeProvider.System)
            : User.CreateBusinessUser(organization, "User fixture", email, TestHash, status, TimeProvider.System);
        if (!platform) { user.AssignRole(role, TimeProvider.System); db.Add(organization); }
        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public async Task<IssuedSession> LoginAsync(string email = "auth@example.test", SessionTransport transport = SessionTransport.MobileBearer)
    {
        var result = await Service.LoginAsync(email, Password, transport, null, default);
        Assert.True(result is not null, "Fixture login failed.");
        return result!;
    }

    public static byte[] Digest(IssuedSession issued)
    {
        Assert.True(SessionSecret.TryDigest(issued.Secret, out var digest));
        return digest;
    }
}
