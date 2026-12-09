using System.Collections;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.AccountProvisioning.Tests;

/// <summary>Entry-point failures that must happen before any credential prompt or database connection.</summary>
public sealed class ProvisioningAppTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeConsole _console = new();

    public void Dispose() => _temp.Dispose();

    private Task<int> Run(IDictionary? environment, params string[] args) => ProvisioningApp.RunAsync(args, _console,
        TimeProvider.System, Manifests.Operator, environment ?? new Hashtable(), CancellationToken.None);

    private string[] Command(PilotTargetManifest manifest, params string[] command)
    {
        var (path, sha) = Manifests.Write(_temp, manifest);
        return [.. command, "--target-manifest", path, "--manifest-sha256", sha, "--target", manifest.TargetLabel];
    }

    private PilotTargetManifest Valid => Manifests.Valid(_temp.Child("audit"));

    [WindowsFact]
    public async Task Help_succeeds_without_side_effects()
    {
        Assert.Equal(0, await Run(null, "--help"));
        Assert.Contains("user replace-password", _console.AllText, StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task Credential_arguments_are_refused_before_anything_else()
    {
        var code = await Run(null, Command(Valid, "user", "replace-password", "--user-id", Guid.CreateVersion7().ToString(),
            "--expected-organization-id", Guid.CreateVersion7().ToString(), "--password", "Arg-Supplied-Secret-123"));
        Assert.Equal((int)ExitCode.Usage, code);
        Assert.Equal(0, _console.SecretReads);
        Assert.DoesNotContain("Arg-Supplied-Secret-123", _console.AllText, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_temp.Child("audit")));
    }

    [WindowsFact]
    public async Task Database_environment_variables_are_refused()
    {
        Assert.Equal((int)ExitCode.Usage, await Run(new Hashtable { ["PGPASSWORD"] = "env-secret" }, Command(Valid, "target", "verify")));
        Assert.DoesNotContain("env-secret", _console.AllText, StringComparison.Ordinal);
        Assert.Equal(0, _console.SecretReads);
    }

    [WindowsFact]
    public async Task Tampered_manifest_is_rejected_before_any_prompt()
    {
        var args = Command(Valid, "target", "verify");
        File.AppendAllText(args[3], "\n");
        Assert.Equal((int)ExitCode.TargetRejected, await Run(null, args));
        Assert.Contains("manifest-hash-mismatch", _console.AllText, StringComparison.Ordinal);
        Assert.Equal(0, _console.SecretReads);
    }

    [WindowsFact]
    public async Task Demo_and_unapproved_targets_are_rejected_before_any_prompt()
    {
        Assert.Equal((int)ExitCode.TargetRejected, await Run(null, Command(Valid with { Database = "buildpro_test_docker_0123456789ab" }, "target", "verify")));
        Assert.Equal((int)ExitCode.TargetRejected, await Run(null, Command(Valid with { ApprovedOperatorAccounts = [@"OTHER\operator"] }, "target", "verify")));
        var args = Command(Valid, "target", "verify");
        args[^1] = "pilot-other";
        Assert.Equal((int)ExitCode.TargetRejected, await Run(null, args));
        Assert.Equal(0, _console.SecretReads);
        Assert.False(Directory.Exists(_temp.Child("audit")));
    }

    [WindowsFact]
    public async Task Audit_directory_off_the_D_volume_is_rejected_without_creating_it()
    {
        const string offVolume = @"C:\BuildProProvisioningAuditMustNotExist";
        Assert.Equal((int)ExitCode.AuditFailure, await Run(null, Command(Valid with { AuditDirectory = offVolume }, "target", "verify")));
        Assert.Contains("audit-volume", _console.AllText, StringComparison.Ordinal);
        Assert.False(Directory.Exists(offVolume));
        Assert.Equal(0, _console.SecretReads);
    }

    [WindowsFact]
    public async Task Unresolved_intent_blocks_changes_before_any_prompt()
    {
        if (!Path.GetTempPath().StartsWith(ProvisioningApp.RequiredAuditVolume, StringComparison.OrdinalIgnoreCase)) return;
        using (var log = new OperatorAuditLog(Valid.AuditDirectory, ProvisioningApp.RequiredAuditVolume, TimeProvider.System))
        {
            log.Open();
            log.RecordIntent(Manifests.Context(), ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null);
        }
        var code = await Run(null, Command(Valid, "user", "suspend", "--user-id", Guid.CreateVersion7().ToString(),
            "--expected-organization-id", Guid.CreateVersion7().ToString()));
        Assert.Equal((int)ExitCode.ReconciliationRequired, code);
        Assert.Contains("audit reconcile", _console.AllText, StringComparison.Ordinal);
        Assert.Equal(0, _console.SecretReads);
    }

    [WindowsFact]
    public async Task Redirected_input_is_refused_before_the_database_password_prompt()
    {
        if (!Path.GetTempPath().StartsWith(ProvisioningApp.RequiredAuditVolume, StringComparison.OrdinalIgnoreCase)) return;
        _console.IsInteractive = false;
        Assert.Equal((int)ExitCode.Usage, await Run(null, Command(Valid, "target", "verify")));
        Assert.Contains("interactive-console-required", _console.AllText, StringComparison.Ordinal);
        Assert.Equal(0, _console.SecretReads);
    }

    [Fact]
    public void Command_arguments_are_fully_validated_before_prompts()
    {
        ParsedCommand Parsed(string name, params (string, string)[] options) => new(name, options.ToDictionary(o => o.Item1, o => o.Item2));
        Assert.Equal("invalid-id", Assert.Throws<ProvisioningFailure>(() => ProvisioningApp.Bind(Parsed("user suspend",
            ("user-id", "x"), ("expected-organization-id", Guid.CreateVersion7().ToString())), default)).Code);
        Assert.Equal("administrator-not-provisionable", Assert.Throws<ProvisioningFailure>(() => ProvisioningApp.Bind(Parsed("user create",
            ("organization-id", Guid.CreateVersion7().ToString()), ("full-name", "A B"), ("email", "a@pilot.example"),
            ("roles", "system-administrator")), default)).Code);
        Assert.Equal("invalid-resolution", Assert.Throws<ProvisioningFailure>(() => ProvisioningApp.Bind(Parsed("audit reconcile",
            ("correlation-id", Guid.CreateVersion7().ToString()), ("resolution", "maybe")), default)).Code);
        Assert.Null(ProvisioningApp.Bind(Parsed("target verify"), default));
    }
}

