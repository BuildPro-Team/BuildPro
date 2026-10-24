using BuildPro.Application.Identity;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BuildPro.Infrastructure.Identity;

public sealed class PasswordHashingService : IPasswordHashingService
{
    private readonly PasswordHasher<object> _hasher = new(Options.Create(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = PasswordHash.MinimumIterations
    }));
    private static readonly object HashingContext = new();

    public PasswordHash Hash(string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        return PasswordHash.FromEncoded(_hasher.HashPassword(HashingContext, password));
    }

    public bool Verify(string password, PasswordHash hash)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(hash);
        return _hasher.VerifyHashedPassword(HashingContext, hash.Encoded, password)
            != PasswordVerificationResult.Failed;
    }
}
