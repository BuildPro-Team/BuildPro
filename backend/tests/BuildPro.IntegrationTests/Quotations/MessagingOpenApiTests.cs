using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;

namespace BuildPro.IntegrationTests.Quotations;

[Collection("PostgreSQL")]
public sealed class MessagingOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Messaging_contract_advertises_bounded_reads_and_cookie_or_bearer_writes()
    {
        using var factory = new ProjectApiFactory(new AuthenticationHarness(fixture), environment: "Development");
        using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var operations = document.GetProperty("paths").EnumerateObject()
            .Where(x => x.Name.StartsWith("/api/v1/conversation", StringComparison.Ordinal)).SelectMany(x => x.Value.EnumerateObject()).ToArray();
        Assert.Equal(5, operations.Length);
        Assert.Equal(2, operations.Count(x => x.Name == "post"));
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
