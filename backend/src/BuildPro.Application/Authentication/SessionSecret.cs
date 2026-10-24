using System.Security.Cryptography;

namespace BuildPro.Application.Authentication;

public static class SessionSecret
{
    public static string Generate() => Encode(RandomNumberGenerator.GetBytes(32));

    public static bool TryDigest(string? secret, out byte[] digest)
    {
        digest = [];
        if (secret is null || secret.Length != 43
            || secret.Any(x => !(char.IsAsciiLetterOrDigit(x) || x is '-' or '_'))) return false;
        try
        {
            var bytes = Convert.FromBase64String(secret.Replace('-', '+').Replace('_', '/') + "=");
            if (bytes.Length != 32 || Encode(bytes) != secret) return false;
            digest = SHA256.HashData(bytes);
            CryptographicOperations.ZeroMemory(bytes);
            return true;
        }
        catch (FormatException) { return false; }
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
