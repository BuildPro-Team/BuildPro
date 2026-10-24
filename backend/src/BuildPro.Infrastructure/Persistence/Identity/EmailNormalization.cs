namespace BuildPro.Infrastructure.Persistence.Identity;

internal static class EmailNormalization
{
    public const string TrimCharacters = " \t\n\r\f\v";
    public const string CanonicalCheck = "email = lower(btrim(email, E' \\t\\n\\r\\f\\013'))";
}
