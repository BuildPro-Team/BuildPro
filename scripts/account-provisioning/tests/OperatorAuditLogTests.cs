using System.Text;
using BuildPro.Domain.Identity;

namespace BuildPro.AccountProvisioning.Tests;

public sealed class OperatorAuditLogTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly string _directory;
    private static readonly string? Volume = Path.GetPathRoot(Path.GetTempPath());

    public OperatorAuditLogTests() => _directory = _temp.Child("audit");

    public void Dispose() => _temp.Dispose();

    private OperatorAuditLog Open()
    {
        var log = new OperatorAuditLog(_directory, Volume, TimeProvider.System);
        log.Open();
        return log;
    }

    [Fact]
    public void Records_intent_and_outcome_with_identifiers_and_a_verifiable_chain()
    {
        var organization = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        using (var log = Open())
        {
            var intent = log.RecordIntent(Manifests.Context(), ProvisioningActions.UserCreate, organization, user, [RoleCodes.Manager]);
            Assert.Single(log.UnresolvedIntents());
            Assert.True(log.TryRecordOutcome(Manifests.Context(), intent, AuditOutcome.Succeeded, null));
            Assert.Empty(log.UnresolvedIntents());
        }

        using var reopened = Open();
        Assert.Equal(2, reopened.Records.Count);
        var (first, second) = (reopened.Records[0], reopened.Records[1]);
        Assert.Equal(first.CorrelationId, second.CorrelationId);
        Assert.Equal((AuditPhase.Intent, AuditPhase.Outcome), (first.Phase, second.Phase));
        Assert.Equal(Manifests.Operator, first.OperatorAccount);
        Assert.Equal("buildpro_provisioner_ops", first.DatabaseLogin);
        Assert.Equal((organization, user), (first.OrganizationId!.Value, first.UserId!.Value));
        Assert.Equal(TimeSpan.Zero, first.TimestampUtc.Offset);
        Assert.Equal(new string('0', 64), first.PreviousHash);
        Assert.NotEqual(first.PreviousHash, second.PreviousHash);
    }

    [Fact]
    public void Audit_records_cannot_carry_credentials_or_personal_details()
    {
        var properties = typeof(AuditRecord).GetProperties().Select(p => p.Name).ToArray();
        foreach (var forbidden in new[] { "Password", "Email", "FullName", "Name", "Token", "Secret", "Connection" })
            Assert.DoesNotContain(properties, p => p.Contains(forbidden, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(properties, p => p.Contains("Hash", StringComparison.Ordinal) && p != nameof(AuditRecord.PreviousHash));
    }

    [Fact]
    public void Unresolved_and_unknown_intents_block_changes_until_reconciled()
    {
        using (var log = Open())
        {
            log.RecordIntent(Manifests.Context(), ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null);
            var unknown = log.RecordIntent(Manifests.Context(), ProvisioningActions.UserReplacePassword, Guid.CreateVersion7(), Guid.CreateVersion7(), null);
            log.TryRecordOutcome(Manifests.Context(), unknown, AuditOutcome.Unknown, "database-unavailable");
        }

        using var reopened = Open();
        Assert.Equal(2, reopened.UnresolvedIntents().Count);
        var failure = Assert.Throws<ProvisioningFailure>(reopened.RequireNoUnresolvedIntents);
        Assert.Equal(ExitCode.ReconciliationRequired, failure.ExitCode);
        foreach (var intent in reopened.UnresolvedIntents().ToArray())
            reopened.RecordReconciliation(Manifests.Context(), intent, AuditOutcome.NotApplied);
        reopened.RequireNoUnresolvedIntents();
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("delete-line")]
    [InlineData("truncate")]
    [InlineData("append-forged")]
    public void Detects_tampering_and_interrupted_writes(string damage)
    {
        using (var log = Open())
        {
            var intent = log.RecordIntent(Manifests.Context(), ProvisioningActions.OrganizationCreate, Guid.CreateVersion7(), null, null);
            log.TryRecordOutcome(Manifests.Context(), intent, AuditOutcome.Succeeded, null);
            log.RecordIntent(Manifests.Context(), ProvisioningActions.OrganizationCreate, Guid.CreateVersion7(), null, null);
        }
        var path = Path.Combine(_directory, OperatorAuditLog.FileName);
        var lines = File.ReadAllLines(path);
        switch (damage)
        {
            case "edit": File.WriteAllText(path, string.Join("\n", lines.Select(l => l.Replace("\"intent\"", "\"outcome\""))) + "\n"); break;
            case "delete-line": File.WriteAllText(path, string.Join("\n", lines.Where((_, i) => i != 1)) + "\n"); break;
            case "truncate": File.WriteAllBytes(path, File.ReadAllBytes(path)[..^10]); break;
            case "append-forged": File.AppendAllText(path, lines[0] + "\n"); break;
        }
        var failure = Assert.Throws<ProvisioningFailure>(() => Open().Dispose());
        Assert.Equal("audit-integrity", failure.Code);
        Assert.Equal(ExitCode.AuditFailure, failure.ExitCode);
    }

    [Fact]
    public void A_second_session_cannot_share_the_log()
    {
        using var first = Open();
        Assert.Equal("audit-busy", Assert.Throws<ProvisioningFailure>(() => Open().Dispose()).Code);
    }

    [Fact]
    public void Refuses_paths_off_the_required_volume_or_not_normalized()
    {
        var otherVolume = Volume == @"Z:\" ? @"Y:\" : @"Z:\";
        Assert.Equal("audit-volume", Assert.Throws<ProvisioningFailure>(() =>
            new OperatorAuditLog(_directory, otherVolume, TimeProvider.System).Open()).Code);
        Assert.Equal("audit-path", Assert.Throws<ProvisioningFailure>(() =>
            new OperatorAuditLog("relative-audit", null, TimeProvider.System).Open()).Code);
        Assert.Equal("audit-path", Assert.Throws<ProvisioningFailure>(() =>
            new OperatorAuditLog(_temp.Child(Path.Combine("x", "..", "audit")), null, TimeProvider.System).Open()).Code);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void Unwritable_log_rejects_the_intent()
    {
        using var log = Open();
        using var lockedLog = File.Open(log.FilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        var failure = Assert.Throws<ProvisioningFailure>(() =>
            log.RecordIntent(Manifests.Context(), ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null));
        Assert.Equal("audit-write-failed", failure.Code);
        Assert.Equal(0, lockedLog.Length);
        Assert.Empty(log.Records);
    }

    [Fact]
    public void Directory_at_the_log_path_is_rejected_as_an_invalid_audit_file()
    {
        using var log = Open();
        Directory.CreateDirectory(log.FilePath);
        var failure = Assert.Throws<ProvisioningFailure>(() =>
            log.RecordIntent(Manifests.Context(), ProvisioningActions.UserSuspend, Guid.CreateVersion7(), Guid.CreateVersion7(), null));
        Assert.Equal("audit-file", failure.Code);
        Assert.Equal(ExitCode.AuditFailure, failure.ExitCode);
        Assert.Empty(log.Records);
    }

    [WindowsFact]
    public void Creates_an_owner_only_directory_and_refuses_an_inheriting_one()
    {
        if (!OperatingSystem.IsWindows()) return;
        using (Open())
        {
            var security = System.IO.FileSystemAclExtensions.GetAccessControl(new DirectoryInfo(_directory));
            Assert.True(security.AreAccessRulesProtected);
        }

        var open = _temp.Child("inheriting");
        Directory.CreateDirectory(open);
        var failure = Assert.Throws<ProvisioningFailure>(() => new OperatorAuditLog(open, Volume, TimeProvider.System).Open());
        Assert.Equal("audit-permissions", failure.Code);
    }

    [WindowsFact]
    public void Refuses_a_preexisting_audit_file_with_a_broader_explicit_acl()
    {
        if (!OperatingSystem.IsWindows()) return;
        using (var log = Open())
            log.RecordIntent(Manifests.Context(), ProvisioningActions.OrganizationCreate, Guid.CreateVersion7(), null, null);

        var file = new FileInfo(Path.Combine(_directory, OperatorAuditLog.FileName));
        var security = System.IO.FileSystemAclExtensions.GetAccessControl(file);
        var rule = new System.Security.AccessControl.FileSystemAccessRule(
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null),
            System.Security.AccessControl.FileSystemRights.Write, System.Security.AccessControl.AccessControlType.Allow);
        security.AddAccessRule(rule);
        System.IO.FileSystemAclExtensions.SetAccessControl(file, security);
        try
        {
            var failure = Assert.Throws<ProvisioningFailure>(() => Open());
            Assert.Equal("audit-permissions", failure.Code);
        }
        finally
        {
            security.RemoveAccessRule(rule);
            System.IO.FileSystemAclExtensions.SetAccessControl(file, security);
        }
    }

    [Fact]
    public void Audit_file_is_newline_delimited_json_without_secrets()
    {
        using (var log = Open())
        {
            var intent = log.RecordIntent(Manifests.Context(), ProvisioningActions.UserReplacePassword, Guid.CreateVersion7(), Guid.CreateVersion7(), null);
            log.TryRecordOutcome(Manifests.Context(), intent, AuditOutcome.Rejected, "password-reuse");
        }
        var text = File.ReadAllText(Path.Combine(_directory, OperatorAuditLog.FileName), Encoding.UTF8);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Manifests.GoodPassword, text, StringComparison.Ordinal);
    }
}