/// <summary>Audit-before-write and outcome semantics of the shared transaction wrapper, without a database.</summary>
public sealed class ProvisioningTransactionAuditTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly OperatorAuditLog _audit;
    private int _contextsCreated;

    public ProvisioningTransactionAuditTests()
    {
        _audit = new OperatorAuditLog(_temp.Child("audit"), null, TimeProvider.System);
        _audit.Open();
    }

    public void Dispose()
    {
        _audit.Dispose();
        _temp.Dispose();
    }

    private ProvisioningCommands Commands(Func<BuildProDbContext> contexts) => new(() =>
    {
        _contextsCreated++;
        return contexts();
    }, new PasswordHashingService(), TimeProvider.System, _audit, Manifests.Context(), new CredentialInput(new FakeConsole()));

    private static Task<int> NoWork(BuildProDbContext _) => throw new InvalidOperationException("Work must not run.");

    [Fact]
    public async Task Intent_write_failure_prevents_any_database_access()
    {
        using var lockedLog = File.Open(_audit.FilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        var commands = Commands(() => throw new InvalidOperationException("No database may be opened."));
        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            commands.ExecuteAsync(ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null, NoWork, default));
        Assert.Equal("audit-write-failed", failure.Code);
        Assert.Equal(ExitCode.AuditFailure, failure.ExitCode);
        Assert.Equal(0, _contextsCreated);
        Assert.Empty(_audit.Records);
    }

    [Fact]
    public async Task Failure_before_commit_is_recorded_as_failed_and_closes_the_intent()
    {
        var commands = Commands(() => throw new TimeoutException("Host=db;Password=leaked"));
        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            commands.ExecuteAsync(ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null, NoWork, default));
        Assert.Equal("database-unavailable", failure.Code);
        Assert.DoesNotContain("leaked", failure.Message, StringComparison.Ordinal);
        Assert.Equal(1, _contextsCreated);
        Assert.Equal(new[] { AuditPhase.Intent, AuditPhase.Outcome }, _audit.Records.Select(r => r.Phase));
        Assert.Equal(AuditOutcome.Failed, _audit.Records[1].Outcome);
        Assert.Equal("database-unavailable", _audit.Records[1].Reason);
        Assert.Empty(_audit.UnresolvedIntents());
    }

    [Fact]
    public async Task Business_rejection_is_recorded_as_rejected()
    {
        var commands = Commands(() => throw ProvisioningFailure.Rejected("organization-inactive", "inactive"));
        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            commands.ExecuteAsync(ProvisioningActions.UserCreate, Guid.CreateVersion7(), Guid.CreateVersion7(), ["MANAGER"], NoWork, default));
        Assert.Equal(ExitCode.Rejected, failure.ExitCode);
        Assert.Equal(AuditOutcome.Rejected, _audit.Records[^1].Outcome);
        Assert.Equal("organization-inactive", _audit.Records[^1].Reason);
    }

    [Fact]
    public async Task Unrecordable_outcome_leaves_the_intent_unresolved_and_demands_reconciliation()
    {
        var file = Path.Combine(_temp.Child("audit"), OperatorAuditLog.FileName);
        var commands = Commands(() =>
        {
            File.SetAttributes(file, FileAttributes.ReadOnly); // Simulates the audit volume failing mid-operation.
            throw new TimeoutException();
        });
        var failure = await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            commands.ExecuteAsync(ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null, NoWork, default));
        Assert.Equal(ExitCode.ReconciliationRequired, failure.ExitCode);
        Assert.Single(_audit.UnresolvedIntents());
        File.SetAttributes(file, FileAttributes.Normal);
    }

    [Fact]
    public async Task Reconciliation_refuses_unknown_or_foreign_intents_before_reading_the_database()
    {
        var commands = Commands(() => throw new InvalidOperationException("No database may be opened."));
        Assert.Equal("not-unresolved", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            commands.ReconcileAsync(Guid.CreateVersion7(), applied: true, default))).Code);

        var foreign = _audit.RecordIntent(Manifests.Context("pilot-other"), ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null);
        Assert.Equal("reconcile-target-mismatch", (await Assert.ThrowsAsync<ProvisioningFailure>(() =>
            commands.ReconcileAsync(foreign.CorrelationId, applied: false, default))).Code);
        Assert.Equal(0, _contextsCreated);
    }
}

