using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BuildPro.AccountProvisioning;

internal static class AuditPhase
{
    public const string Intent = "intent";
    public const string Outcome = "outcome";
    public const string Reconciliation = "reconciliation";
}

internal static class AuditOutcome
{
    public const string Succeeded = "succeeded";
    public const string Rejected = "rejected";   // Validated before commit; the transaction was rolled back.
    public const string Failed = "failed";       // Failed before commit; the transaction was rolled back.
    public const string Unknown = "unknown";     // Commit was attempted and its result is not known.
    public const string Applied = "applied";     // Reconciliation: the change is present in the database.
    public const string NotApplied = "not-applied";
}

/// <summary>Who did what, where. Holds identifiers only: no names, emails, credentials, hashes or tokens.</summary>
internal sealed record AuditContext(string OperatorAccount, VerifiedTarget Target);

/// <summary>One append-only JSON line. PreviousHash chains each line to the SHA-256 of the line before it.</summary>
internal sealed record AuditRecord(
    int Version,
    long Sequence,
    DateTimeOffset TimestampUtc,
    Guid CorrelationId,
    string Phase,
    string Action,
    string OperatorAccount,
    string DatabaseLogin,
    string TargetLabel,
    long SystemIdentifier,
    uint DatabaseOid,
    string AuthorizationReference,
    Guid? OrganizationId,
    Guid? UserId,
    IReadOnlyList<string>? Roles,
    string? Outcome,
    string? Reason,
    string PreviousHash);

