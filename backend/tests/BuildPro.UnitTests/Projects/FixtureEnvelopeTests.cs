using System.Text.Json;
using System.Text.Json.Nodes;
using BuildPro.TestFixtures;

namespace BuildPro.UnitTests.Projects;

public sealed class FixtureEnvelopeTests
{
    private static JsonObject Flat() => new()
    {
        ["email"] = "android-fixture@buildpro.test",
        ["password"] = new string('s', 43)
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Flat_and_nested_envelopes_preserve_non_Project_values(bool nested)
    {
        var input = Flat();
        if (nested)
        {
            input["accounts"] = new JsonObject
            {
                ["manager"] = new JsonObject { ["email"] = "catalog-manager@buildpro.test", ["password"] = new string('m', 43) },
                ["android"] = input.DeepClone(),
                ["futureCatalogField"] = new JsonArray(1, true, null)
            };
            input["disposableDatabase"] = "buildpro_test_clients18";
        }
        input["unknownCatalogMetadata"] = new JsonObject { ["nullable"] = null, ["array"] = new JsonArray("unchanged", 7, false) };
        var envelope = FixtureEnvelope.Parse(input.ToJsonString());
        envelope.RequireUnused(false, false);
        Assert.Equal("android-fixture@buildpro.test", envelope.Email);
        Assert.Equal(new string('s', 43), envelope.Password);
        foreach (var key in FixtureEnvelope.ProjectKeys)
            Assert.Equal(key + "-projects@buildpro.test", envelope.AddProjectIdentity(key));
        var result = JsonNode.Parse(envelope.Serialize())!.AsObject();
        foreach (var value in input)
            Assert.True(JsonNode.DeepEquals(value.Value, result[value.Key]), "A non-Project field changed.");
        foreach (var key in FixtureEnvelope.ProjectKeys)
            Assert.Equal(key + "-projects@buildpro.test", result[key + "Email"]!.GetValue<string>());
        Assert.Equal(input.Count + 5, result.Count);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{malformed")]
    [InlineData("{\"email\":1,\"password\":\"sensitive-input\"}")]
    [InlineData("{\"email\":\"android@buildpro.test\",\"password\":null}")]
    public void Invalid_root_required_types_and_syntax_fail_without_input_diagnostics(string input)
    {
        var error = Assert.Throws<InvalidDataException>(() => FixtureEnvelope.Parse(input));
        Assert.Equal("Invalid synthetic Project fixture envelope.", error.Message);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain("sensitive-input", error.ToString());
    }

    [Theory]
    [InlineData("email", null)]
    [InlineData("password", null)]
    [InlineData("email", "external@example.org")]
    [InlineData("email", "@buildpro.test")]
    [InlineData("email", "a@buildpro.test\n")]
    [InlineData("password", "too-short")]
    [InlineData("password", "a password with whitespace is invalid even when long")]
    [InlineData("disposableDatabase", "buildpro_dev")]
    public void Missing_or_malformed_identity_fields_fail_closed(string key, string? value)
    {
        var input = Flat();
        if (value is null) input.Remove(key); else input[key] = value;
        Assert.Throws<InvalidDataException>(() => FixtureEnvelope.Parse(input.ToJsonString()));
    }

    [Fact]
    public void Incorrect_accounts_shape_and_password_types_fail_closed()
    {
        foreach (var value in new JsonNode?[] { null, JsonValue.Create("wrong"), new JsonArray(), JsonValue.Create(12) })
        {
            var input = Flat();
            input["accounts"] = value;
            Assert.Throws<InvalidDataException>(() => FixtureEnvelope.Parse(input.ToJsonString()));
        }
        foreach (var key in new[] { "email", "password" })
        {
            var input = Flat();
            input[key] = new JsonObject();
            Assert.Throws<InvalidDataException>(() => FixtureEnvelope.Parse(input.ToJsonString()));
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Reused_database_state_is_rejected_before_adding_fields(bool projects, bool identities)
    {
        var envelope = FixtureEnvelope.Parse(Flat().ToJsonString());
        var original = envelope.Serialize();
        Assert.Throws<InvalidOperationException>(() => envelope.RequireUnused(projects, identities));
        Assert.Equal(original, envelope.Serialize());
    }

    [Fact]
    public void Reused_output_duplicate_and_unknown_Project_keys_are_rejected()
    {
        var envelope = FixtureEnvelope.Parse(Flat().ToJsonString());
        envelope.AddProjectIdentity("engineer");
        Assert.Throws<InvalidOperationException>(() => envelope.AddProjectIdentity("engineer"));
        Assert.Throws<InvalidOperationException>(() => envelope.AddProjectIdentity("catalogManager"));
        var reused = FixtureEnvelope.Parse(envelope.Serialize());
        Assert.Throws<InvalidOperationException>(() => reused.RequireUnused(false, false));
    }
}
