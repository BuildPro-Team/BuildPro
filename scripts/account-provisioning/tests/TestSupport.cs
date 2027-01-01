using System.Security.Cryptography;
using System.Text.Json;

namespace BuildPro.AccountProvisioning.Tests;

/// <summary>Scripted operator console. Secrets are queued as strings; nothing is ever echoed by the code under test.</summary>
internal sealed class FakeConsole : IOperatorConsole
{
    private readonly Queue<string?> _secrets = new();
    private readonly Queue<string?> _lines = new();
    public bool IsInteractive { get; set; } = true;
    public List<string> Output { get; } = [];
    public List<string> Errors { get; } = [];
    public int SecretReads { get; private set; }
    public string AllText => string.Join("\n", Output.Concat(Errors));

    public FakeConsole Secret(string? value)
    {
        _secrets.Enqueue(value);
        return this;
    }

    public FakeConsole Line(string? value)
    {
        _lines.Enqueue(value);
        return this;
    }

    public void WriteLine(string text) => Output.Add(text);
    public void WriteError(string text) => Errors.Add(text);
    public string? ReadLine() => _lines.Count > 0 ? _lines.Dequeue() : null;

    public char[]? ReadSecret()
    {
        SecretReads++;
        if (_secrets.Count == 0) throw new InvalidOperationException("Unexpected secret prompt.");
        return _secrets.Dequeue()?.ToCharArray();
    }
}

/// <summary>A unique directory below the process temp root (configured on D: for this repository's verification).</summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "buildpro-account-provisioning-tests",
        Guid.NewGuid().ToString("N"));

    public TempDirectory() => Directory.CreateDirectory(Path);

    public string Child(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal static class Manifests
{
    public const string Operator = @"WORKSTATION\pilot-operator";
    public const string Label = "pilot-acme";
    public const string GoodPassword = "Correct-Horse-Battery-Staple-42";

    public static PilotTargetManifest Valid(string auditDirectory, DateTimeOffset? now = null) => new(
        PilotTargetPolicy.Purpose, Label, "db.pilot.internal", 5432, "buildpro_pilot_acme", "buildpro_provisioner_ops",
        7_300_000_000_000_000_001, 16_500, "20261128201659_AddTaskManagement", "VerifyFull", [Operator], "ISSUE-123",
        (now ?? DateTimeOffset.UtcNow).AddDays(7), auditDirectory);

    public static (string Path, string Sha256) Write(TempDirectory directory, string json)
    {
        var path = directory.Child($"manifest-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return (path, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
    }

    public static (string Path, string Sha256) Write(TempDirectory directory, PilotTargetManifest manifest) =>
        Write(directory, JsonSerializer.Serialize(manifest));

    public static VerifiedTarget Verified(string label = Label) =>
        new(label, "buildpro_provisioner_ops", 7_300_000_000_000_000_001, 16_500, "20261128201659_AddTaskManagement", "ISSUE-123");

    public static AuditContext Context(string label = Label) => new(Operator, Verified(label));
}

public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "The operator CLI and its D: audit-volume policy are Windows-only.";
    }
}
