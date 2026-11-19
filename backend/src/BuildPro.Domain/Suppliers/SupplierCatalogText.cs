using System.Buffers;
using System.Text;

namespace BuildPro.Domain.Suppliers;

public static class SupplierCatalogText
{
    private const int MaxCompanyNameScalars = 200;
    private const int MaxSkuScalars = 64;
    private const int MaxDescriptionScalars = 2000;

    public static string CompanyName(string? value)
        => Normalize(value, MaxCompanyNameScalars, "companyName", required: true, allowDescriptionControls: false)!;

    public static string? Sku(string? value)
        => Normalize(value, MaxSkuScalars, "supplierProductCode", required: false, allowDescriptionControls: false);

    public static string? Description(string? value)
        => Normalize(value, MaxDescriptionScalars, "productDescription", required: false, allowDescriptionControls: true);

    public static string? Search(string? value)
        => Normalize(value, 200, "search", required: false, allowDescriptionControls: false);

    private static string? Normalize(string? value, int limit, string parameter, bool required, bool allowDescriptionControls)
    {
        if (value is null)
        {
            if (required) throw new ArgumentNullException(parameter);
            return null;
        }

        // Validate the original input before trimming: otherwise forbidden controls at the
        // boundary (including U+0085) could disappear before validation.
        var remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done)
                throw new ArgumentException("The value must contain valid Unicode text.", parameter);

            var scalar = rune.Value;
            var isControl = scalar <= 0x1F || scalar is >= 0x7F and <= 0x9F;
            if (isControl && !(allowDescriptionControls && scalar is 0x09 or 0x0A))
                throw new ArgumentException("Control characters are not allowed.", parameter);

            remaining = remaining[consumed..];
        }

        var start = 0;
        while (start < value.Length && IsBoundaryWhitespace(value[start])) start++;
        var end = value.Length;
        while (end > start && IsBoundaryWhitespace(value[end - 1])) end--;
        var normalized = value[start..end];

        if (normalized.Length == 0)
        {
            if (required) throw new ArgumentException("A non-blank value is required.", parameter);
            return null;
        }

        var length = 0;
        remaining = normalized.AsSpan();
        while (!remaining.IsEmpty)
        {
            // Validity was already checked on the complete original string.
            Rune.DecodeFromUtf16(remaining, out _, out var consumed);
            remaining = remaining[consumed..];
            if (++length > limit)
                throw new ArgumentException($"Maximum length is {limit} Unicode scalars.", parameter);
        }

        return normalized;
    }

    private static bool IsBoundaryWhitespace(char value) => value is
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
}