public sealed class FailureSanitizerTests
{
    [Fact]
    public void Unique_email_violation_maps_to_duplicate_email_without_server_text()
    {
        var postgres = new PostgresException("duplicate key value (email)=(alice@pilot.example)", "ERROR", "ERROR", "23505",
            detail: "Key (email)=(alice@pilot.example) already exists.", constraintName: "ux_users_email");
        var failure = FailureSanitizer.Sanitize(new DbUpdateException("wrapped", postgres));
        Assert.Equal("duplicate-email", failure.Code);
        Assert.DoesNotContain("alice", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("23505", "pk_user_roles", "concurrent-change")]
    [InlineData("40P01", null, "concurrent-change")]
    [InlineData("40001", null, "concurrent-change")]
    [InlineData("23514", "ck_users_full_name", "domain-validation")]
    [InlineData("42501", null, "insufficient-privilege")]
    [InlineData("XX000", null, "database-error")]
    public void Postgres_errors_map_to_fixed_codes(string state, string? constraint, string code) =>
        Assert.Equal(code, FailureSanitizer.Sanitize(new PostgresException("server text", "ERROR", "ERROR", state, constraintName: constraint)).Code);

    [Fact]
    public void Unknown_exception_text_is_never_reused()
    {
        var failure = FailureSanitizer.Sanitize(new FormatException("Host=db;Username=x;Password=hunter2-hunter2"));
        Assert.Equal("unexpected-failure", failure.Code);
        Assert.DoesNotContain("hunter2", failure.Message, StringComparison.Ordinal);
        Assert.Equal("database-unavailable", FailureSanitizer.Sanitize(
            new InvalidOperationException("Password=hunter2", new NpgsqlException("x"))).Code);
        Assert.Equal("concurrent-change", FailureSanitizer.Sanitize(new DbUpdateConcurrencyException("x")).Code);
        Assert.Equal("identity-invariant", FailureSanitizer.Sanitize(new InvalidOperationException("Password=hunter2")).Code);
    }
}
