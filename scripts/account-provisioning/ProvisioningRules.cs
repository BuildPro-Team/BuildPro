using System.Globalization;
using System.Text;
using BuildPro.Domain.Identity;

namespace BuildPro.AccountProvisioning;

/// <summary>Database-free validation shared by every command. Domain construction rules still apply afterwards.</summary>
internal static class ProvisioningRules
{
    private static readonly IReadOnlyDictionary<string, string> RoleTokens = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["manager"] = RoleCodes.Manager,
        ["procurement-officer"] = RoleCodes.ProcurementOfficer,
        ["site-engineer"] = RoleCodes.SiteEngineer,
        ["supplier"] = RoleCodes.Supplier
    };

    private static readonly IReadOnlySet<string> ConstructionRoles = new HashSet<string>(StringComparer.Ordinal)
        { RoleCodes.Manager, RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer };

    private static readonly IReadOnlySet<string> SupplierRoles = new HashSet<string>(StringComparer.Ordinal)
        { RoleCodes.Supplier };

    public static OrganizationType ParseOrganizationType(string value) => value switch
    {
        "construction" => OrganizationType.ConstructionCompany,
        "supplier" => OrganizationType.Supplier,
        _ => throw ProvisioningFailure.Usage("invalid-organization-type", "--type must be 'construction' or 'supplier'.")
    };

    /// <summary>Parses a comma-separated role list into distinct, supported business role codes.</summary>
    public static IReadOnlyList<string> ParseRoles(string value)
    {
        var tokens = value.Split(',', StringSplitOptions.TrimEntries);
        if (tokens.Length == 0 || tokens.Any(string.IsNullOrEmpty))
            throw ProvisioningFailure.Usage("empty-role", "--roles must list at least one role without empty entries.");
        var codes = new List<string>();
        foreach (var token in tokens)
        {
            var normalized = token.ToLowerInvariant().Replace('_', '-');
            if (normalized is "system-administrator" or "administrator" or "admin")
                throw ProvisioningFailure.Rejected("administrator-not-provisionable",
                    "System Administrator accounts cannot be provisioned or assigned with this tool.");
            if (!RoleTokens.TryGetValue(normalized, out var code))
                throw ProvisioningFailure.Usage("unknown-role",
                    "Unknown role. Use manager, procurement-officer, site-engineer or supplier.");
            if (codes.Contains(code))
                throw ProvisioningFailure.Usage("duplicate-role", "Each role may be listed only once.");
            codes.Add(code);
        }
        return codes;
    }

    /// <summary>Rejects any role that does not belong to the organization's type.</summary>
    public static void EnsureCompatible(OrganizationType type, IReadOnlyCollection<string> roleCodes)
    {
        if (roleCodes.Count == 0)
            throw ProvisioningFailure.Usage("empty-role", "At least one role is required.");
        if (roleCodes.Contains(RoleCodes.SystemAdministrator))
            throw ProvisioningFailure.Rejected("administrator-not-provisionable",
                "System Administrator accounts cannot be provisioned or assigned with this tool.");
        var allowed = type switch
        {
            OrganizationType.ConstructionCompany => ConstructionRoles,
            OrganizationType.Supplier => SupplierRoles,
            _ => throw ProvisioningFailure.Rejected("unsupported-organization-type", "Unsupported organization type.")
        };
        if (roleCodes.Any(code => !allowed.Contains(code)))
            throw ProvisioningFailure.Rejected("role-organization-mismatch", type == OrganizationType.Supplier
                ? "Supplier organizations accept only the Supplier role."
                : "Construction organizations accept only Manager, Procurement Officer and Site Engineer roles.");
    }

    public static string RequiredName(string value, string option)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0 || trimmed.EnumerateRunes().Count() > 200 || HasControl(trimmed))
            throw ProvisioningFailure.Usage("invalid-name", $"{option} must be 1-200 characters without control characters.");
        return trimmed;
    }

    /// <summary>
    /// Minimal syntactic screening only. Canonicalization and uniqueness remain the database's job
    /// (PostgreSQL lower/btrim and ux_users_email), so the value is passed to the domain unchanged.
    /// </summary>
    public static string RequiredEmail(string value)
    {
        var at = value.IndexOf('@');
        if (value.Length is 0 or > 254 || at <= 0 || at != value.LastIndexOf('@') || at == value.Length - 1
            || value.Any(char.IsWhiteSpace) || HasControl(value) || !value[(at + 1)..].Contains('.'))
            throw ProvisioningFailure.Usage("invalid-email", "--email must be a single address of at most 254 characters.");
        if (value.EndsWith("@buildpro.test", StringComparison.OrdinalIgnoreCase))
            throw ProvisioningFailure.Rejected("demo-email", "Demonstration email domains cannot be provisioned on a pilot target.");
        return value;
    }

    public static Guid RequiredId(string value, string option) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty
            ? id : throw ProvisioningFailure.Usage("invalid-id", $"{option} must be a non-empty UUID.");

    private static bool HasControl(string value) => value.EnumerateRunes().Any(r => Rune.IsControl(r)
        || Rune.GetUnicodeCategory(r) is UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned);

    internal static bool ContainsControl(string value) => HasControl(value);
}

/// <summary>
/// Proposed initial-credential policy. This policy needs product approval before real accounts are created.
/// </summary>
internal static class PasswordPolicy
{
    public const int MinimumLength = 15;
    public const int MaximumLength = 128;

    private static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012345", "passwordpassword", "qwertyuiopasdfgh", "buildprobuildpro"
    };

    /// <summary>Returns a fixed rejection reason, or null when acceptable. The password is never echoed.</summary>
    public static string? Problem(string password, string? email, string? fullName)
    {
        var length = 0;
        for (var remaining = password.AsSpan(); !remaining.IsEmpty; length++)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done)
                return "Enter valid Unicode characters.";
            remaining = remaining[consumed..];
        }
        if (length < MinimumLength) return $"Use at least {MinimumLength} characters.";
        if (length > MaximumLength) return $"Use at most {MaximumLength} characters.";
        if (ProvisioningRules.ContainsControl(password)) return "Control or invisible formatting characters are not allowed.";
        if (password.Trim().Length != password.Length) return "Leading or trailing whitespace is not allowed.";
        if (Weak.Contains(password)) return "That password is a commonly guessed value.";
        var localPart = email?.Split('@', 2)[0];
        if (string.Equals(password, email, StringComparison.OrdinalIgnoreCase)
            || string.Equals(password, localPart, StringComparison.OrdinalIgnoreCase)
            || string.Equals(password, fullName, StringComparison.OrdinalIgnoreCase))
            return "Choose a password distinct from the account's name and email.";
        return null;
    }
}
