using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;

namespace BuildPro.IntegrationTests.Quotations;

[Collection("PostgreSQL")]
public sealed class QuotationOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task OpenApi_documents_seven_quotation_operations_and_conditional_auth()
    {
        using var factory = new ProjectApiFactory(new AuthenticationHarness(fixture), environment: "Development");
        using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths").EnumerateObject()
            .Where(path => path.Name.Contains("/quotations", StringComparison.Ordinal)).ToArray();
        Assert.Equal(7, paths.Sum(path => path.Value.EnumerateObject().Count()));

        foreach (var path in paths)
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                var write = operation.Name is "post" or "put";
                var security = operation.Value.GetProperty("security").EnumerateArray().ToArray();
                Assert.Equal(write, Assert.Single(security, row => row.TryGetProperty("WebCookie", out _))
                    .TryGetProperty("CsrfToken", out _));
                Assert.Single(security, row => row.TryGetProperty("MobileBearer", out _));
                if (operation.Name == "put" || path.Name.EndsWith("/submit", StringComparison.Ordinal))
                {
                    var header = Assert.Single(operation.Value.GetProperty("parameters").EnumerateArray(),
                        row => row.GetProperty("name").GetString() == "If-Match");
                    Assert.True(header.GetProperty("required").GetBoolean());
                }
            }
        }
    }
}
