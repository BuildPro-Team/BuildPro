using System.Globalization;
using System.Text.RegularExpressions;

namespace BuildPro.Domain.MaterialRequests;

// MR-D03: an exact, strictly positive decimal carried as an ASCII string. At most fifteen
// integer digits and three fractional digits; no sign, exponent, NaN, Infinity, leading
// zeros or rounding. The decimal keeps the client's scale ("250.500" stays "250.500").
public readonly partial record struct RequestedQuantity
{
    public const int MaxIntegerDigits = 15;
    public const int MaxFractionDigits = 3;

    public decimal Value { get; }

    private RequestedQuantity(decimal value) => Value = value;

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Grammar();

    public static bool TryParse(string? text, out RequestedQuantity quantity)
    {
        quantity = default;
        if (text is null || text.Length > 19 || !Grammar().IsMatch(text)) return false;
        var value = decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (value <= 0) return false;
        quantity = new RequestedQuantity(value);
        return true;
    }

    // Checks the stored *scale*, not numeric equality: decimal.Round(1.0000m, 3) == 1.0000m is true,
    // so an equality test would accept a four-digit scale that the contract forbids.
    public static RequestedQuantity FromStored(decimal value)
    {
        if (value <= 0 || value >= 1_000_000_000_000_000m || value.Scale > MaxFractionDigits)
            throw new ArgumentOutOfRangeException(nameof(value), "Stored quantity violates the contract.");
        return new RequestedQuantity(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
