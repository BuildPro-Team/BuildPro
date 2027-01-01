using System.Collections;

namespace BuildPro.AccountProvisioning.Tests;

public sealed class CommandLineTests
{
    private static readonly string[] Global =
        ["--target-manifest", @"D:\approvals\pilot.json", "--manifest-sha256", new string('a', 64), "--target", "pilot-acme"];

    private static string[] Args(params string[] command) => [.. command, .. Global];

    [Fact]
    public void Parses_a_complete_command()
    {
        var parsed = CommandLine.Parse(Args("user", "create", "--organization-id", "0198c1b2-7a00-7000-8000-000000000001",
            "--full-name", "Alice Engineer", "--email", "alice@pilot.example", "--roles", "site-engineer"));
        Assert.Equal("user create", parsed.Name);
        Assert.Equal("site-engineer", parsed.Required("roles"));
        Assert.Equal("pilot-acme", parsed.Required("target"));
    }

    [Theory]
    [InlineData("--password")]
    [InlineData("--new-password")]
    [InlineData("--db-password")]
    [InlineData("--Password")]
    [InlineData("--connection-string")]
    [InlineData("--password-hash")]
    [InlineData("--token")]
    [InlineData("--secret")]
    [InlineData("--password=Hunter2-Hunter2-Hunter2")]
    public void Refuses_credentials_as_arguments_without_echoing_them(string option)
    {
        var failure = Assert.Throws<ProvisioningFailure>(() =>
            CommandLine.Parse(Args("user", "suspend", "--user-id", "0198c1b2-7a00-7000-8000-000000000001",
                "--expected-organization-id", "0198c1b2-7a00-7000-8000-000000000002", option, "Hunter2-Hunter2-Hunter2")));
        Assert.Equal("credential-argument-refused", failure.Code);
        Assert.Equal(ExitCode.Usage, failure.ExitCode);
        Assert.DoesNotContain("Hunter2", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_option_text_is_never_echoed()
    {
        var failure = Assert.Throws<ProvisioningFailure>(() =>
            CommandLine.Parse(Args("target", "verify", "--unrecognized-sensitive-value", "ignored")));
        Assert.Equal("unknown-option", failure.Code);
        Assert.DoesNotContain("unrecognized-sensitive-value", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("user", "create", "unknown-option", "--organization-id", "x", "--full-name", "A", "--email", "a@b.c", "--roles", "manager", "--status", "ACTIVE")]
    [InlineData("user", "create", "missing-option", "--organization-id", "x", "--full-name", "A", "--email", "a@b.c")]
    [InlineData("org", "create", "duplicate-option", "--name", "A", "--name", "B", "--type", "construction")]
    [InlineData("org", "create", "missing-value", "--name", "--type", "construction")]
    [InlineData("org", "create", "unexpected-argument", "--name=A", "--type", "construction")]
    [InlineData("org", "delete", "unknown-command", "--name", "A")]
    [InlineData("user", "create-admin", "unknown-command")]
    public void Rejects_malformed_command_lines(string group, string verb, string code, params string[] rest) =>
        Assert.Equal(code, Assert.Throws<ProvisioningFailure>(() => CommandLine.Parse(Args([group, verb, .. rest]))).Code);

    [Fact]
    public void Requires_the_explicit_target_arguments()
    {
        var failure = Assert.Throws<ProvisioningFailure>(() => CommandLine.Parse(["target", "verify",
            "--target-manifest", @"D:\approvals\pilot.json", "--manifest-sha256", new string('a', 64)]));
        Assert.Equal("missing-option", failure.Code);
    }

    [Theory]
    [InlineData("PGPASSWORD")]
    [InlineData("PGPASSFILE")]
    [InlineData("pgsslrootcert")]
    [InlineData("PGOPTIONS")]
    [InlineData("NPGSQL_SOMETHING")]
    public void Refuses_database_environment_defaults(string variable)
    {
        IDictionary environment = new Hashtable { ["PATH"] = "x", [variable] = "value-that-must-not-be-used" };
        var failure = Assert.Throws<ProvisioningFailure>(() => CommandLine.RejectDatabaseEnvironment(environment));
        Assert.Equal("database-environment", failure.Code);
        Assert.DoesNotContain("value-that-must-not-be-used", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ordinary_environment_is_accepted() =>
        CommandLine.RejectDatabaseEnvironment(new Hashtable { ["PATH"] = "x", ["TEMP"] = "y" });
}
