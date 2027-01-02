using System.Security.Cryptography;
using System.Text;

namespace BuildPro.Application.Images;

public enum ImageOwner { Project, Material, SupplierProduct, Organization, Avatar }
public readonly record struct ImageTarget(ImageOwner Owner, Guid Id, Guid? SupplierId = null);
public readonly record struct ImageActor(Guid UserId, Guid? OrganizationId);
public sealed record ImageAccess(string? Key, bool CanWrite);
public sealed record ImageStatus(bool HasImage, bool CanWrite, string Revision);
public sealed record OpenImage(Stream Content, string ContentType, string Revision);

public static class ImageLimits
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MaxDimension = 4096;
    public const int KeyLength = 36;
    public const string KeyProperty = "ImageKey";

    public static bool ValidKey(string key) => key.Length == KeyLength
        && Guid.TryParseExact(key[..32], "N", out _)
        && key[32..] is ".jpg" or ".png";

    public static string Revision(string? key) => key is null ? "\"none\""
        : $"\"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}\"";

    public static bool ValidRevision(string? value) => value == Revision(null) ||
        value is { Length: 66 } && value[0] == '"' && value[^1] == '"' &&
        value.AsSpan(1, 64).IndexOfAnyExcept("0123456789abcdef") < 0;
}

public sealed class ImageFailure(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;

    public static ImageFailure Missing() => new(404, "IMAGE_NOT_FOUND");
    public static ImageFailure Forbidden() => new(403, "ACCESS_DENIED");
    public static ImageFailure Changed() => new(412, "IMAGE_CHANGED");
    public static ImageFailure Invalid() => new(422, "IMAGE_INVALID");
    public static ImageFailure TooLarge() => new(413, "IMAGE_TOO_LARGE");
    public static ImageFailure Unavailable() => new(503, "IMAGE_STORAGE_UNAVAILABLE");
}

public interface IImageRecords
{
    Task<ImageAccess?> AccessAsync(ImageActor actor, ImageTarget target, CancellationToken ct);
    Task ReplaceAsync(ImageActor actor, ImageTarget target, string? expected, string? replacement, CancellationToken ct);
}

public interface IPrivateImageStorage
{
    Task<string> SaveAsync(Stream input, string contentType, CancellationToken ct);
    Stream? Open(string key);
    void TryDelete(string key);
}

public sealed class RecordImages(IImageRecords records, IPrivateImageStorage storage)
{
    public async Task<ImageStatus> StatusAsync(ImageActor actor, ImageTarget target, CancellationToken ct)
    {
        var access = await AccessAsync(actor, target, ct);
        return Status(access);
    }

    public async Task<OpenImage> OpenAsync(ImageActor actor, ImageTarget target, CancellationToken ct)
    {
        var key = (await AccessAsync(actor, target, ct)).Key ?? throw ImageFailure.Missing();
        var stream = storage.Open(key);
        if (stream is null)
        {
            // A replacement may have removed the old file after the previous database read.
            key = (await AccessAsync(actor, target, ct)).Key ?? throw ImageFailure.Missing();
            stream = storage.Open(key) ?? throw ImageFailure.Unavailable();
        }
        return new(stream, key.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/jpeg", ImageLimits.Revision(key));
    }

    public async Task<ImageStatus> ReplaceAsync(ImageActor actor, ImageTarget target, string revision,
        Stream input, string contentType, CancellationToken ct)
    {
        var previous = await WritableAsync(actor, target, revision, ct);
        var saved = await storage.SaveAsync(input, contentType, ct);
        try
        {
            await records.ReplaceAsync(actor, target, previous.Key, saved, ct);
        }
        catch (ImageFailure failure) when (failure.Status < 500)
        {
            // The database rejected the change before commit. Storage/commit failures can be ambiguous.
            storage.TryDelete(saved);
            throw;
        }
        if (previous.Key is { } old) storage.TryDelete(old);
        return Status(new(saved, true));
    }

    public async Task<ImageStatus> RemoveAsync(ImageActor actor, ImageTarget target, string revision, CancellationToken ct)
    {
        var previous = await WritableAsync(actor, target, revision, ct);
        await records.ReplaceAsync(actor, target, previous.Key, null, ct);
        if (previous.Key is { } old) storage.TryDelete(old);
        return Status(new(null, true));
    }

    private async Task<ImageAccess> AccessAsync(ImageActor actor, ImageTarget target, CancellationToken ct) =>
        await records.AccessAsync(actor, target, ct) ?? throw ImageFailure.Missing();

    private async Task<ImageAccess> WritableAsync(ImageActor actor, ImageTarget target, string revision, CancellationToken ct)
    {
        var access = await AccessAsync(actor, target, ct);
        if (!access.CanWrite) throw ImageFailure.Forbidden();
        if (ImageLimits.Revision(access.Key) != revision) throw ImageFailure.Changed();
        return access;
    }

    private static ImageStatus Status(ImageAccess access) => new(access.Key is not null, access.CanWrite, ImageLimits.Revision(access.Key));
}
