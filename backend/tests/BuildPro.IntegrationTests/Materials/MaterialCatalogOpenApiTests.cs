using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BuildPro.IntegrationTests.Materials;

public sealed class MaterialCatalogOpenApiTests
{
    [Fact]
    public async Task Patch_contract_documents_preconditions_etags_and_security_alternatives()
    {
        using var factory = new OpenApiFactory();
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths");

        AssertPatch(paths.GetProperty("/api/v1/material-categories/{categoryId}").GetProperty("patch"));
        AssertPatch(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("patch"));
        Assert.True(paths.GetProperty("/api/v1/material-categories/{categoryId}").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("headers").TryGetProperty("ETag", out _));
        Assert.True(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("headers").TryGetProperty("ETag", out _));
    }

    private static void AssertPatch(JsonElement operation)
    {
        var parameter = Assert.Single(operation.GetProperty("parameters").EnumerateArray(),
            item => item.GetProperty("name").GetString() == "If-Match");
        Assert.True(parameter.GetProperty("required").GetBoolean());
        var responses = operation.GetProperty("responses");
        foreach (var status in new[] { "200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503" })
            Assert.True(responses.TryGetProperty(status, out _), $"Missing response {status}.");
        Assert.True(responses.GetProperty("200").GetProperty("headers").TryGetProperty("ETag", out _));

        var alternatives = operation.GetProperty("security").EnumerateArray().ToArray();
        var web = Assert.Single(alternatives, item => item.TryGetProperty("WebCookie", out _));
        Assert.True(web.TryGetProperty("CsrfToken", out _));
        var mobile = Assert.Single(alternatives, item => item.TryGetProperty("MobileBearer", out _));
        Assert.Single(mobile.EnumerateObject());
    }

    private sealed class OpenApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");
    }
}
