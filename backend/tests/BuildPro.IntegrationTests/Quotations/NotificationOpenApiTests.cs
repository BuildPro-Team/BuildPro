using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;

namespace BuildPro.IntegrationTests.Quotations;

[Collection("PostgreSQL")]
public sealed class NotificationOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Inbox_openapi_exposes_only_four_recipient_operations_with_session_security()
    {
        using var factory = new ProjectApiFactory(new AuthenticationHarness(fixture), "Development");
        using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths").EnumerateObject()
            .Where(x => x.Name.StartsWith("/api/v1/notifications", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, paths.Length);
        var operations = paths.SelectMany(x => x.Value.EnumerateObject()).ToArray();
        Assert.Equal(4, operations.Length);
        Assert.Equal("post", Assert.Single(paths, x => x.Name.EndsWith("/mark-read", StringComparison.Ordinal))
            .Value.EnumerateObject().Single().Name);
        Assert.Equal(3, operations.Count(op => op.Name == "get"));
        foreach (var operation in operations)
        {
            var security = operation.Value.GetProperty("security").EnumerateArray().ToArray();
            Assert.Single(security, item => item.TryGetProperty("MobileBearer", out _));
            var cookie = Assert.Single(security, item => item.TryGetProperty("WebCookie", out _));
            Assert.Equal(operation.Name == "post", cookie.TryGetProperty("CsrfToken", out _));
            foreach (var response in operation.Value.GetProperty("responses").EnumerateObject())
                Assert.True(response.Value.GetProperty("headers").TryGetProperty("Cache-Control", out _));
        }
    }
}
