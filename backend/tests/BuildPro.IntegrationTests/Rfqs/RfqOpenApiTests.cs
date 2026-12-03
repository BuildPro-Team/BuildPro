using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;

namespace BuildPro.IntegrationTests.Rfqs;

[Collection("PostgreSQL")]
public sealed class RfqOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Rfq_contract_describes_distinct_projections_and_conditional_cookie_and_bearer_operations()
    {
        using var factory = new ProjectApiFactory(new AuthenticationHarness(fixture), environment: "Development");
        using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths").EnumerateObject().Where(path =>
            path.Name.Contains("/rfqs", StringComparison.Ordinal) && !path.Name.EndsWith("/quotations", StringComparison.Ordinal)
            && !path.Name.EndsWith("/quotation-comparison", StringComparison.Ordinal)
            && !path.Name.EndsWith("/purchase-orders", StringComparison.Ordinal) ||
            path.Name.EndsWith("/rfq-source-items", StringComparison.Ordinal)).ToArray();

        Assert.Equal(9, paths.Sum(path => path.Value.EnumerateObject().Count()));
        foreach (var path in paths)
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                var write = method.Name is "put" or "post";
                var requirements = method.Value.GetProperty("security").EnumerateArray().ToArray();
                Assert.Equal(write, Assert.Single(requirements, x => x.TryGetProperty("WebCookie", out _))
                    .TryGetProperty("CsrfToken", out _));
                Assert.Single(requirements, x => x.TryGetProperty("MobileBearer", out _));
                if (write && path.Name.StartsWith("/api/v1/rfqs/", StringComparison.Ordinal))
                {
                    var condition = Assert.Single(method.Value.GetProperty("parameters").EnumerateArray(),
                        parameter => parameter.GetProperty("name").GetString() == "If-Match");
                    Assert.True(condition.GetProperty("required").GetBoolean());
                    Assert.True(method.Value.GetProperty("responses").TryGetProperty("412", out _));
                }
            }
        }

        var schemas = document.GetProperty("components").GetProperty("schemas");
        var supplier = schemas.GetProperty("RfqSupplierDetail").GetProperty("properties").EnumerateObject()
            .Select(x => x.Name).Order(StringComparer.Ordinal);
        Assert.Equal(["currencyCode", "items", "rfqId", "status", "submissionDeadline", "title"], supplier);
    }
}
