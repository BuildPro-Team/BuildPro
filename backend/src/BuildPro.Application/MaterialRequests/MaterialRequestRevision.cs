using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BuildPro.Application.MaterialRequests;

// One strong aggregate revision per request (proposed MR-D06 refinement): it covers the header,
// the request row version and every line (id, row version and content). Any line change
// therefore changes the parent tag, so a submit based on an earlier item set cannot succeed.
public static class MaterialRequestRevision
{
    public const string Prefix = "mr-v1";

    public sealed record ItemVersion(MaterialRequestItemView Item, uint Xmin);

    public static string For(MaterialRequestView request, uint requestXmin, IEnumerable<ItemVersion> items)
    {
        var values = new List<string>
        {
            request.MaterialRequestId.ToString("D"), request.ProjectId.ToString("D"), request.RequestedByUserId.ToString("D"),
            request.Status, request.RequiredDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            request.CreatedAt.ToString("O", CultureInfo.InvariantCulture), requestXmin.ToString(CultureInfo.InvariantCulture)
        };
        if (request.TaskId is Guid taskId) values.AddRange(["task", taskId.ToString("D")]);
        foreach (var version in items.OrderBy(x => x.Item.MaterialRequestItemId))
        {
            var item = version.Item;
            values.AddRange([item.MaterialRequestItemId.ToString("D"), item.MaterialId.ToString("D"), item.RequestedQuantity,
                item.Unit, item.Specification is null ? "\0" : "+" + item.Specification, version.Xmin.ToString(CultureInfo.InvariantCulture)]);
        }
        return Create(values);
    }

    public static bool Matches(string expected, string current) =>
        IsWellFormed(expected) && IsWellFormed(current) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(current));

    public static bool IsWellFormed(string? revision)
    {
        if (revision is null) return false;
        var split = revision.Split('.');
        if (split.Length != 2 || split[0] != Prefix || split[1].Length != 43) return false;
        if (split[1].Any(x => !char.IsAsciiLetterOrDigit(x) && x is not '-' and not '_')) return false;
        Span<byte> digest = stackalloc byte[32];
        return Convert.TryFromBase64String(split[1].Replace('-', '+').Replace('_', '/') + "=", digest, out var length) && length == 32;
    }

    private static string Create(IEnumerable<string> values)
    {
        using var buffer = new MemoryStream();
        Span<byte> length = stackalloc byte[4];
        foreach (var value in values)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            buffer.Write(length);
            buffer.Write(bytes);
        }
        return Prefix + "." + Convert.ToBase64String(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
