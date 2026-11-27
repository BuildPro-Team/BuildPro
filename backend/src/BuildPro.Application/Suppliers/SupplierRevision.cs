using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BuildPro.Application.Suppliers;

public static class SupplierRevision
{
    private const string Prefix = "sc-v1.";

    public static string ForProfile(OwnSupplier value, uint xmin) => Create(
        "supplier", value.SupplierId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture),
        value.CompanyName, value.Status);

    public static string ForListing(OwnListing value, uint xmin) => Create(
        "listing", value.SupplierMaterialId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture),
        value.MaterialId.ToString("D"), value.SupplierProductCode, value.AvailabilityStatus, value.ProductDescription);

    public static bool IsWellFormed(string? revision) =>
        revision is { Length: 49 } && revision.StartsWith(Prefix, StringComparison.Ordinal)
        && revision.AsSpan(Prefix.Length, 42).IndexOfAnyExcept(
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_") < 0
        // The final character of an unpadded 32-byte digest has two zero padding bits.
        && "AEIMQUYcgkosw048".Contains(revision[^1]);

    public static bool Matches(string? expected, string current) =>
        IsWellFormed(expected) && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected!), Encoding.ASCII.GetBytes(current));

    private static string Create(params string?[] fields)
    {
        using var payload = new MemoryStream();
        Span<byte> length = stackalloc byte[4];
        foreach (var field in fields)
        {
            var bytes = field is null ? null : Encoding.UTF8.GetBytes(field);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes?.Length ?? -1);
            payload.Write(length);
            if (bytes is not null) payload.Write(bytes);
        }
        return Prefix + Convert.ToBase64String(SHA256.HashData(payload.GetBuffer().AsSpan(0, (int)payload.Length)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