/// <summary>
/// Restricted, append-only, hash-chained operator audit log. Intent is written (and flushed) before any
/// database transaction begins; outcome is written after commit or rollback. The two stores are not atomic:
/// an intent without a final outcome blocks further changes until it is reconciled.
/// </summary>
internal sealed class OperatorAuditLog : IDisposable
{
    public const string FileName = "provisioning-audit.jsonl";
    private const string LockName = "provisioning-audit.lock";
    private static readonly string Genesis = new('0', 64);
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false
    };

    private readonly string _directory;
    private readonly string? _requiredVolumeRoot;
    private readonly TimeProvider _clock;
    private readonly List<AuditRecord> _records = [];
    private FileStream? _sessionLock;
    private string _lastHash = Genesis;

    public OperatorAuditLog(string directory, string? requiredVolumeRoot, TimeProvider clock)
    {
        _directory = directory;
        _requiredVolumeRoot = requiredVolumeRoot;
        _clock = clock;
    }

    public string FilePath => Path.Combine(_directory, FileName);
    public IReadOnlyList<AuditRecord> Records => _records;

    /// <summary>Validates and restricts the directory, takes the single-operator lock and verifies the hash chain.</summary>
    public void Open()
    {
        try
        {
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!Path.IsPathFullyQualified(_directory) || !string.Equals(
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(_directory)), Path.TrimEndingDirectorySeparator(_directory), comparison))
                throw ProvisioningFailure.Audit("audit-path", "The audit directory must be an absolute, normalized path.");
            if (_requiredVolumeRoot is not null && !string.Equals(Path.GetPathRoot(_directory), _requiredVolumeRoot, comparison))
                throw ProvisioningFailure.Audit("audit-volume", $"The audit directory must be on {_requiredVolumeRoot}.");
            for (var parent = new DirectoryInfo(_directory).Parent; parent is not null; parent = parent.Parent)
                if (parent.Exists && parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw ProvisioningFailure.Audit("audit-directory", "The audit directory's parents must not contain links or mount points.");
            AuditDirectoryAccess.EnsureRestricted(_directory);
            var lockPath = Path.Combine(_directory, LockName);
            RequireRegularFileIfPresent(lockPath);
            _sessionLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.None);
            if (OperatingSystem.IsWindows()) AuditDirectoryAccess.EnsureWindowsFile(_sessionLock);
        }
        catch (ProvisioningFailure)
        {
            Dispose();
            throw;
        }
        catch (IOException)
        {
            Dispose();
            throw ProvisioningFailure.Audit("audit-busy", "Another provisioning session holds the audit log, or it cannot be locked.");
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or NotSupportedException or ArgumentException
            or PrivilegeNotHeldException)
        {
            Dispose();
            throw ProvisioningFailure.Audit("audit-unavailable", "The audit directory cannot be prepared with restricted access.");
        }
        try
        {
            Load();
        }
        catch
        {
            Dispose(); // Never keep the session lock for a log that failed verification.
            throw;
        }
    }

    private void Load()
    {
        _records.Clear();
        _lastHash = Genesis;
        try
        {
            RequireRegularFileIfPresent(FilePath);
            if (!File.Exists(FilePath)) return;
            var bytes = File.ReadAllBytes(FilePath);
            var start = 0;
            long sequence = 0;
            while (start < bytes.Length)
            {
                var end = Array.IndexOf(bytes, (byte)'\n', start);
                if (end < 0) throw Tampered(); // Incomplete trailing line.
                var line = bytes.AsSpan(start, end - start);
                var record = JsonSerializer.Deserialize<AuditRecord>(line, Json) ?? throw Tampered();
                if (record.Version != 1 || record.Sequence != ++sequence || record.PreviousHash != _lastHash) throw Tampered();
                _lastHash = Convert.ToHexStringLower(SHA256.HashData(line));
                _records.Add(record);
                start = end + 1;
            }
        }
        catch (JsonException)
        {
            throw Tampered();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw ProvisioningFailure.Audit("audit-unreadable", "The audit log cannot be read.");
        }
    }

    private static ProvisioningFailure Tampered() => ProvisioningFailure.Audit("audit-integrity",
        "The audit log is incomplete or its hash chain is broken. Stop and investigate before any further change.");

    /// <summary>Intents whose final outcome is missing or unknown, and which have not been reconciled.</summary>
    public IReadOnlyList<AuditRecord> UnresolvedIntents()
    {
        var closed = _records.Where(r => r.Phase == AuditPhase.Reconciliation
                || r.Phase == AuditPhase.Outcome && r.Outcome != AuditOutcome.Unknown)
            .Select(r => r.CorrelationId).ToHashSet();
        return _records.Where(r => r.Phase == AuditPhase.Intent && !closed.Contains(r.CorrelationId)).ToArray();
    }

    public void RequireNoUnresolvedIntents()
    {
        var unresolved = UnresolvedIntents();
        if (unresolved.Count > 0)
            throw new ProvisioningFailure(ExitCode.ReconciliationRequired, "reconciliation-required",
                "Earlier operations have no confirmed outcome. Check the database and run 'audit reconcile' for: "
                + string.Join(", ", unresolved.Select(r => $"{r.CorrelationId} ({r.Action})")));
    }

    /// <summary>Writes and flushes the intent. Throws (and nothing may be written to the database) on failure.</summary>
    public AuditRecord RecordIntent(AuditContext context, string action, Guid? organizationId, Guid? userId,
        IReadOnlyList<string>? roles) =>
        Append(context, Guid.CreateVersion7(), AuditPhase.Intent, action, organizationId, userId, roles, null, null);

    public bool TryRecordOutcome(AuditContext context, AuditRecord intent, string outcome, string? reason)
    {
        try
        {
            Append(context, intent.CorrelationId, AuditPhase.Outcome, intent.Action, intent.OrganizationId, intent.UserId,
                intent.Roles, outcome, reason);
            return true;
        }
        catch (ProvisioningFailure)
        {
            return false;
        }
    }

    public AuditRecord RecordReconciliation(AuditContext context, AuditRecord intent, string resolution) =>
        Append(context, intent.CorrelationId, AuditPhase.Reconciliation, intent.Action, intent.OrganizationId, intent.UserId,
            intent.Roles, resolution, "operator-reconciled");

    private AuditRecord Append(AuditContext context, Guid correlationId, string phase, string action, Guid? organizationId,
        Guid? userId, IReadOnlyList<string>? roles, string? outcome, string? reason)
    {
        if (_sessionLock is null) throw ProvisioningFailure.Audit("audit-not-open", "The audit log is not open.");
        var record = new AuditRecord(1, _records.Count + 1L, _clock.GetUtcNow().ToUniversalTime(), correlationId, phase, action,
            context.OperatorAccount, context.Target.OperatorLogin, context.Target.TargetLabel, context.Target.SystemIdentifier,
            context.Target.DatabaseOid, context.Target.AuthorizationReference, organizationId, userId, roles, outcome, reason, _lastHash);
        var line = JsonSerializer.SerializeToUtf8Bytes(record, Json);
        try
        {
            RequireRegularFileIfPresent(FilePath);
            var options = new FileStreamOptions
            {
                Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.Read, Options = FileOptions.WriteThrough
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var stream = new FileStream(FilePath, options);
            if (OperatingSystem.IsWindows()) AuditDirectoryAccess.EnsureWindowsFile(stream);
            var buffer = new byte[line.Length + 1];
            line.CopyTo(buffer, 0);
            buffer[^1] = (byte)'\n';
            stream.Write(buffer);
            stream.Flush(flushToDisk: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw ProvisioningFailure.Audit("audit-write-failed", "The audit record could not be written; no database change was attempted for an intent.");
        }
        _lastHash = Convert.ToHexStringLower(SHA256.HashData(line));
        _records.Add(record);
        return record;
    }

    private static void RequireRegularFileIfPresent(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw ProvisioningFailure.Audit("audit-file", "The audit log and its lock must be regular files.");
            if (OperatingSystem.IsWindows()) AuditDirectoryAccess.EnsureWindowsFile(path);
        }
        catch (FileNotFoundException)
        {
            // The first invocation creates the files in the restricted directory.
        }
    }

    public void Dispose()
    {
        _sessionLock?.Dispose();
        _sessionLock = null;
    }
}

