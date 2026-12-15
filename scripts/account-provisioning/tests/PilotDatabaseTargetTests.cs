using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BuildPro.AccountProvisioning.Tests;

public sealed class PilotDatabaseTargetTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public void Dispose() => _temp.Dispose();

    private PilotTargetManifest Valid => Manifests.Valid(_temp.Child("audit"), Now);

    private static ProvisioningFailure Reject(PilotTargetManifest manifest, string target = Manifests.Label,
        string operatorAccount = Manifests.Operator) =>
        Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Validate(manifest, target, operatorAccount, Now));

    [Fact]
    public void Loads_and_validates_an_approved_manifest()
    {
        var (path, sha) = Manifests.Write(_temp, Valid);
        var manifest = PilotTargetPolicy.Load(path, sha.ToUpperInvariant());
        PilotTargetPolicy.Validate(manifest, Manifests.Label, Manifests.Operator.ToUpperInvariant(), Now);
        Assert.Equal(Valid with { ApprovedOperatorAccounts = manifest.ApprovedOperatorAccounts }, manifest);
    }

    [Fact]
    public void Rejects_a_manifest_whose_hash_differs_from_the_approval()
    {
        var (path, sha) = Manifests.Write(_temp, Valid);
        File.AppendAllText(path, " ");
        var failure = Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Load(path, sha));
        Assert.Equal("manifest-hash-mismatch", failure.Code);
        Assert.Equal(ExitCode.TargetRejected, failure.ExitCode);
    }

    [Theory]
    [InlineData("Password", "\"stored-secret\"")]
    [InlineData("ConnectionString", "\"Host=x;Password=stored-secret\"")]
    [InlineData("Options", "\"-c search_path=evil\"")]
    public void Rejects_unknown_fields_including_credentials(string field, string json)
    {
        var node = JsonNode.Parse(JsonSerializer.Serialize(Valid))!.AsObject();
        node[field] = JsonNode.Parse(json);
        var (path, sha) = Manifests.Write(_temp, node.ToJsonString());
        var failure = Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Load(path, sha));
        Assert.Equal("manifest-invalid", failure.Code);
        Assert.DoesNotContain("stored-secret", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_duplicate_and_missing_fields()
    {
        var json = JsonSerializer.Serialize(Valid);
        var duplicate = json.Replace("\"Database\":\"buildpro_pilot_acme\"",
            "\"Database\":\"buildpro_pilot_acme\",\"Database\":\"buildpro_dev\"", StringComparison.Ordinal);
        var (path, sha) = Manifests.Write(_temp, duplicate);
        Assert.Equal("manifest-invalid", Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Load(path, sha)).Code);

        var node = JsonNode.Parse(json)!.AsObject();
        node.Remove("SystemIdentifier");
        (path, sha) = Manifests.Write(_temp, node.ToJsonString());
        Assert.Equal("manifest-invalid", Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Load(path, sha)).Code);
    }

    [Fact]
    public void Rejects_relative_manifest_paths_and_malformed_hashes()
    {
        Assert.Equal("manifest-path", Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Load("pilot.json", new string('a', 64))).Code);
        var (path, _) = Manifests.Write(_temp, Valid);
        Assert.Equal("manifest-hash", Assert.Throws<ProvisioningFailure>(() => PilotTargetPolicy.Load(path, "abc")).Code);
    }

    [Theory]
    [InlineData("buildpro_dev")]
    [InlineData("buildpro_test_docker_0123456789ab")]
    [InlineData("buildpro_test_pilot")]
    [InlineData("buildpro_pilot_demo")]
    [InlineData("buildpro_pilot_graduation")]
    [InlineData("buildpro_pilot_showcase_1")]
    [InlineData("buildpro_pilot_dev")]
    [InlineData("postgres")]
    [InlineData("buildpro")]
    [InlineData("BUILDPRO_PILOT_ACME")]
    public void Rejects_demo_development_test_and_unknown_databases(string database) =>
        Assert.Equal("database-name", Reject(Valid with { Database = database }).Code);

    [Theory]
    [InlineData("postgres")]
    [InlineData("buildpro_app_0123456789ab")]
    [InlineData("buildpro_bootstrap_0123456789ab")]
    [InlineData("buildpro_owner")]
    public void Rejects_logins_other_than_a_dedicated_provisioner(string login) =>
        Assert.Equal("operator-login", Reject(Valid with { OperatorLogin = login }).Code);

    [Fact]
    public void Role_catalog_approval_is_distinct_from_account_approval_and_disposable_targets()
    {
        var approval = Valid with
        {
            Purpose = PilotTargetPolicy.RoleCatalogPurpose, OperatorLogin = "buildpro_role_initializer_ops"
        };
        PilotTargetPolicy.Validate(approval, Manifests.Label, Manifests.Operator, Now, "roles initialize");
        PilotTargetPolicy.Validate(approval, Manifests.Label, Manifests.Operator, Now, "audit reconcile");
        string Code(PilotTargetManifest manifest, string command) => Assert.Throws<ProvisioningFailure>(() =>
            PilotTargetPolicy.Validate(manifest, Manifests.Label, Manifests.Operator, Now, command)).Code;

        Assert.Equal("command-not-authorized", Code(Valid, "roles initialize"));
        Assert.Equal("command-not-authorized", Code(approval, "user create"));
        Assert.Equal("operator-login", Code(approval with { OperatorLogin = Valid.OperatorLogin }, "roles initialize"));
        Assert.Equal("database-name", Code(approval with { Database = "buildpro_test_provisioning" }, "roles initialize"));
    }

    [Theory]
    [InlineData("postgres")]
    [InlineData("db1,db2")]
    [InlineData("/var/run/postgresql")]
    [InlineData("")]
    public void Rejects_demo_stack_multi_host_and_socket_endpoints(string host) =>
        Assert.Equal("server-endpoint", Reject(Valid with { Host = host }).Code);

    [Fact]
    public void Requires_recorded_server_and_database_identity()
    {
        Assert.Equal("server-identity", Reject(Valid with { SystemIdentifier = 0 }).Code);
        Assert.Equal("server-identity", Reject(Valid with { DatabaseOid = 0 }).Code);
        Assert.Equal("schema-version", Reject(Valid with { ExpectedSchemaVersion = "latest" }).Code);
    }

    [Theory]
    [InlineData("db.pilot.internal", "Require")]
    [InlineData("db.pilot.internal", "Prefer")]
    [InlineData("db.pilot.internal", "Disable")]
    [InlineData("127.0.0.1", "Prefer")]
    public void Requires_verified_tls_except_on_a_numeric_loopback_tunnel(string host, string mode) =>
        Assert.Equal("tls-mode", Reject(Valid with { Host = host, SslMode = mode }).Code);

    [Fact]
    public void Allows_disabled_tls_only_on_a_numeric_loopback_tunnel() =>
        PilotTargetPolicy.Validate(Valid with { Host = "127.0.0.1", SslMode = "Disable" }, Manifests.Label, Manifests.Operator, Now);

    [Fact]
    public void Requires_explicit_current_bounded_authorization()
    {
        Assert.Equal("target-not-authorized", Reject(Valid, target: "pilot-other").Code);
        Assert.Equal("operator-not-approved", Reject(Valid, operatorAccount: @"WORKSTATION\someone-else").Code);
        Assert.Equal("operator-not-approved", Reject(Valid with { ApprovedOperatorAccounts = [] }).Code);
        Assert.Equal("authorization-window", Reject(Valid with { AuthorizedUntilUtc = Now.AddMinutes(-1) }).Code);
        Assert.Equal("authorization-window", Reject(Valid with { AuthorizedUntilUtc = Now.AddDays(45) }).Code);
        Assert.Equal("authorization-window", Reject(Valid with { AuthorizedUntilUtc = Now.AddDays(2).ToOffset(TimeSpan.FromHours(3)) }).Code);
        Assert.Equal("authorization-reference", Reject(Valid with { AuthorizationReference = " " }).Code);
        Assert.Equal("manifest-purpose", Reject(Valid with { Purpose = "buildpro-demo-seed" }).Code);
        Assert.Equal("target-label", Reject(Valid with { TargetLabel = "graduation-demo" }, target: "graduation-demo").Code);
    }

    [Fact]
    public void Connection_settings_come_only_from_the_manifest_and_are_hardened()
    {
        var settings = new NpgsqlConnectionStringBuilder(PilotTargetPolicy.ConnectionString(Valid, "db-secret-value"));
        Assert.Equal("db.pilot.internal", settings.Host);
        Assert.Equal("buildpro_pilot_acme", settings.Database);
        Assert.Equal("buildpro_provisioner_ops", settings.Username);
        Assert.Equal(SslMode.VerifyFull, settings.SslMode);
        Assert.False(settings.IncludeErrorDetail);
        Assert.False(settings.LogParameters);
        Assert.False(settings.PersistSecurityInfo);
        Assert.False(settings.Pooling);
        Assert.Equal("public", settings.SearchPath);
        Assert.True(string.IsNullOrEmpty(settings.Options));
    }

    [Fact]
    public void Connection_guard_refuses_any_connection_that_is_not_the_approved_target()
    {
        var guard = new PilotDatabaseTarget.ConnectionGuard(Valid, TimeProvider.System);
        using var other = new NpgsqlConnection(new NpgsqlConnectionStringBuilder
        {
            Host = "db.pilot.internal", Port = 5432, Database = "buildpro_dev", Username = "buildpro_provisioner_ops", Pooling = false
        }.ConnectionString);
        var failure = Assert.Throws<ProvisioningFailure>(() => guard.ConnectionOpening(other, null!, default(InterceptionResult)));
        Assert.Equal("connection-mismatch", failure.Code);

        using var approved = new NpgsqlConnection(PilotTargetPolicy.ConnectionString(Valid, "db-secret-value"));
        guard.ConnectionOpening(approved, null!, default(InterceptionResult));
    }

    [Fact]
    public async Task Connection_guard_rechecks_expiry_after_interactive_input()
    {
        var approval = Valid;
        var clock = new AdjustableClock(Now);
        var guard = new PilotDatabaseTarget.ConnectionGuard(approval, clock);
        using var connection = new NpgsqlConnection(PilotTargetPolicy.ConnectionString(approval, "fixture-input"));
        PilotTargetPolicy.Validate(approval, Manifests.Label, Manifests.Operator, clock.GetUtcNow(), "org create");
        await guard.ConnectionOpeningAsync(connection, null!, default);

        clock.Now = approval.AuthorizedUntilUtc;

        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(async () =>
            await guard.ConnectionOpeningAsync(connection, null!, default));
        Assert.Equal("authorization-window", failure.Code);
    }

    private sealed class AdjustableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Least_privilege_contract_requires_writes_only_where_provisioning_needs_them()
    {
        var expected = PilotIdentityCheck.Privileges.ToDictionary(p => (p.Relation, p.Privilege, p.Column), p => p.Expected);
        Assert.False(expected[("public.users", "DELETE", null)]);
        Assert.False(expected[("public.organizations", "DELETE", null)]);
        Assert.False(expected[("public.roles", "INSERT", "*")]);
        Assert.False(expected[("public.authentication_sessions", "DELETE", null)]);
        Assert.False(expected[("public.project_members", "DELETE", null)]);
        Assert.False(expected[("public.\"__EFMigrationsHistory\"", "INSERT", "*")]);
        Assert.False(expected[("public.organizations", "UPDATE", null)]);
        Assert.True(expected[("public.organizations", "UPDATE", "name")]);
        Assert.True(expected[("public.authentication_sessions", "UPDATE", "revoked_at")]);
        Assert.False(expected[("public.authentication_sessions", "UPDATE", null)]);
        Assert.Equal(PilotIdentityCheck.Privileges.Length, PilotIdentityCheck.Privileges.Distinct().Count());
        Assert.Contains("operator-not-owner", PilotIdentityCheck.IdentityChecks);
        Assert.Contains("operator-not-schema-owner", PilotIdentityCheck.IdentityChecks);
        Assert.Contains("system-identifier", PilotIdentityCheck.IdentityChecks);
    }

    [Fact]
    public void Initializer_grants_do_not_allow_account_or_role_assignment_changes()
    {
        var grants = PilotIdentityCheck.RoleInitializationPrivileges;
        var insert = Assert.Single(grants, p => p.Privilege == "INSERT" && p.Expected);
        Assert.Equal("public.roles", insert.Relation);
        Assert.DoesNotContain(grants, p => p.Expected && p.Privilege is "UPDATE" or "DELETE" or "TRUNCATE");
        Assert.Contains(grants, p => p is { Relation: "public.users", Privilege: "SELECT", Expected: false, Column: "password_hash" });
    }
}
