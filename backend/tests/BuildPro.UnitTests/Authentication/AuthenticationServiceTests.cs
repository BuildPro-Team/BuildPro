using BuildPro.Application.Authentication;
using BuildPro.Application.Identity;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;

namespace BuildPro.UnitTests.Authentication;

public sealed class AuthenticationServiceTests
{
    private const string FixturePassword = "application-fixture-only passphrase";

    [Fact]
    public async Task Unknown_wrong_inactive_suspended_and_valid_accounts_each_perform_password_verification()
    {
        var hashing = new CountingHasher();
        var store = new StoreStub();
        var service = new AuthenticationService(store, hashing, new DummyPassword(hashing), new LoginAttemptLimiter(new SessionPolicy(), TimeProvider.System));
        var account = Account(hashing);
        Assert.Null(await service.LoginAsync("fixture", FixturePassword, SessionTransport.MobileBearer, null, default));
        store.Account = account;
        Assert.Null(await service.LoginAsync("fixture", "wrong-fixture-only", SessionTransport.MobileBearer, null, default));
        store.Account = Account(hashing, UserStatus.Inactive);
        Assert.Null(await service.LoginAsync("fixture", FixturePassword, SessionTransport.MobileBearer, null, default));
        store.Account = Account(hashing, UserStatus.Suspended);
        Assert.Null(await service.LoginAsync("fixture", FixturePassword, SessionTransport.MobileBearer, null, default));
        store.Account = account;
        var issued = await service.LoginAsync("fixture", FixturePassword, SessionTransport.MobileBearer, null, default);
        Assert.NotNull(issued); Assert.Equal(5, hashing.Verifications); Assert.Equal(1, store.Creations);
        Assert.True(issued.ToString() == nameof(IssuedSession) && account.ToString() == nameof(LoginAccount));
    }

    [Fact]
    public async Task Digest_collisions_generate_fresh_secrets_with_a_bounded_retry()
    {
        var hashing = new CountingHasher(); var store = new StoreStub { Account = Account(hashing), Collisions = 2 };
        var service = new AuthenticationService(store, hashing, new DummyPassword(hashing), new LoginAttemptLimiter(new SessionPolicy(), TimeProvider.System));
        Assert.NotNull(await service.LoginAsync("fixture", FixturePassword, SessionTransport.MobileBearer, null, default));
        Assert.Equal(3, store.Creations); Assert.Equal(3, store.Digests.Count);
        store.Collisions = 10;
        await Assert.ThrowsAsync<AuthenticationUnavailableException>(() => service.LoginAsync("fixture", FixturePassword, SessionTransport.MobileBearer, null, default));
        Assert.Equal(6, store.Creations);
    }

    private static LoginAccount Account(CountingHasher hashing, UserStatus status = UserStatus.Active) => new()
    {
        User = new AuthenticatedUser(Guid.NewGuid(), "Fixture", Guid.NewGuid(), [RoleCodes.ProcurementOfficer]),
        Status = status, OrganizationStatus = OrganizationStatus.Active, PasswordHash = hashing.Hash(FixturePassword).Encoded
    };

    private sealed class CountingHasher : IPasswordHashingService
    {
        private readonly PasswordHashingService _actual = new();
        public int Verifications { get; private set; }
        public PasswordHash Hash(string password) => _actual.Hash(password);
        public bool Verify(string password, PasswordHash hash) { Verifications++; return _actual.Verify(password, hash); }
    }

    private sealed class StoreStub : IAuthenticationStore
    {
        public LoginAccount? Account { get; set; }
        public int Creations { get; private set; }
        public int Collisions { get; set; }
        public HashSet<string> Digests { get; } = [];
        public Task<string> CanonicalizeEmailAsync(string email, CancellationToken ct) => Task.FromResult(email);
        public Task<LoginAccount?> FindAccountAsync(string email, CancellationToken ct) => Task.FromResult(Account);
        public Task<CurrentSession?> CreateAsync(LoginAccount verified, byte[] digest, SessionTransport transport, byte[]? prior, CancellationToken ct)
        {
            Creations++; Digests.Add(Convert.ToHexString(digest));
            if (Collisions-- > 0) throw new SessionDigestCollisionException();
            return Task.FromResult<CurrentSession?>(new CurrentSession(verified.User,
                new SessionDeadlines(DateTime.UtcNow.AddHours(8), DateTime.UtcNow.AddMinutes(30))));
        }
        public Task<CurrentSession?> ValidateAsync(byte[] digest, SessionTransport transport, bool activity, CancellationToken ct) => throw new NotSupportedException();
        public Task RevokeAsync(byte[] digest, SessionTransport transport, CancellationToken ct) => throw new NotSupportedException();
    }
}
