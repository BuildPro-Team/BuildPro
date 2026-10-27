using System.Buffers;
using System.Text;

namespace BuildPro.Domain.Materials;

public sealed class MaterialCategory
{
    public const int MaxNameLength = 100;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;

    private MaterialCategory() { }

    public static MaterialCategory Create(string name)
        => new()
        {
            Id = Guid.CreateVersion7(),
            Name = MaterialCatalogText.Required(name, MaxNameLength, nameof(name))
        };

    public bool Rename(string name)
    {
        var normalized = MaterialCatalogText.Required(name, MaxNameLength, nameof(name));
        if (string.Equals(Name, normalized, StringComparison.Ordinal))
        {
            return false;
        }

        Name = normalized;
        return true;
    }
}

internal static class MaterialCatalogText
{
    public static string Required(string value, int maxLength, string parameter, bool rejectControls = false)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        RejectNullCharacter(value, parameter);
        if (rejectControls && value.Any(char.IsControl))
        {
            throw new ArgumentException("Control characters are not allowed.", parameter);
        }

        var normalized = TrimBoundaryWhitespace(value);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("A value is required.", parameter);
        }

        ValidateLength(normalized, maxLength, parameter);
        return normalized;
    }

    public static string? Optional(string? value, int maxLength, string parameter)
    {
        if (value is null)
        {
            return null;
        }

        RejectNullCharacter(value, parameter);
        var normalized = TrimBoundaryWhitespace(value);
        if (normalized.Length == 0)
        {
            return null;
        }

        ValidateLength(normalized, maxLength, parameter);
        return normalized;
    }

    private static string TrimBoundaryWhitespace(string value)
    {
        var start = 0;
        while (start < value.Length && IsCatalogWhitespace(value[start]))
        {
            start++;
        }

        var end = value.Length - 1;
        while (end >= start && IsCatalogWhitespace(value[end]))
        {
            end--;
        }

        return value[start..(end + 1)];
    }

    private static void RejectNullCharacter(string value, string parameter)
    {
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The null character is not allowed.", parameter);
        }
    }

    private static bool IsCatalogWhitespace(char value) => value is
        (>= '\u0009' and <= '\u000D') or
        '\u0020' or
        '\u0085' or
        '\u00A0' or
        '\u1680' or
        (>= '\u2000' and <= '\u200A') or
        '\u2028' or
        '\u2029' or
        '\u202F' or
        '\u205F' or
        '\u3000';

    private static void ValidateLength(string value, int maxLength, string parameter)
    {
        var length = 0;
        var remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(remaining, out _, out var consumed);
            if (status != OperationStatus.Done)
            {
                throw new ArgumentException("The value must contain valid Unicode text.", parameter);
            }

            length++;
            remaining = remaining[consumed..];
        }

        if (length > maxLength)
        {
            throw new ArgumentException($"Maximum length is {maxLength} Unicode characters.", parameter);
        }
    }
}
