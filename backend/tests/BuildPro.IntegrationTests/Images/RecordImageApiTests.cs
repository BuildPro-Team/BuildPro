using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildPro.Api.Authentication;
using BuildPro.Application.Authentication;
using BuildPro.Application.Images;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace BuildPro.IntegrationTests.Images;

[Collection("PostgreSQL")]
public sealed class RecordImageApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Avatar_image_requires_auth_csrf_and_scope_and_allows_one_concurrent_replacement()
    {
        var harness = new AuthenticationHarness(fixture);
        var owner = await harness.SeedAsync();
        await harness.SeedAsync(email: "image-other@example.test");
        using var authentication = new AuthenticationApiFactory(harness);
        using var application = authentication.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IPrivateImageStorage>();
            services.AddSingleton<IPrivateImageStorage>(_ => new MemoryStorage());
        }));
        using var ownerClient = Client(application);
        using var outsider = Client(application);
        var path = $"/api/v1/images/avatars/{owner.Id:D}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await ownerClient.GetAsync(path + "/status")).StatusCode);
        var web = await harness.LoginAsync(transport: SessionTransport.WebCookie);
        ownerClient.DefaultRequestHeaders.Add("Cookie", AuthenticationHttp.Cookie + "=" + web.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(ownerClient, path, HttpMethod.Put, "\"none\"")).StatusCode);
        ownerClient.DefaultRequestHeaders.Remove("Cookie");
        var mobile = await harness.LoginAsync();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mobile.Secret);
        var other = await harness.LoginAsync("image-other@example.test");
        outsider.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other.Secret);

        using var empty = await ownerClient.GetAsync(path + "/status");
        var initial = await empty.Content.ReadFromJsonAsync<ImageStatus>();
        Assert.Equal(new ImageStatus(false, true, "\"none\""), initial);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(path + "/status")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(outsider, path, HttpMethod.Put, initial!.Revision)).StatusCode);

        var responses = await Task.WhenAll(SendAsync(ownerClient, path, HttpMethod.Put, initial.Revision),
            SendAsync(ownerClient, path, HttpMethod.Put, initial.Revision));
        using var accepted = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.PreconditionFailed);
        var result = await accepted.Content.ReadFromJsonAsync<ImageStatus>();
        using var current = await ownerClient.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.True(current.Headers.CacheControl!.NoStore);
        Assert.Equal("image/png", current.Content.Headers.ContentType!.MediaType);
        Assert.Equal(result!.Revision, current.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(path)).StatusCode);
        using var removed = await SendAsync(ownerClient, path, HttpMethod.Delete, result.Revision);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerClient.GetAsync(path)).StatusCode);
    }

    private static HttpClient Client(WebApplicationFactory<Program> application) => application.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false, AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, HttpMethod method, string revision)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.IfMatch.ParseAdd(revision);
        if (method == HttpMethod.Put)
            request.Content = new ByteArrayContent(RecordImageTests.Picture(SKEncodedImageFormat.Png))
            {
                Headers = { ContentType = new MediaTypeHeaderValue("image/png") }
            };
        return await client.SendAsync(request);
    }

    private sealed class MemoryStorage : IPrivateImageStorage
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> files = new();

        public async Task<string> SaveAsync(Stream input, string contentType, CancellationToken ct)
        {
            using var bytes = new MemoryStream();
            await input.CopyToAsync(bytes, ct);
            var key = Guid.NewGuid().ToString("N") + ".png";
            files[key] = bytes.ToArray();
            return key;
        }

        public Stream? Open(string key) => files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null;
        public void TryDelete(string key) => files.TryRemove(key, out _);
    }
}