/// <summary>Creates the audit directory with owner-only access, or verifies that an existing one is restricted.</summary>
internal static class AuditDirectoryAccess
{
    public static void EnsureRestricted(string directory)
    {
        if (OperatingSystem.IsWindows()) EnsureWindows(directory);
        else EnsureUnix(directory);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void EnsureWindows(string directory)
    {
        var info = new DirectoryInfo(directory);
        var allowed = AllowedWindowsAccounts();
        if (!info.Exists)
        {
            if (info.Parent is null || !info.Parent.Exists)
                throw ProvisioningFailure.Audit("audit-parent", "The audit directory's parent must already exist.");
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.SetOwner(allowed[0]);
            foreach (var sid in allowed)
                security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            info.Create(security);
            info.Refresh();
        }
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw ProvisioningFailure.Audit("audit-directory", "The audit directory must not be a link.");
        var current = info.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        if (!current.AreAccessRulesProtected)
            throw ProvisioningFailure.Audit("audit-permissions",
                "The audit directory must not inherit permissions or grant access beyond the operator, SYSTEM and Administrators.");
        VerifyWindowsAcl(current, allowed);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static void EnsureWindowsFile(string path)
    {
        // An existing file may have an explicit ACL wider than its protected parent directory.
        // Windows traversal privileges can permit access to such a file even without listing the parent.
        var security = new FileInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        VerifyWindowsAcl(security, AllowedWindowsAccounts());
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static void EnsureWindowsFile(FileStream stream) =>
        VerifyWindowsAcl(stream.GetAccessControl(), AllowedWindowsAccounts());

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static SecurityIdentifier[] AllowedWindowsAccounts()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return [identity.User ?? throw ProvisioningFailure.Audit("audit-identity", "The operator account has no SID."),
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)];
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void VerifyWindowsAcl(FileSystemSecurity security, SecurityIdentifier[] allowed)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier));
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>();
        if (owner is not SecurityIdentifier sid || !allowed.Contains(sid)
            || rules.Any(r => r.AccessControlType == AccessControlType.Allow && !allowed.Contains((SecurityIdentifier)r.IdentityReference)))
            throw ProvisioningFailure.Audit("audit-permissions", "Audit files and their directory must be owned and accessible only by the operator, SYSTEM and Administrators.");
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void EnsureUnix(string directory)
    {
        const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        var info = new DirectoryInfo(directory);
        if (!info.Exists)
        {
            if (info.Parent is null || !info.Parent.Exists)
                throw ProvisioningFailure.Audit("audit-parent", "The audit directory's parent must already exist.");
            Directory.CreateDirectory(directory, ownerOnly);
            info.Refresh();
        }
        if (info.LinkTarget is not null || info.UnixFileMode != ownerOnly)
            throw ProvisioningFailure.Audit("audit-permissions", "The audit directory must be a real directory with mode 0700.");
    }
}
