using BuildPro.Application.Authentication;

namespace BuildPro.Infrastructure.Authentication;

public sealed class UnavailableAuthenticationStore : IAuthenticationStore
{
    public Task<string> CanonicalizeEmailAsync(string email, CancellationToken ct) => throw new AuthenticationUnavailableException();
    public Task<LoginAccount?> FindAccountAsync(string email, CancellationToken ct) => throw new AuthenticationUnavailableException();
    public Task<CurrentSession?> CreateAsync(LoginAccount verified, byte[] digest, SessionTransport transport, byte[]? prior, CancellationToken ct) => throw new AuthenticationUnavailableException();
    public Task<CurrentSession?> ValidateAsync(byte[] digest, SessionTransport transport, bool activity, CancellationToken ct) => throw new AuthenticationUnavailableException();
    public Task RevokeAsync(byte[] digest, SessionTransport transport, CancellationToken ct) => throw new AuthenticationUnavailableException();
}
