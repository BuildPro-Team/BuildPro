using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BuildPro.Application.Projects;

public static class ProjectRevision
{
    public static string ForProject(ProjectView value, uint xmin) =>
        Create("p-v1", value.ProjectId.ToString("D"), value.OrganizationId.ToString("D"),
            xmin.ToString(CultureInfo.InvariantCulture), value.Name, value.Status, value.CreatedAt.ToString("O", CultureInfo.InvariantCulture));

    public static string ForMember(ProjectMemberView value, uint xmin) =>
        Create("pm-v1", value.ProjectId.ToString("D"), value.UserId.ToString("D"),
            xmin.ToString(CultureInfo.InvariantCulture), value.JoinedAt.ToString("O", CultureInfo.InvariantCulture),
            value.FullName, string.Join(",", value.BuyerRoles.Order(StringComparer.Ordinal)));

    public static bool Matches(string expected, string current) =>
        IsWellFormed(expected) && IsWellFormed(current) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(current));

    public static bool IsWellFormed(string? revision)
    {
        if (revision is null) return false;
        var split = revision.Split('.');
        if (split.Length != 2 || split[0] is not ("p-v1" or "pm-v1") || split[1].Length != 43) return false;
        if (split[1].Any(x => !char.IsAsciiLetterOrDigit(x) && x is not '-' and not '_')) return false;
        Span<byte> digest = stackalloc byte[32];
        return Convert.TryFromBase64String(split[1].Replace('-', '+').Replace('_', '/') + "=", digest, out var length) && length == 32;
    }

    private static string Create(string prefix, params string[] values)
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
        return prefix + "." + Convert.ToBase64String(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
