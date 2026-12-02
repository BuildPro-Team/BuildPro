using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BuildPro.Infrastructure.Persistence;

internal static class PrivatePostgresProofFile
{
    private const int OpenPathOnly = 1 << 21; // O_PATH
    private const int CloseOnExec = 1 << 19; // O_CLOEXEC
    private const int EmptyPath = 0x1000; // AT_EMPTY_PATH
    private const uint TypeModeAndUid = 0x000b; // STATX_TYPE | STATX_MODE | STATX_UID
    private const ushort FileTypeMask = 0xf000;
    private const ushort RegularFile = 0x8000;

    public static FileStream OpenRead(string path)
    {
        if (!OperatingSystem.IsLinux())
            throw new InvalidOperationException("Disposable PostgreSQL proof requires Linux file ownership checks.");

        // Linux O_NOFOLLOW differs between these two supported ABIs.
        var noFollow = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => 1 << 17,
            Architecture.Arm64 => 1 << 15,
            _ => throw new InvalidOperationException("Disposable PostgreSQL proof requires Linux x64 or Arm64.")
        };
        var descriptor = Open(path, OpenPathOnly | CloseOnExec | noFollow);
        if (descriptor < 0)
            throw new InvalidOperationException("Disposable PostgreSQL proof cannot be opened.");

        using var handle = new SafeFileHandle(descriptor, ownsHandle: true);
        if (Statx(handle, "", EmptyPath, TypeModeAndUid, out var metadata) != 0
            || (metadata.Mask & TypeModeAndUid) != TypeModeAndUid
            || (metadata.Mode & FileTypeMask) != RegularFile)
            throw new InvalidOperationException("Disposable PostgreSQL proof must be a regular file.");
        if (metadata.UserId != GetEffectiveUserId())
            throw new InvalidOperationException("Disposable PostgreSQL proof must be owned by the effective user.");

        var permissions = (UnixFileMode)(metadata.Mode & ~FileTypeMask);
        if (permissions is not (UnixFileMode.UserRead or (UnixFileMode.UserRead | UnixFileMode.UserWrite)))
            throw new InvalidOperationException("Disposable PostgreSQL proof file mode must be 0400 or 0600.");

        // Read the inode just checked, even if the original path has since been replaced.
        return File.OpenRead($"/proc/self/fd/{descriptor}");
    }

    // Offsets and size are defined by Linux's fixed struct statx userspace ABI.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct FileMetadata
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(20)] public uint UserId;
        [FieldOffset(28)] public ushort Mode;
    }

    [DllImport("libc", EntryPoint = "open")]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "statx")]
    private static extern int Statx(SafeFileHandle descriptor, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out FileMetadata metadata);

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}
