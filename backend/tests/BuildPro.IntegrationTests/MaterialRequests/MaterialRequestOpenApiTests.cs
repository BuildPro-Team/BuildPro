using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;

namespace BuildPro.IntegrationTests.MaterialRequests;

[Collection("PostgreSQL")]
public sealed class MaterialRequestOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly string[] Conditional = ["/api/v1/material-requests/{requestId}:patch", "/api/v1/material-requests/{requestId}/items:post",
        "/api/v1/material-request-items/{itemId}:patch", "/api/v1/material-request-items/{itemId}:delete", "/api/v1/material-requests/{requestId}/submit:post"];

    [Fact]
    public async Task Openapi_documents_every_material_request_operation_with_security_conditions_schemas_and_errors()
    {
        var h = new AuthenticationHarness(fixture);
        using var factory = new MaterialRequestApiFactory(h, "Development");
        using var client = factory.Client();
        var doc = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var expected = new Dictionary<string, string[]>
        {
            ["/api/v1/projects/{projectId}/material-requests:get"] = ["200", "400", "401", "403", "404", "503"],
            ["/api/v1/projects/{projectId}/material-requests:post"] = ["201", "400", "401", "403", "404", "409", "413", "415", "422", "503"],
            ["/api/v1/material-requests/{requestId}:get"] = ["200", "400", "401", "403", "404", "503"],
            ["/api/v1/material-requests/{requestId}:patch"] = ["200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/material-requests/{requestId}/items:post"] = ["201", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/material-request-items/{itemId}:patch"] = ["200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/material-request-items/{itemId}:delete"] = ["200", "400", "401", "403", "404", "409", "412", "428", "503"],
            ["/api/v1/material-requests/{requestId}/approve:post"] = ["200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/material-requests/{requestId}/reject:post"] = ["200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/material-requests/{requestId}/request-modification:post"] = ["200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503"],
            ["/api/v1/material-requests/{requestId}/decisions:get"] = ["200", "400", "401", "403", "404", "503"],
            ["/api/v1/material-requests/{requestId}/submit:post"] = ["200", "400", "401", "403", "404", "409", "412", "422", "428", "503"]
        };
        var operations = doc.GetProperty("paths").EnumerateObject()
            .Where(x => x.Name.Contains("/material-request", StringComparison.Ordinal))
            .SelectMany(p => p.Value.EnumerateObject().Where(o => o.Name != "parameters").Select(o => (Key: p.Name + ":" + o.Name, Path: p.Name, Method: o.Name, Value: o.Value)))
            .ToArray();
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), operations.Select(x => x.Key).Order(StringComparer.Ordinal));

        foreach (var op in operations)
        {
            var responses = op.Value.GetProperty("responses");
            Assert.Equal(expected[op.Key], responses.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
            var write = op.Method is not "get";

            // Authentication: cookie (+CSRF on writes) OR bearer; never anonymous.
            var requirements = op.Value.GetProperty("security").EnumerateArray().ToArray();
            Assert.Equal(2, requirements.Length);
            var web = Assert.Single(requirements, x => x.TryGetProperty("WebCookie", out _));
            Assert.Equal(write, web.TryGetProperty("CsrfToken", out _));
            Assert.Single(Assert.Single(requirements, x => x.TryGetProperty("MobileBearer", out _)).EnumerateObject());
            var description = op.Value.GetProperty("description").GetString()!;
            Assert.Contains("no-store", description);
            Assert.Contains("RESOURCE_NOT_FOUND", description);
            if (write) Assert.Contains("Error precedence: 401 -> policy 403 -> concealed 404", description);

            // Route identifiers are typed.
            var parameters = op.Value.TryGetProperty("parameters", out var p) ? p.EnumerateArray().ToArray() : [];
            foreach (var id in new[] { "projectId", "requestId", "itemId" }.Where(x => op.Path.Contains("{" + x + "}", StringComparison.Ordinal)))
            {
                var route = Assert.Single(parameters, x => x.GetProperty("name").GetString() == id);
                Assert.Equal("path", route.GetProperty("in").GetString());
                Assert.Equal("uuid", route.GetProperty("schema").GetProperty("format").GetString());
            }

            // Conditional requests: exactly the post-create mutations require If-Match.
            var condition = parameters.Where(x => x.GetProperty("name").GetString() == "If-Match").ToArray();
            if (Conditional.Contains(op.Key) || op.Key.EndsWith("/approve:post") || op.Key.EndsWith("/reject:post") || op.Key.EndsWith("/request-modification:post"))
            {
                var header = Assert.Single(condition);
                Assert.Equal("header", header.GetProperty("in").GetString());
                Assert.True(header.GetProperty("required").GetBoolean());
                Assert.Contains("428", header.GetProperty("description").GetString());
            }
            else Assert.Empty(condition);

            foreach (var response in responses.EnumerateObject())
            {
                var headers = response.Value.GetProperty("headers");
                Assert.True(headers.TryGetProperty("Cache-Control", out _));
                var success = response.Name is "200" or "201";
                var list = op.Key == "/api/v1/projects/{projectId}/material-requests:get" || op.Path.EndsWith("/decisions", StringComparison.Ordinal);
                Assert.Equal(success && !list, headers.TryGetProperty("ETag", out _));
                Assert.Equal(response.Name == "201", headers.TryGetProperty("Location", out _));
            }

            var bodied = op.Method is "patch" || op.Method == "post" && !op.Path.EndsWith("/submit", StringComparison.Ordinal);
            Assert.Equal(bodied, op.Value.TryGetProperty("requestBody", out var body));
            if (bodied)
            {
                Assert.True(body.GetProperty("required").GetBoolean());
                // Exactly what the body filter accepts: application/json and structured +json types, never text/json.
                var decision = op.Path.EndsWith("/approve") || op.Path.EndsWith("/reject") || op.Path.EndsWith("/request-modification");
                string[] mediaTypes = decision ? ["application/json"] : ["application/*+json", "application/json"];
                Assert.Equal(mediaTypes, body.GetProperty("content").EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
            }
        }

        // Pagination and filtering on the list.
        var listParameters = doc.GetProperty("paths").GetProperty("/api/v1/projects/{projectId}/material-requests").GetProperty("get").GetProperty("parameters").EnumerateArray().ToArray();
        Assert.Equal(["page", "pageSize", "projectId", "status"], listParameters.Select(x => x.GetProperty("name").GetString()!).Order(StringComparer.Ordinal));
        var size = listParameters.Single(x => x.GetProperty("name").GetString() == "pageSize").GetProperty("schema");
        Assert.Equal(1, size.GetProperty("minimum").GetInt32()); Assert.Equal(100, size.GetProperty("maximum").GetInt32()); Assert.Equal(25, size.GetProperty("default").GetInt32());
        Assert.Equal(1, listParameters.Single(x => x.GetProperty("name").GetString() == "page").GetProperty("schema").GetProperty("minimum").GetInt32());
        Assert.Equal(["APPROVED", "DRAFT", "MODIFICATION_REQUESTED", "PENDING_APPROVAL", "REJECTED"],
            listParameters.Single(x => x.GetProperty("name").GetString() == "status").GetProperty("schema").GetProperty("enum").EnumerateArray().Select(x => x.GetString()!).Order(StringComparer.Ordinal));

        // Request schemas: closed, exact names, required fields and grammars.
        var schemas = doc.GetProperty("components").GetProperty("schemas");
        void Request(string name, string[] fields, string[] required)
        {
            var schema = schemas.GetProperty(name);
            Fields(schema, fields);
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            var actual = schema.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];
            Assert.Equal(required.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        }
        Request("CreateMaterialRequestRequest", ["requiredDate", "taskId"], []);
        Request("UpdateMaterialRequestRequest", ["requiredDate", "taskId"], []);
        Request("AddMaterialRequestItemRequest", ["materialId", "requestedQuantity", "specification"], ["materialId", "requestedQuantity"]);
        Request("ChangeMaterialRequestItemRequest", ["requestedQuantity", "specification"], []);
        Assert.Equal(1, schemas.GetProperty("ChangeMaterialRequestItemRequest").GetProperty("minProperties").GetInt32());
        foreach (var name in new[] { "AddMaterialRequestItemRequest", "ChangeMaterialRequestItemRequest" })
        {
            var quantity = schemas.GetProperty(name).GetProperty("properties").GetProperty("requestedQuantity");
            Assert.Equal("string", quantity.GetProperty("type").GetString());
            Assert.Equal(@"^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$", quantity.GetProperty("pattern").GetString());
            Assert.Equal(2000, schemas.GetProperty(name).GetProperty("properties").GetProperty("specification").GetProperty("maxLength").GetInt32());
        }
        Assert.Equal("date", schemas.GetProperty("UpdateMaterialRequestRequest").GetProperty("properties").GetProperty("requiredDate").GetProperty("format").GetString());

        // Response schemas.
        Fields(schemas.GetProperty("MaterialRequestResponse"), "materialRequestId", "projectId", "requestedByUserId", "requestedByName", "status", "requiredDate", "createdAt", "items", "taskId");
        Fields(schemas.GetProperty("MaterialRequestItemResponse"), "materialRequestItemId", "materialId", "materialName", "requestedQuantity", "unit", "specification");
        Fields(schemas.GetProperty("MaterialRequestSummaryResponse"), "materialRequestId", "projectId", "requestedByUserId", "requestedByName", "status", "requiredDate", "createdAt", "itemCount", "taskId");
        Fields(schemas.GetProperty("MaterialRequestPageResponse"), "data", "page");
        Fields(schemas.GetProperty("MaterialRequestPageMetadata"), "number", "size", "totalItems", "totalPages");
        foreach (var name in new[] { "MaterialRequestResponse", "MaterialRequestSummaryResponse" })
            Assert.Equal(5, schemas.GetProperty(name).GetProperty("properties").GetProperty("status").GetProperty("enum").GetArrayLength());
        Assert.Equal("string", schemas.GetProperty("MaterialRequestItemResponse").GetProperty("properties").GetProperty("requestedQuantity").GetProperty("type").GetString());
    }

    private static void Fields(JsonElement schema, params string[] fields) =>
        Assert.Equal(fields.Order(StringComparer.Ordinal), schema.GetProperty("properties").EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
}
