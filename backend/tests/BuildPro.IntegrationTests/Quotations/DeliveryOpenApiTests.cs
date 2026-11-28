using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;

namespace BuildPro.IntegrationTests.Quotations;

[Collection("PostgreSQL")]
public sealed class DeliveryOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Delivery_contract_covers_scoped_reads_and_five_conditional_commands()
    {
        using var factory = new ProjectApiFactory(new AuthenticationHarness(fixture), environment: "Development");
        using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var operations = document.GetProperty("paths").EnumerateObject()
            .Where(path => path.Name.Contains("/deliveries", StringComparison.Ordinal)).SelectMany(x => x.Value.EnumerateObject()).ToArray();

        Assert.Equal(11, operations.Length);
        Assert.Equal(5, operations.Count(operation => operation.Name is "post" or "put"));
        foreach (var operation in operations)
        {
            var write = operation.Name is "post" or "put";
            var modes = operation.Value.GetProperty("security").EnumerateArray().ToArray();
            Assert.Single(modes, mode => mode.TryGetProperty("MobileBearer", out _));
            Assert.Equal(write, Assert.Single(modes, mode => mode.TryGetProperty("WebCookie", out _)).TryGetProperty("CsrfToken", out _));
            if (!write) continue;
            Assert.True(Assert.Single(operation.Value.GetProperty("parameters").EnumerateArray(),
                x => x.GetProperty("name").GetString() == "If-Match").GetProperty("required").GetBoolean());
            Assert.True(operation.Value.GetProperty("responses").TryGetProperty("412", out _));
            Assert.True(operation.Value.GetProperty("responses").TryGetProperty("428", out _));
        }
    }
}
