using System.Buffers.Binary;

namespace BuildPro.Domain.Identity;

// A versioned hash value, never a plaintext password. No hashing framework leaks into Domain.
public sealed class PasswordHash
{
    public const int MinimumIterations = 220_000;
    public string Encoded { get; }

    private PasswordHash(string encoded) => Encoded = encoded;

    public static PasswordHash FromEncoded(string encoded)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encoded);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(encoded); }
        catch (FormatException) { throw new ArgumentException("An IdentityV3 password hash is required.", nameof(encoded)); }
        if (Convert.ToBase64String(bytes) != encoded)
            throw new ArgumentException("A canonical base64 password hash is required.", nameof(encoded));

        // IdentityV3 header: marker, PRF, iteration count, salt length (network byte order).
        if (bytes.Length < 61 || bytes[0] != 1
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1)) != 2
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5)) < MinimumIterations)
            throw new ArgumentException("An IdentityV3 SHA512 hash with at least 220000 iterations is required.", nameof(encoded));

        var saltLength = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(9));
        if (saltLength < 16 || saltLength > bytes.Length - 13 - 32)
            throw new ArgumentException("Invalid IdentityV3 salt or subkey length.", nameof(encoded));
        return new PasswordHash(encoded);
    }
}
