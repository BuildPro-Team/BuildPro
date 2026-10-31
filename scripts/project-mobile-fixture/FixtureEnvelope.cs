using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BuildPro.TestFixtures;

// This test-only envelope owns Project fields, not the Catalog account schema.
internal sealed class FixtureEnvelope
{
    internal static readonly string[] ProjectKeys = ["engineer", "procurement", "supplier", "administrator", "foreign"];
    private readonly JsonObject values;

    private FixtureEnvelope(JsonObject values, string email, string password)
    {
        this.values = values;
        Email = email;
        Password = password;
    }

    internal string Email { get; }
    internal string Password { get; }

    internal static FixtureEnvelope Parse(string json)
    {
        try
        {
            var values = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 32 }) as JsonObject;
            if (values is null) throw new InvalidDataException();
            var email = RequiredString(values, "email");
            var password = RequiredString(values, "password");
            if (!SyntheticEmail(email) || !Regex.IsMatch(password, "\\A[A-Za-z0-9_-]{32,256}\\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException();
            if (values.ContainsKey("accounts") && values["accounts"] is not JsonObject)
                throw new InvalidDataException();
            if (values.ContainsKey("disposableDatabase") && RequiredString(values, "disposableDatabase") != "buildpro_test_clients18")
                throw new InvalidDataException();
            return new FixtureEnvelope(values, email, password);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            // Do not attach the parser exception: its path/message can contain input.
            throw new InvalidDataException("Invalid synthetic Project fixture envelope.");
        }
    }

    internal void RequireUnused(bool projectsExist, bool projectIdentitiesExist)
    {
        if (projectsExist || projectIdentitiesExist || ProjectKeys.Any(key => values.ContainsKey(key + "Email")))
            throw new InvalidOperationException("Refusing reused Project fixture.");
    }

    internal string AddProjectIdentity(string key)
    {
        if (!ProjectKeys.Contains(key, StringComparer.Ordinal) || values.ContainsKey(key + "Email"))
            throw new InvalidOperationException("Refusing duplicate or unknown Project fixture identity.");
        var email = EmailFor(key);
        values.Add(key + "Email", JsonValue.Create(email));
        return email;
    }

    internal static string EmailFor(string key) => key + "-projects@buildpro.test";
    internal string Serialize() => values.ToJsonString();

    private static string RequiredString(JsonObject values, string key) =>
        values[key] is JsonValue value && value.TryGetValue<string>(out var text) && text is not null
            ? text : throw new InvalidDataException();

    private static bool SyntheticEmail(string email) =>
        Regex.IsMatch(email, "\\A[a-z0-9][a-z0-9._+-]{0,63}@buildpro\\.test\\z", RegexOptions.CultureInvariant);
}
