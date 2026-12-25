using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildPro.Api.Authentication;
using BuildPro.Api.Controllers;
using BuildPro.Application.Authentication;
using BuildPro.Application.Images;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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
        using var application = WithImageFixture(authentication);
        using var ownerClient = Client(application);
        using var outsider = Client(application);
        var path = $"/api/v1/images/avatars/{owner.Id:D}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await ownerClient.GetAsync(path + "/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ownerClient.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(ownerClient, path, HttpMethod.Put, "\"none\"")).StatusCode);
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
        Assert.True(SessionSecret.TryDigest(mobile.Secret, out var digest));
        await harness.Store.RevokeAsync(digest, SessionTransport.MobileBearer, default);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ownerClient.GetAsync(path + "/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(ownerClient, path, HttpMethod.Put, "\"none\"")).StatusCode);
    }

    [PostgresFact]
    public async Task Project_images_enforce_tenant_ownership_and_shared_material_images_enforce_role()
    {
        var harness = new AuthenticationHarness(fixture);
        var manager = await harness.SeedAsync(email: "image-manager@example.test", roleCode: RoleCodes.Manager);
        await harness.SeedAsync(email: "image-buyer@example.test");
        Guid projectId;
        Guid materialId;
        await using (var db = harness.Factory.CreateDbContext())
        {
            var creator = await db.Users.Include(user => user.Roles).ThenInclude(role => role.Role).SingleAsync(user => user.Id == manager.Id);
            var tenant = await db.Organizations.SingleAsync(org => org.Id == creator.OrganizationId);
            var project = Project.Create(tenant, creator, "Image fixture Project", TimeProvider.System);
            var category = MaterialCategory.Create("Image fixture category");
            var material = Material.Create(category.Id, "Image fixture material", "unit", null);
            db.AddRange(project, category, material);
            await db.SaveChangesAsync();
            projectId = project.Id;
            materialId = material.Id;
        }

        using var authentication = new AuthenticationApiFactory(harness);
        using var application = WithImageFixture(authentication);
        using var managerClient = Client(application);
        using var buyerClient = Client(application);
        managerClient.DefaultRequestHeaders.Authorization = new("Bearer", (await harness.LoginAsync("image-manager@example.test")).Secret);
        buyerClient.DefaultRequestHeaders.Authorization = new("Bearer", (await harness.LoginAsync("image-buyer@example.test")).Secret);
        var projectPath = $"/api/v1/images/projects/{projectId:D}";
        var materialPath = $"/api/v1/images/materials/{materialId:D}";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(managerClient, projectPath, HttpMethod.Put, "\"none\"")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyerClient.GetAsync(projectPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(buyerClient, projectPath, HttpMethod.Put, "\"none\"")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(managerClient, materialPath, HttpMethod.Put, "\"none\"")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(buyerClient, materialPath, HttpMethod.Put, "\"none\"")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync(materialPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await managerClient.GetAsync($"/api/v1/images/projects/{Guid.NewGuid():D}/status")).StatusCode);

        using var malformed = new HttpRequestMessage(HttpMethod.Put, materialPath)
        {
            Content = new StringContent("synthetic invalid media", System.Text.Encoding.UTF8, "image/gif")
        };
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await buyerClient.SendAsync(malformed)).StatusCode);
        using var noRevision = new HttpRequestMessage(HttpMethod.Put, materialPath)
        {
            Content = new ByteArrayContent(RecordImageTests.Picture(SKEncodedImageFormat.Png))
            {
                Headers = { ContentType = new MediaTypeHeaderValue("image/png") }
            }
        };
        Assert.Equal((HttpStatusCode)428, (await buyerClient.SendAsync(noRevision)).StatusCode);
    }

    private static WebApplicationFactory<Program> WithImageFixture(AuthenticationApiFactory authentication) =>
        authentication.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddControllers().ConfigureApplicationPartManager(parts =>
                parts.FeatureProviders.Remove(parts.FeatureProviders.OfType<RecordImagePublicationGate>().Single()));
            services.RemoveAll<IPrivateImageStorage>();
            services.AddSingleton<IPrivateImageStorage>(_ => new MemoryStorage());
        }));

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

public sealed class RecordImagePublicationTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Testing")]
    public void Published_host_does_not_register_private_image_routes(string environment)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var application = factory.WithWebHostBuilder(builder => builder.UseEnvironment(environment)
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ImageStorage:RootPath"] = Path.GetTempPath() })));
        using var client = application.CreateClient();
        Assert.DoesNotContain(application.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>(),
            endpoint => endpoint.RoutePattern.RawText?.Contains("api/v1/images", StringComparison.OrdinalIgnoreCase) == true);
    }
}
