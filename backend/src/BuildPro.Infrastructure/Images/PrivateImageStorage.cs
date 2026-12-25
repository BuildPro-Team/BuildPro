using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using BuildPro.Application.Images;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace BuildPro.Infrastructure.Images;

internal sealed class PrivateImageStorage(string? configuredRoot, string appRoot, ILogger<PrivateImageStorage> logger) : IPrivateImageStorage
{
    private static readonly byte[] Png = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] Jpeg = [255, 216, 255];
    // Bound peak decoded memory even when several users send valid maximum-size images together.
    private readonly SemaphoreSlim decoder = new(2);

    public async Task<string> SaveAsync(Stream input, string contentType, CancellationToken ct)
    {
        var root = Root();
        var isPng = contentType == "image/png";
        if (!isPng && contentType != "image/jpeg") throw new ImageFailure(415, "IMAGE_TYPE_UNSUPPORTED");
        var key = Guid.NewGuid().ToString("N") + (isPng ? ".png" : ".jpg");
        var temporary = Path.Combine(root, key + ".tmp");
        if (!await decoder.WaitAsync(0, ct)) throw new ImageFailure(429, "IMAGE_UPLOAD_BUSY");
        var staged = false;
        try
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[64 * 1024];
            int read;
            while ((read = await input.ReadAsync(chunk, ct)) != 0)
            {
                if (buffer.Length + read > ImageLimits.MaxBytes) throw ImageFailure.TooLarge();
                buffer.Write(chunk, 0, read);
            }
            if (!buffer.GetBuffer().AsSpan(0, (int)buffer.Length).StartsWith(isPng ? Png : Jpeg)) throw ImageFailure.Invalid();
            using var data = SKData.CreateCopy(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
            using var codec = SKCodec.Create(data);
            var format = isPng ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg;
            if (codec is null || codec.EncodedFormat != format || codec.FrameCount > 1 ||
                codec.Info.Width is < 1 or > ImageLimits.MaxDimension || codec.Info.Height is < 1 or > ImageLimits.MaxDimension)
                throw ImageFailure.Invalid();
            ct.ThrowIfCancellationRequested();
            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888,
                isPng ? SKAlphaType.Unpremul : SKAlphaType.Opaque);
            using var bitmap = new SKBitmap(info);
            if (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success) throw ImageFailure.Invalid();
            using var oriented = Orient(bitmap, codec.EncodedOrigin);
            using var encoded = (oriented ?? bitmap).Encode(format, 85) ?? throw ImageFailure.Invalid();
            if (encoded.Size > ImageLimits.MaxBytes) throw ImageFailure.TooLarge();
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous,
                BufferSize = 64 * 1024
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var output = new FileStream(temporary, options))
            {
                staged = true;
                await output.WriteAsync(encoded.AsSpan().ToArray(), ct);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, Path.Combine(root, key));
            return key;
        }
        finally
        {
            decoder.Release();
            if (staged) DeleteFile(temporary);
        }
    }

    private static SKBitmap? Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft) return null;
        var width = source.Width;
        var height = source.Height;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var oriented = new SKBitmap(swap ? height : width, swap ? width : height);
        try
        {
            var matrix = origin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
                _ => SKMatrix.Identity
            };
            using var canvas = new SKCanvas(oriented);
            canvas.Clear(SKColors.Transparent);
            canvas.SetMatrix(matrix);
            canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions());
            canvas.Flush();
            return oriented;
        }
        catch
        {
            oriented.Dispose();
            throw;
        }
    }

    public Stream? Open(string key)
    {
        var file = new FileInfo(FilePath(key));
        if (file.LinkTarget is not null || file.Exists && file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw ImageFailure.Unavailable();
        try { return new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 64 * 1024, useAsync: true); }
        catch (FileNotFoundException) { return null; }
    }

    public void TryDelete(string key)
    {
        try { DeleteFile(FilePath(key)); }
        catch (Exception error) when (error is ImageFailure or IOException or UnauthorizedAccessException)
        { logger.LogWarning("Image file cleanup could not be completed."); }
    }

    private void DeleteFile(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { logger.LogWarning("Image file cleanup could not be completed."); }
    }

    private string FilePath(string key) => ImageLimits.ValidKey(key) ? Path.Combine(Root(), key) : throw ImageFailure.Unavailable();

    private string Root()
    {
        if (string.IsNullOrWhiteSpace(configuredRoot) || !Path.IsPathFullyQualified(configuredRoot)) throw ImageFailure.Unavailable();
        var directory = new DirectoryInfo(configuredRoot);
        var volume = directory.Root.FullName;
        if (directory.Parent is null || OperatingSystem.IsWindows() && !volume.Equals(@"D:\", StringComparison.OrdinalIgnoreCase))
            throw ImageFailure.Unavailable();
        if (Within(appRoot, directory.FullName) || Within(directory.FullName, appRoot))
            throw ImageFailure.Unavailable();
        for (var parent = directory; parent is not null; parent = parent.Parent)
            if (parent.LinkTarget is not null || parent.Exists && parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw ImageFailure.Unavailable();
        if (OperatingSystem.IsWindows()) EnsurePrivateWindowsDirectory(directory);
        else
        {
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Directory.CreateDirectory(directory.FullName, ownerOnly);
            if ((File.GetUnixFileMode(directory.FullName) & ~ownerOnly) != 0) throw ImageFailure.Unavailable();
        }
        return directory.FullName;
    }

    private static bool Within(string parent, string child)
    {
        var relative = Path.GetRelativePath(parent, child);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    [SupportedOSPlatform("windows")]
    private static void EnsurePrivateWindowsDirectory(DirectoryInfo directory)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var allowed = new[]
        {
            identity.User ?? throw ImageFailure.Unavailable(),
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
        };
        if (!directory.Exists)
        {
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (var account in allowed.Distinct())
                acl.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            directory.Create(acl);
        }
        var rules = directory.GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier));
        if (rules.OfType<FileSystemAccessRule>().Any(rule => rule.AccessControlType == AccessControlType.Allow
            && !allowed.Contains((SecurityIdentifier)rule.IdentityReference)))
            throw ImageFailure.Unavailable();
    }
}
