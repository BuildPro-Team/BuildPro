using BuildPro.Application.Images;
using BuildPro.Infrastructure.Images;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace BuildPro.IntegrationTests.Images;

public sealed class RecordImageTests
{
    [Theory]
    [InlineData("image/png", SKEncodedImageFormat.Png)]
    [InlineData("image/jpeg", SKEncodedImageFormat.Jpeg)]
    public async Task Private_storage_reencodes_supported_images_and_rejects_invalid_inputs(
        string contentType, SKEncodedImageFormat format)
    {
        var root = Path.Combine(Path.GetTempPath(), $"buildpro-image-test-{Guid.NewGuid():N}");
        var storage = new PrivateImageStorage(root, Path.Combine(Path.GetTempPath(), "buildpro-test-app"),
            NullLogger<PrivateImageStorage>.Instance);
        try
        {
            var source = Picture(format);
            using var withTrailingBytes = new MemoryStream([..source, ..new byte[128]]);
            var key = await storage.SaveAsync(withTrailingBytes, contentType, default);
            Assert.True(ImageLimits.ValidKey(key));
            await using (var file = storage.Open(key)!)
            {
                using var copy = new MemoryStream();
                await file.CopyToAsync(copy);
                Assert.True(copy.Length < withTrailingBytes.Length);
                using var bitmap = SKBitmap.Decode(copy.ToArray());
                Assert.Equal((3, 2), (bitmap.Width, bitmap.Height));
            }

            var wrongType = contentType == "image/png" ? "image/jpeg" : "image/png";
            Assert.Equal(422, (await Assert.ThrowsAsync<ImageFailure>(() =>
                storage.SaveAsync(new MemoryStream(source), wrongType, default))).Status);
            Assert.Equal(422, (await Assert.ThrowsAsync<ImageFailure>(() =>
                storage.SaveAsync(new MemoryStream(source[..10]), contentType, default))).Status);
            Assert.Equal(422, (await Assert.ThrowsAsync<ImageFailure>(() =>
                storage.SaveAsync(new MemoryStream(Picture(format, 4097)), contentType, default))).Status);
            Assert.Equal(413, (await Assert.ThrowsAsync<ImageFailure>(() =>
                storage.SaveAsync(new MemoryStream(new byte[ImageLimits.MaxBytes + 1]), contentType, default))).Status);
            Assert.Equal(503, Assert.Throws<ImageFailure>(() => storage.Open("../private")).Status);
            Assert.Single(Directory.EnumerateFiles(root));
            storage.TryDelete(key);
            Assert.Null(storage.Open(key));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file);
                Directory.Delete(root);
            }
        }
    }

    [Fact]
    public async Task Concurrent_writes_preserve_winner_and_discard_only_the_rejected_upload()
    {
        var first = Guid.NewGuid().ToString("N") + ".png";
        var second = Guid.NewGuid().ToString("N") + ".png";
        var subject = new ImageTarget(ImageOwner.Project, Guid.NewGuid());
        var actor = new ImageActor(Guid.NewGuid(), Guid.NewGuid());
        var store = new TestStorage { Next = first };
        var records = new ConditionalRecords();
        var images = new RecordImages(records, store);

        await images.ReplaceAsync(actor, subject, ImageLimits.Revision(null), Stream.Null, "image/png", default);
        store.Next = second;
        records.Conflict = true;
        var rejected = await Assert.ThrowsAsync<ImageFailure>(() =>
            images.ReplaceAsync(actor, subject, ImageLimits.Revision(first), Stream.Null, "image/png", default));
        Assert.Equal(412, rejected.Status);
        Assert.Equal(first, records.Key);
        Assert.Equal(new[] { second }, store.Deleted);

        records.Conflict = false;
        await images.RemoveAsync(actor, subject, ImageLimits.Revision(first), default);
        Assert.Null(records.Key);
        Assert.Equal(new[] { second, first }, store.Deleted);
    }

    [Fact]
    public async Task Denials_and_ambiguous_commit_failures_never_delete_the_current_file()
    {
        var target = new ImageTarget(ImageOwner.Avatar, Guid.NewGuid());
        var actor = new ImageActor(Guid.NewGuid(), Guid.NewGuid());
        var file = Guid.NewGuid().ToString("N") + ".png";
        var storage = new TestStorage { Next = file };
        var records = new ConditionalRecords { Visible = false };
        var images = new RecordImages(records, storage);
        Assert.Equal(404, (await Assert.ThrowsAsync<ImageFailure>(() =>
            images.ReplaceAsync(actor, target, "\"none\"", Stream.Null, "image/png", default))).Status);
        records.Visible = true;
        records.Writable = false;
        Assert.Equal(403, (await Assert.ThrowsAsync<ImageFailure>(() =>
            images.ReplaceAsync(actor, target, "\"none\"", Stream.Null, "image/png", default))).Status);
        Assert.Equal(0, storage.Saves);
        records.Writable = true;
        records.AmbiguousCommit = true;
        await Assert.ThrowsAsync<IOException>(() =>
            images.ReplaceAsync(actor, target, "\"none\"", Stream.Null, "image/png", default));
        Assert.Equal(file, records.Key);
        Assert.Empty(storage.Deleted);
    }

    [Fact]
    public async Task Storage_failures_preserve_committed_metadata_and_the_previous_object()
    {
        var current = Guid.NewGuid().ToString("N") + ".png";
        var target = new ImageTarget(ImageOwner.Avatar, Guid.NewGuid());
        var actor = new ImageActor(Guid.NewGuid(), Guid.NewGuid());
        var records = new ConditionalRecords();
        await records.ReplaceAsync(actor, target, null, current, default);
        var storage = new TestStorage { FailSave = true };
        var images = new RecordImages(records, storage);

        Assert.Equal(503, (await Assert.ThrowsAsync<ImageFailure>(() =>
            images.ReplaceAsync(actor, target, ImageLimits.Revision(current), Stream.Null, "image/png", default))).Status);
        Assert.Equal(current, records.Key);
        Assert.Empty(storage.Deleted);
        Assert.Equal(503, (await Assert.ThrowsAsync<ImageFailure>(() => images.OpenAsync(actor, target, default))).Status);
    }

    [Fact]
    public void Image_migration_matches_runtime_model_without_a_database_connection()
    {
        var options = new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql().Options;
        using var db = new BuildProDbContext(options);
        Assert.Contains("20261212110000_AddRecordImages", db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
        var saved = db.Model.GetEntityTypes().Where(entity => entity.FindProperty(ImageLimits.KeyProperty) is not null)
            .OrderBy(entity => entity.GetTableName()).ToArray();
        Assert.Equal(new[] { "materials", "organizations", "projects", "supplier_materials", "users" },
            saved.Select(entity => entity.GetTableName()));
        Assert.All(saved, entity => Assert.True(entity.FindProperty(ImageLimits.KeyProperty)!.IsNullable));
        using var historical = new BuildProDbContext(BeforeImageKeys.Options(options));
        Assert.DoesNotContain(historical.Model.GetEntityTypes(), entity => entity.FindProperty(ImageLimits.KeyProperty) is not null);
    }

    internal static byte[] Picture(SKEncodedImageFormat format, int width = 3)
    {
        using var bitmap = new SKBitmap(width, 2);
        bitmap.Erase(SKColors.Teal);
        using var result = bitmap.Encode(format, 85);
        return result.ToArray();
    }

    private sealed class ConditionalRecords : IImageRecords
    {
        public string? Key { get; private set; }
        public bool Conflict { get; set; }
        public bool Visible { get; set; } = true;
        public bool Writable { get; set; } = true;
        public bool AmbiguousCommit { get; set; }

        public Task<ImageAccess?> AccessAsync(ImageActor actor, ImageTarget target, CancellationToken ct) =>
            Task.FromResult<ImageAccess?>(Visible ? new(Key, Writable) : null);

        public Task ReplaceAsync(ImageActor actor, ImageTarget target, string? expected, string? replacement, CancellationToken ct)
        {
            if (Conflict || Key != expected) throw ImageFailure.Changed();
            Key = replacement;
            if (AmbiguousCommit) throw new IOException();
            return Task.CompletedTask;
        }
    }

    private sealed class TestStorage : IPrivateImageStorage
    {
        public string Next { get; set; } = "";
        public int Saves { get; private set; }
        public bool FailSave { get; init; }
        public List<string> Deleted { get; } = [];

        public Task<string> SaveAsync(Stream input, string contentType, CancellationToken ct)
        {
            Saves++;
            if (FailSave) throw ImageFailure.Unavailable();
            return Task.FromResult(Next);
        }
        public Stream? Open(string key) => null;
        public void TryDelete(string key) => Deleted.Add(key);
    }
}
