using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;

namespace BuildPro.IntegrationTests.Projects;

[Collection("PostgreSQL")]
public sealed class ProjectOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Openapi_has_exactly_nine_operations_and_documents_dtos_security_headers_queries_and_errors()
    {
        var h = new AuthenticationHarness(fixture);
        using var factory = new ProjectApiFactory(h, environment: "Development");
        using var client = factory.Client();
        var doc = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        // These project-scoped routes belong to other modules.
        var featureRoutes = new HashSet<string>(StringComparer.Ordinal)
        {
            "/api/v1/projects/{projectId}/material-requests",
            "/api/v1/projects/{projectId}/rfqs",
            "/api/v1/projects/{projectId}/rfq-source-items",
            "/api/v1/projects/{projectId}/tasks"
        };
        var paths = doc.GetProperty("paths").EnumerateObject().Where(x => x.Name.StartsWith("/api/v1/projects", StringComparison.Ordinal)
            && !featureRoutes.Contains(x.Name)).ToArray();
        Assert.Equal(6, paths.Length);
        var expected = new Dictionary<string, string[]>
        {
            ["/api/v1/projects:get"] = ["200", "400", "401", "403", "503"],
            ["/api/v1/projects:post"] = ["201", "400", "401", "403", "413", "415", "422", "503"],
            ["/api/v1/projects/{projectId}:get"] = ["200", "400", "401", "403", "404", "503"],
            ["/api/v1/projects/{projectId}:patch"] = ["200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/projects/{projectId}/complete:post"] = ["200", "400", "401", "403", "404", "409", "413", "415", "422", "503"],
            ["/api/v1/projects/{projectId}/members:get"] = ["200", "400", "401", "403", "404", "503"],
            ["/api/v1/projects/{projectId}/members:post"] = ["201", "400", "401", "403", "404", "409", "413", "415", "422", "503"],
            ["/api/v1/projects/{projectId}/eligible-members:get"] = ["200", "400", "401", "403", "404", "503"],
            ["/api/v1/projects/{projectId}/members/{userId}:delete"] = ["204", "400", "401", "403", "404", "409", "412", "428", "503"]
        };
        var operations = paths.SelectMany(p => p.Value.EnumerateObject().Select(o => (Path: p.Name, Method: o.Name, Value: o.Value))).ToArray();
        Assert.Equal(9, operations.Length);
        foreach (var op in operations)
        {
            Assert.Equal(expected[op.Path + ":" + op.Method], op.Value.GetProperty("responses").EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
            var requirements = op.Value.GetProperty("security").EnumerateArray().ToArray(); Assert.Equal(2, requirements.Length);
            var web = Assert.Single(requirements, x => x.TryGetProperty("WebCookie", out _));
            Assert.Equal(op.Method is not "get", web.TryGetProperty("CsrfToken", out _));
            Assert.Single(Assert.Single(requirements, x => x.TryGetProperty("MobileBearer", out _)).EnumerateObject());
            Assert.Contains("no-store", op.Value.GetProperty("description").GetString());
            if (op.Method is "patch" or "delete")
            {
                var condition = Assert.Single(op.Value.GetProperty("parameters").EnumerateArray(), x => x.GetProperty("name").GetString() == "If-Match");
                Assert.True(condition.GetProperty("required").GetBoolean()); Assert.Equal("header", condition.GetProperty("in").GetString());
            }
            foreach (var response in op.Value.GetProperty("responses").EnumerateObject())
                Assert.True(response.Value.GetProperty("headers").TryGetProperty("Cache-Control", out _));
            if (op.Method is "post" or "patch" || op.Method == "get" && op.Path.EndsWith("{projectId}", StringComparison.Ordinal))
            {
                var success = op.Method == "post" && !op.Path.EndsWith("/complete", StringComparison.Ordinal) ? "201" : "200";
                Assert.True(op.Value.GetProperty("responses").GetProperty(success).GetProperty("headers").TryGetProperty("ETag", out _));
            }
            if (op.Method is "post" or "patch")
            {
                var body = op.Value.GetProperty("requestBody"); Assert.True(body.GetProperty("required").GetBoolean());
                Assert.True(body.GetProperty("content").TryGetProperty("application/json", out _));
                Assert.False(body.GetProperty("content").TryGetProperty("text/json", out _));
            }
        }
        var completion = doc.GetProperty("paths").GetProperty("/api/v1/projects/{projectId}/complete").GetProperty("post");
        Assert.Contains("PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS (409)", completion.GetProperty("description").GetString());
        var schemes = doc.GetProperty("components").GetProperty("securitySchemes");
        Assert.Equal("cookie", schemes.GetProperty("WebCookie").GetProperty("in").GetString());
        Assert.Equal("__Host-buildpro-session", schemes.GetProperty("WebCookie").GetProperty("name").GetString());
        Assert.Equal("bearer", schemes.GetProperty("MobileBearer").GetProperty("scheme").GetString());
        Assert.Equal("X-CSRF-TOKEN", schemes.GetProperty("CsrfToken").GetProperty("name").GetString());
        var schemas = doc.GetProperty("components").GetProperty("schemas");
        Fields(schemas.GetProperty("ProjectResponse"), "projectId", "organizationId", "name", "status", "createdAt");
        Fields(schemas.GetProperty("ProjectMemberResponse"), "projectId", "userId", "joinedAt", "fullName", "buyerRoles", "etag");
        Fields(schemas.GetProperty("EligibleProjectUserResponse"), "userId", "fullName", "buyerRoles");
        foreach (var pair in new[] { ("ProjectNameRequest", "name"), ("CompleteProjectRequest", "expectedProjectRevision"), ("AddProjectMemberRequest", "userId") })
        {
            var schema = schemas.GetProperty(pair.Item1); Fields(schema, pair.Item2);
            Assert.Contains(schema.GetProperty("required").EnumerateArray(), x => x.GetString() == pair.Item2);
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        }
        var list = doc.GetProperty("paths").GetProperty("/api/v1/projects").GetProperty("get");
        Assert.Equal(new[] { "direction", "page", "pageSize", "search", "sort", "status" }, list.GetProperty("parameters").EnumerateArray().Select(x => x.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        var size = list.GetProperty("parameters").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "pageSize").GetProperty("schema");
        Assert.Equal(1, size.GetProperty("minimum").GetInt32()); Assert.Equal(100, size.GetProperty("maximum").GetInt32()); Assert.Equal(25, size.GetProperty("default").GetInt32());
    }

    private static void Fields(JsonElement schema, params string[] fields) =>
        Assert.Equal(fields.Order(StringComparer.Ordinal), schema.GetProperty("properties").EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
}
