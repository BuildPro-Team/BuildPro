using System.Security.Cryptography;
using BuildPro.Application.Identity;
using BuildPro.Domain.Identity;

namespace BuildPro.Application.Authentication;

public sealed class DummyPassword(IPasswordHashingService hashing)
{
    public PasswordHash Hash { get; } = hashing.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    public override string ToString() => nameof(DummyPassword);
}

public sealed class AuthenticationService(IAuthenticationStore store, IPasswordHashingService hashing,
    DummyPassword dummy, LoginAttemptLimiter limiter)
{
    public async Task<IssuedSession?> LoginAsync(string email, string password, SessionTransport transport,
        byte[]? replacedWebDigest, CancellationToken cancellationToken)
    {
        var canonical = await store.CanonicalizeEmailAsync(email, cancellationToken);
        limiter.Account(canonical);
        var account = await store.FindAccountAsync(canonical, cancellationToken);
        var hash = account is null ? dummy.Hash : PasswordHash.FromEncoded(account.PasswordHash);
        var valid = hashing.Verify(password, hash);
        if (!valid || account is null || !account.Eligible) return null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var secret = SessionSecret.Generate();
            SessionSecret.TryDigest(secret, out var digest);
            try
            {
                var session = await store.CreateAsync(account, digest, transport, replacedWebDigest, cancellationToken);
                return session is null ? null : new IssuedSession(secret, session);
            }
            catch (SessionDigestCollisionException) { }
        }
        throw new AuthenticationUnavailableException();
    }
}
