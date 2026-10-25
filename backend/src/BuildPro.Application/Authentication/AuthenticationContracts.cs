using BuildPro.Domain.Identity;

namespace BuildPro.Application.Authentication;

public enum SessionTransport { WebCookie, MobileBearer }
public sealed record AuthenticatedUser(Guid Id, string FullName, Guid? OrganizationId, string[] Roles);
public sealed record SessionDeadlines(DateTime AbsoluteExpiresAtUtc, DateTime IdleExpiresAtUtc);
public sealed record CurrentSession(AuthenticatedUser User, SessionDeadlines Session);

// Credential-bearing objects deliberately have no generated record ToString().
public sealed class LoginAccount
{
    public required AuthenticatedUser User { get; init; }
    public required string PasswordHash { get; init; }
    public UserStatus Status { get; init; }
    public OrganizationStatus? OrganizationStatus { get; init; }
    public bool Eligible => Status == UserStatus.Active && (User.OrganizationId.HasValue
        ? OrganizationStatus == BuildPro.Domain.Identity.OrganizationStatus.Active
        : User.Roles.Contains(RoleCodes.SystemAdministrator));
    public override string ToString() => nameof(LoginAccount);
}

public sealed class IssuedSession(string secret, CurrentSession current)
{
    public string Secret { get; } = secret;
    public CurrentSession Current { get; } = current;
    public override string ToString() => nameof(IssuedSession);
}

public interface IAuthenticationStore
{
    Task<string> CanonicalizeEmailAsync(string email, CancellationToken cancellationToken);
    Task<LoginAccount?> FindAccountAsync(string canonicalEmail, CancellationToken cancellationToken);
    Task<CurrentSession?> CreateAsync(LoginAccount verified, byte[] digest, SessionTransport transport,
        byte[]? replacedWebDigest, CancellationToken cancellationToken);
    Task<CurrentSession?> ValidateAsync(byte[] digest, SessionTransport transport, bool activity, CancellationToken cancellationToken);
    Task RevokeAsync(byte[] digest, SessionTransport transport, CancellationToken cancellationToken);
}

public interface ISessionClock
{
    Task<DateTime> UtcNowAsync(CancellationToken cancellationToken);
}

public sealed class AuthenticationUnavailableException() : Exception("Authentication is temporarily unavailable.");
public sealed class SessionDigestCollisionException() : Exception("Session issuance must be retried.");
public sealed class AuthenticationTransportException() : Exception("Conflicting authentication transport.");
public sealed class LoginRateLimitException(int retryAfterSeconds) : Exception("Login attempt limit exceeded.")
{
    public int RetryAfterSeconds { get; } = Math.Max(1, retryAfterSeconds);
}
