using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BuildPro.IntegrationTests;

public sealed class HealthEndpointTests : IClassFixture<BuildProApiFactory>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(BuildProApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task General_health_endpoint_starts_without_database_configuration()
    {
        var response = await _client.GetAsync("/api/v1/health");
        var body = await response.Content.ReadFromJsonAsync<HealthPayload>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal("healthy", body.Status);
        Assert.Equal("BuildPro.Api", body.Service);
        Assert.Equal("v1", body.ApiVersion);
    }

    private sealed record HealthPayload(
        string Status,
        string Service,
        string ApiVersion,
        DateTimeOffset TimestampUtc);
}

public sealed class BuildProApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
    }
}
