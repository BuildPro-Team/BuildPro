using BuildPro.Application.Authentication;

namespace BuildPro.Infrastructure.Authentication;

public sealed class AuthenticationSession
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public byte[] TokenHash { get; private set; } = [];
    public SessionTransport Transport { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime LastActivityAt { get; private set; }
    public int IdleTimeoutSeconds { get; private set; }
    public DateTime AbsoluteExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    private AuthenticationSession() { }

    internal static AuthenticationSession Create(Guid userId, byte[] digest, SessionTransport transport,
        DateTime now, SessionPolicy policy) => new()
        {
            Id = Guid.CreateVersion7(), UserId = userId, TokenHash = digest.ToArray(), Transport = transport,
            CreatedAt = now, LastActivityAt = now, IdleTimeoutSeconds = (int)policy.IdleTimeout.TotalSeconds,
            AbsoluteExpiresAt = now + policy.AbsoluteLifetime
        };
    public override string ToString() => nameof(AuthenticationSession);
}
