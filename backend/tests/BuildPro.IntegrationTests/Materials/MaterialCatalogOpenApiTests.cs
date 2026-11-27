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
        AssertStringHeader(paths.GetProperty("/api/v1/material-categories/{categoryId}").GetProperty("get")
            .GetProperty("responses").GetProperty("200"), "ETag");
        AssertStringHeader(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("get")
            .GetProperty("responses").GetProperty("200"), "ETag");
        AssertStringHeader(paths.GetProperty("/api/v1/material-categories").GetProperty("post")
            .GetProperty("responses").GetProperty("201"), "ETag");
        AssertStringHeader(paths.GetProperty("/api/v1/materials").GetProperty("post")
            .GetProperty("responses").GetProperty("201"), "ETag");

        var catalogOperations = paths.EnumerateObject()
            .Where(path => path.Name.StartsWith("/api/v1/materials", StringComparison.Ordinal)
                || path.Name.StartsWith("/api/v1/material-categories", StringComparison.Ordinal))
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => operation.Name is "get" or "post" or "patch" or "delete")
            .ToArray();
        Assert.Equal(8, catalogOperations.Length);
        Assert.DoesNotContain(catalogOperations, operation => operation.Name == "delete");
    }

    private static void AssertPatch(JsonElement operation)
    {
        var parameter = Assert.Single(operation.GetProperty("parameters").EnumerateArray(),
            item => item.GetProperty("name").GetString() == "If-Match");
        Assert.True(parameter.GetProperty("required").GetBoolean());
        Assert.Equal("header", parameter.GetProperty("in").GetString());
        Assert.Equal("string", parameter.GetProperty("schema").GetProperty("type").GetString());
        var responses = operation.GetProperty("responses");
        foreach (var status in new[] { "200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503" })
            Assert.True(responses.TryGetProperty(status, out _), $"Missing response {status}.");
        AssertStringHeader(responses.GetProperty("200"), "ETag");

        var alternatives = operation.GetProperty("security").EnumerateArray().ToArray();
        var web = Assert.Single(alternatives, item => item.TryGetProperty("WebCookie", out _));
        Assert.True(web.TryGetProperty("CsrfToken", out _));
        var mobile = Assert.Single(alternatives, item => item.TryGetProperty("MobileBearer", out _));
        Assert.Single(mobile.EnumerateObject());
    }

    private static void AssertStringHeader(JsonElement response, string name)
    {
        var header = response.GetProperty("headers").GetProperty(name);
        Assert.Equal("string", header.GetProperty("schema").GetProperty("type").GetString());
    }

    private sealed class OpenApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");
    }
}
