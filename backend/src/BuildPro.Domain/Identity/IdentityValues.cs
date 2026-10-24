namespace BuildPro.Domain.Identity;

public enum OrganizationType { ConstructionCompany, Supplier }
public enum OrganizationStatus { Active, Inactive }
public enum UserStatus { Active, Inactive, Suspended }

public static class RoleCodes
{
    public const string Manager = "MANAGER";
    public const string SiteEngineer = "SITE_ENGINEER";
    public const string ProcurementOfficer = "PROCUREMENT_OFFICER";
    public const string Supplier = "SUPPLIER";
    public const string SystemAdministrator = "SYSTEM_ADMINISTRATOR";

    public static bool IsSupported(string code) => code is Manager or SiteEngineer
        or ProcurementOfficer or Supplier or SystemAdministrator;
}

internal static class IdentityValues
{
    public static string Required(string value, int maxLength, string parameter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameter);
        value = value.Trim();
        if (value.Length > maxLength) throw new ArgumentException($"Maximum length is {maxLength}.", parameter);
        return value;
    }

    public static DateTime UtcNow(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return clock.GetUtcNow().UtcDateTime;
    }

    public static T Defined<T>(T value) where T : struct, Enum => Enum.IsDefined(value)
        ? value : throw new ArgumentOutOfRangeException(nameof(value));
}
