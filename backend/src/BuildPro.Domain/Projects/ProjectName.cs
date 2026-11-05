using System.Buffers;
using System.Text;

namespace BuildPro.Domain.Projects;

public static class ProjectName
{
    public const int MaxLength = 200;
    public const string BoundaryWhitespace =
        "\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680" +
        "\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A" +
        "\u2028\u2029\u202F\u205F\u3000";

    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var name = value.Trim(BoundaryWhitespace.ToCharArray());
        var length = 0;
        var remaining = name.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done)
                throw new ArgumentException("The name must contain valid Unicode text.", nameof(value));
            if (rune.Value is <= 0x1F or >= 0x7F and <= 0x9F)
                throw new ArgumentException("Control characters are not allowed in Project names.", nameof(value));
            length++;
            remaining = remaining[consumed..];
        }
        if (length is < 1 or > MaxLength)
            throw new ArgumentException("Project names require 1–200 Unicode scalar values.", nameof(value));
        return name;
    }
}
