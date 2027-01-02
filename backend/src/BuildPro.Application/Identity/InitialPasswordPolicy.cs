using System.Buffers;
using System.Globalization;
using System.Text;

namespace BuildPro.Application.Identity;

/// <summary>
/// Approved initial-password policy for administrator-created business accounts. The rules are the operator
/// provisioning tool's credential policy (scripts/account-provisioning PasswordPolicy); after branch integration that
/// tool should delegate to this class so one rule set remains. Hashing always uses <see cref="IPasswordHashingService"/>.
/// The password is never echoed: callers receive a fixed reason code only.
/// </summary>
public static class InitialPasswordPolicy
{
    public const int MinimumLength = 15;
    public const int MaximumLength = 128;

    public const string TooShort = "TOO_SHORT";
    public const string TooLong = "TOO_LONG";
    public const string InvalidCharacters = "INVALID_CHARACTERS";
    public const string SurroundingWhitespace = "SURROUNDING_WHITESPACE";
    public const string Common = "COMMON";
    public const string MatchesIdentity = "MATCHES_IDENTITY";

    private static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012345", "passwordpassword", "qwertyuiopasdfgh", "buildprobuildpro"
    };

    /// <summary>Returns a fixed reason code, or null when the password is acceptable.</summary>
    public static string? Problem(string? password, string? email, string? fullName)
    {
        if (string.IsNullOrEmpty(password)) return TooShort;
        var length = 0;
        for (var remaining = password.AsSpan(); !remaining.IsEmpty; length++)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done) return InvalidCharacters;
            if (Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned)
                return InvalidCharacters;
            remaining = remaining[consumed..];
        }
        if (length < MinimumLength) return TooShort;
        if (length > MaximumLength) return TooLong;
        if (password.Trim().Length != password.Length) return SurroundingWhitespace;
        if (Weak.Contains(password)) return Common;
        var localPart = email?.Split('@', 2)[0];
        if (string.Equals(password, email, StringComparison.OrdinalIgnoreCase)
            || string.Equals(password, localPart, StringComparison.OrdinalIgnoreCase)
            || string.Equals(password, fullName, StringComparison.OrdinalIgnoreCase))
            return MatchesIdentity;
        return null;
    }
}
