using System.Runtime.InteropServices;
using System.Text.Json;
using BuildPro.Infrastructure.Persistence;

namespace BuildPro.UnitTests.Identity;

public sealed class PrivatePostgresProofFileTests : IDisposable
{
    private static readonly IsolatedDatabaseProof Proof = new("127.0.0.1", 5432, "buildpro_test_fixture", "owner", 42, 43);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("buildpro-proof-");

    [LinuxProofTheory]
    [InlineData(UnixFileMode.UserRead)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    public void Owner_only_regular_files_are_accepted(UnixFileMode mode) =>
        Assert.Equal(Proof, IsolatedDatabaseTarget.ReadProof(WriteProof(mode)));

    [LinuxProofTheory]
    [InlineData(UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherRead)]
    [InlineData(UnixFileMode.OtherWrite)]
    [InlineData(UnixFileMode.UserExecute)]
    public void Additional_access_is_rejected(UnixFileMode extra)
    {
        var path = WriteProof(UnixFileMode.UserRead | UnixFileMode.UserWrite | extra);
        Assert.Contains("mode", Assert.Throws<InvalidOperationException>(() => IsolatedDatabaseTarget.ReadProof(path)).Message);
    }

    [LinuxProofFact]
    public void Symlinks_and_directories_are_rejected()
    {
        var path = WriteProof(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var link = Path.Combine(_directory.FullName, "proof-link.json");
        File.CreateSymbolicLink(link, path);
        Assert.Throws<InvalidOperationException>(() => IsolatedDatabaseTarget.ReadProof(link));
        Assert.Throws<InvalidOperationException>(() => IsolatedDatabaseTarget.ReadProof(_directory.FullName));
    }

    [LinuxProofFact(requireNonRoot: true)]
    public void A_foreign_owned_file_is_rejected_before_its_contents_are_read() =>
        Assert.Contains("owned by the effective user",
            Assert.Throws<InvalidOperationException>(() => IsolatedDatabaseTarget.ReadProof("/proc/version")).Message);

    private string WriteProof(UnixFileMode mode)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        var path = Path.Combine(_directory.FullName, "proof.json");
        File.WriteAllText(path, JsonSerializer.Serialize(Proof));
        File.SetUnixFileMode(path, mode);
        return path;
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private sealed class LinuxProofFactAttribute : FactAttribute
    {
        public LinuxProofFactAttribute(bool requireNonRoot = false)
        {
            Skip = UnsupportedPlatform;
            if (requireNonRoot && Environment.UserName == "root")
                Skip = "The foreign-owner probe requires an unprivileged process.";
        }
    }

    private sealed class LinuxProofTheoryAttribute : TheoryAttribute
    {
        public LinuxProofTheoryAttribute() => Skip = UnsupportedPlatform;
    }

    private static string? UnsupportedPlatform =>
        OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64
            ? null : "The proof file guard uses Linux x64 or Arm64.";
}
