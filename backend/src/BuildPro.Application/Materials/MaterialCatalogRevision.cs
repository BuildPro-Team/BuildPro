using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BuildPro.Application.Materials;

public sealed record VersionedCatalogResource<T>(T Value, string Revision);

public static class MaterialCatalogRevision
{
    public static string ForCategory(MaterialCategoryView category, uint xmin)
        => Create("mc-v1", category.MaterialCategoryId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture), category.Name);

    public static string ForMaterial(MaterialView material, uint materialXmin, uint categoryXmin)
        => Create("m-v1", material.MaterialId.ToString("D"), materialXmin.ToString(CultureInfo.InvariantCulture),
            material.MaterialCategoryId.ToString("D"), categoryXmin.ToString(CultureInfo.InvariantCulture), material.MaterialCategoryName,
            material.Name, material.DefaultUnit, material.Specification);

    public static bool IsWellFormed(string value)
    {
        var separator = value.IndexOf('.', StringComparison.Ordinal);
        if (separator < 1 || value[(separator + 1)..].Length != 43
            || value[..separator] is not ("mc-v1" or "m-v1")) return false;
        if (value[(separator + 1)..].Any(character => !char.IsAsciiLetterOrDigit(character)
            && character is not '-' and not '_')) return false;
        Span<byte> digest = stackalloc byte[32];
        return Convert.TryFromBase64String(value[(separator + 1)..].Replace('-', '+').Replace('_', '/') + "=", digest, out var written)
            && written == digest.Length;
    }

    public static bool Matches(string expected, string actual)
        => IsWellFormed(expected) && IsWellFormed(actual)
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(actual));

    private static string Create(string prefix, params string?[] values)
    {
        using var stream = new MemoryStream();
        Span<byte> length = stackalloc byte[4];
        foreach (var value in values)
        {
            var bytes = value is null ? [] : Encoding.UTF8.GetBytes(value);
            BinaryPrimitives.WriteInt32BigEndian(length, value is null ? -1 : bytes.Length);
            stream.Write(length);
            stream.Write(bytes);
        }
        var digest = SHA256.HashData(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
        return prefix + "." + Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
