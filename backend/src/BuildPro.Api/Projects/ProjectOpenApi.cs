using System.Text.Json.Nodes;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Projects;

internal sealed class ProjectOpenApiOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<ProjectApiAttribute>().Any()) return Task.CompletedTask;
        var method = context.Description.HttpMethod!;
        var path = context.Description.RelativePath!;
        var write = method is "POST" or "PATCH" or "DELETE";
        var complete = path.EndsWith("/complete", StringComparison.Ordinal);
        var member = path.Contains("/members", StringComparison.Ordinal);
        var web = new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = [] };
        if (write) web[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [web, new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = [] }];
        operation.Description = (write || member || path.EndsWith("/eligible-members", StringComparison.Ordinal)
            ? "Active Manager of the owning active construction organization; membership is not required. "
            : "Active Manager of the owning construction organization, or current same-organization Engineer/Procurement member. ")
            + "Current server state is authoritative. Concealed resources return RESOURCE_NOT_FOUND (404); forbidden context returns ACCESS_DENIED (403). "
            + "All responses use no-store. Foreground SessionActivity; never poll as keepalive. HTTPS cookie+CSRF OR opaque bearer; no automatic business-write retry. "
            + "Errors are sanitized ProblemDetails with code, requestId and optional safe field errors. Storage failures return PROJECT_UNAVAILABLE or AUTH_UNAVAILABLE (503).";
        if (complete) operation.Description += " Body expectedProjectRevision is the unquoted Project token; stale parent revision returns PROJECT_VERSION_CONFLICT (409). "
            + "An active Project with unfinished Tasks returns PROJECT_HAS_UNFINISHED_TASKS (409). After Tasks are complete, an issued order item with remaining demand returns "
            + "PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS (409). Fulfillment is based on confirmed accepted receiving quantities.";
        if (path.EndsWith("/members", StringComparison.Ordinal) && method == "GET")
            operation.Description += " Each member.etag is the full quoted strong ETag for DELETE If-Match; inactive associations are retained.";
        if (path.EndsWith("/eligible-members", StringComparison.Ordinal))
            operation.Description += " Only active same-org buyer-role users, excluding existing members; no email/status/credential fields or cross-tenant enumeration.";
        if (method is "PATCH" or "DELETE")
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "If-Match",
                In = ParameterLocation.Header,
                Required = true,
                Description = "Exactly one quoted strong " + (member ? "pm-v1 member ETag from roster/add" : "p-v1 Project ETag from detail/create/rename")
                    + "; no weak/wildcard/list values. Missing=428 PROJECT_PRECONDITION_REQUIRED; malformed=400 PROJECT_INVALID_REQUEST; stale=412 PROJECT_VERSION_CONFLICT.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        foreach (var parameter in operation.Parameters ?? [])
        {
            if (parameter.Schema is not OpenApiSchema schema) continue;
            switch (parameter.Name)
            {
                case "page": schema.Minimum = "1"; parameter.Description = "Default 1; bounded Int32 offset."; break;
                case "pageSize": schema.Minimum = "1"; schema.Maximum = "100"; parameter.Description = "Default 25; maximum 100."; break;
                case "search": schema.MaxLength = 200; parameter.Description = "Literal case-insensitive substring; specified Unicode boundary trim; at most 200 scalars; no NUL or malformed Unicode. Scope before counts/pages."; break;
                case "sort": schema.Enum = [JsonValue.Create(member || path.EndsWith("/eligible-members", StringComparison.Ordinal) ? "fullName" : "name")!]; parameter.Description = "Name/fullName then UUID tie-breaker."; break;
                case "direction": schema.Enum = [JsonValue.Create("asc")!, JsonValue.Create("desc")!]; break;
                case "status": schema.Enum = [JsonValue.Create("ACTIVE")!, JsonValue.Create("COMPLETED")!]; break;
            }
        }
        if (operation.RequestBody is OpenApiRequestBody body)
        {
            body.Required = true;
            body.Description = "Exactly the documented camelCase fields, no duplicates/unknowns; maximum 16 KiB UTF8 JSON. Invalid shape=400, domain fields=422, oversized=413, unsupported media=415.";
            // The body filter accepts JSON only, not the default MVC text/json input format.
            if (body.Content is not null)
                foreach (var media in body.Content.Keys.Where(x => !x.Equals("application/json", StringComparison.Ordinal) && !x.EndsWith("+json", StringComparison.Ordinal)).ToArray()) body.Content.Remove(media);
        }
        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse concrete) continue;
            concrete.Headers ??= new Dictionary<string, IOpenApiHeader>();
            concrete.Headers["Cache-Control"] = new OpenApiHeader { Description = "no-store", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
            if (response.Key is "200" or "201" && (method is "POST" or "PATCH" || method == "GET" && path.EndsWith("{projectId}", StringComparison.Ordinal)))
                concrete.Headers["ETag"] = new OpenApiHeader { Description = member ? "Strong member ETag, also present as the quoted response etag field." : "Strong Project ETag.", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
            if (response.Key == "201") concrete.Headers["Location"] = new OpenApiHeader { Description = "URI of the created Project/member.", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
        }
        return Task.CompletedTask;
    }
}

internal sealed class ProjectOpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var field = context.JsonTypeInfo.Type == typeof(ProjectNameRequest) ? "name"
            : context.JsonTypeInfo.Type == typeof(CompleteProjectRequest) ? "expectedProjectRevision"
            : context.JsonTypeInfo.Type == typeof(AddProjectMemberRequest) ? "userId" : null;
        if (field is not null)
        {
            schema.Required = new HashSet<string> { field };
            schema.AdditionalPropertiesAllowed = false;
            if (schema.Properties?.TryGetValue(field, out var property) == true && property is OpenApiSchema value)
            {
                value.Type = JsonSchemaType.String;
                if (field == "name") { value.MinLength = 1; value.MaxLength = 200; value.Description = "Unicode scalars after exact boundary trim; preserve composition/case, reject NUL/control/malformed Unicode. Duplicate names allowed."; }
            }
        }
        if (context.JsonTypeInfo.Type == typeof(ProjectResponse) && schema.Properties?["status"] is OpenApiSchema status)
            status.Enum = [JsonValue.Create("ACTIVE")!, JsonValue.Create("COMPLETED")!];
        return Task.CompletedTask;
    }
}
