using System.Text.Json.Nodes;
using BuildPro.Api.Materials;
using BuildPro.Domain.MaterialRequests;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.MaterialRequests;

internal sealed class MaterialRequestOpenApiOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<MaterialRequestApiAttribute>().Any()) return Task.CompletedTask;
        var method = context.Description.HttpMethod!;
        var path = context.Description.RelativePath!;
        var write = method is "POST" or "PATCH" or "DELETE";
        var decision = context.Description.ActionDescriptor.EndpointMetadata.OfType<MaterialRequestWriteAttribute>()
            .Any(x => x.Scope == MaterialRequestWriteScope.Decision);
        var history = path.EndsWith("/decisions", StringComparison.Ordinal);
        var create = method == "POST" && path.EndsWith("/material-requests", StringComparison.Ordinal);
        var web = new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = [] };
        if (write) web[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [web, new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = [] }];
        var scope = decision
            ? "Active Manager of the owning active construction organization, different from the originating requester. An ACTIVE Project and PENDING_APPROVAL request are required. "
            : history
                ? "Active Manager of the owning active construction organization or the active Site Engineer originator with current Project membership. "
                : write
                    ? "Originating, currently eligible Site Engineer who is a current member of the active Project; only DRAFT and MODIFICATION_REQUESTED are editable. "
                    : "Active Manager of the owning active construction organization, or current Project-member Site Engineer/Procurement Officer. ";
        var precedence = write
            ? "Error precedence: 401 -> policy 403 -> concealed 404 / resource 403 -> 428/400 If-Match -> 400/413/415 body -> 422 field -> 412 stale -> 409 state/duplicate -> 422 empty -> 503. "
            : "";
        operation.Description = scope + precedence
            + "Concealed resources return RESOURCE_NOT_FOUND (404); forbidden context returns ACCESS_DENIED (403). All responses use no-store. "
            + "HTTPS cookie+CSRF OR opaque bearer; no automatic business-write retry. Sanitized ProblemDetails with code, requestId and optional field errors.";
        if (write && !create)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "If-Match",
                In = ParameterLocation.Header,
                Required = true,
                Description = "Exactly one quoted strong mr-v1 aggregate request ETag (from detail/create/any mutation). Line mutations use the parent request ETag. "
                    + "Missing=428 MATERIAL_REQUEST_PRECONDITION_REQUIRED; malformed=400; stale=412 MATERIAL_REQUEST_VERSION_CONFLICT.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        foreach (var parameter in operation.Parameters ?? [])
        {
            if (parameter.Schema is not OpenApiSchema schema) continue;
            switch (parameter.Name)
            {
                case "page": schema.Minimum = "1"; parameter.Description = "Default 1."; break;
                case "pageSize": schema.Minimum = "1"; schema.Maximum = "100"; parameter.Description = "Default 25; maximum 100."; break;
                case "status": schema.Enum = MaterialRequestStatusCodes.All.Select(x => (JsonNode)JsonValue.Create(x)!).ToList(); break;
            }
        }
        if (operation.RequestBody is OpenApiRequestBody body)
        {
            body.Required = true;
            body.Description = decision
                ? "A UTF-8 JSON object of at most 16 KiB, with one optional comments string or null. A nonblank reason is required for rejection and modification requests."
                : "Exactly the documented camelCase fields (string or null), no duplicates/unknowns; at most 16 KiB UTF-8 JSON. "
                + "requestedQuantity is an exact decimal string: positive, at most 15 integer and 3 fractional digits, no exponent or rounding. "
                + "Unit is server-derived from the Catalog Material. An optional taskId must belong to the same Project.";
            if (body.Content is not null)
                foreach (var media in body.Content.Keys.Where(x => !x.Equals("application/json", StringComparison.Ordinal) && (decision || !x.EndsWith("+json", StringComparison.Ordinal))).ToArray())
                    body.Content.Remove(media);
        }
        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse concrete) continue;
            concrete.Headers ??= new Dictionary<string, IOpenApiHeader>();
            concrete.Headers["Cache-Control"] = new OpenApiHeader { Description = "no-store", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
            if (response.Key is "200" or "201" && !history && !(method == "GET" && path.EndsWith("/material-requests", StringComparison.Ordinal)))
                concrete.Headers["ETag"] = new OpenApiHeader { Description = "Strong mr-v1 aggregate Material Request ETag.", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
            if (response.Key == "201") concrete.Headers["Location"] = new OpenApiHeader { Description = "URI of the created request or line.", Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
        }
        return Task.CompletedTask;
    }
}

/// <summary>Request bodies: exact allow-listed string fields, required names and the documented grammars.</summary>
internal sealed class MaterialRequestOpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    private static readonly Dictionary<Type, string[]> Required = new()
    {
        [typeof(CreateMaterialRequestRequest)] = [],
        [typeof(UpdateMaterialRequestRequest)] = [],
        [typeof(AddMaterialRequestItemRequest)] = ["materialId", "requestedQuantity"],
        [typeof(ChangeMaterialRequestItemRequest)] = [],
        [typeof(MaterialRequestDecisionRequest)] = []
    };

    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        if (Required.TryGetValue(type, out var required))
        {
            schema.Required = new HashSet<string>(required);
            schema.AdditionalPropertiesAllowed = false;
            if (type == typeof(ChangeMaterialRequestItemRequest) || type == typeof(UpdateMaterialRequestRequest)) schema.MinProperties = 1;
            foreach (var (name, property) in schema.Properties ?? new Dictionary<string, IOpenApiSchema>())
            {
                if (property is not OpenApiSchema value) continue;
                value.Type = JsonSchemaType.String | JsonSchemaType.Null;
                switch (name)
                {
                    case "requestedQuantity":
                        value.Type = JsonSchemaType.String;   // null is a 422 when present
                        value.Pattern = @"^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$";
                        value.Description = "Exact decimal string, > 0, at most 15 integer and 3 fractional digits; never rounded.";
                        break;
                    case "requiredDate": value.Format = "date"; value.Pattern = @"^\d{4}-\d{2}-\d{2}$"; value.Description = "YYYY-MM-DD; null clears. Past dates are valid."; break;
                    case "materialId": value.Type = JsonSchemaType.String; value.Format = "uuid"; break;
                    case "comments":
                    case "specification": value.MaxLength = 2000; value.Description = "Boundary-trimmed; empty becomes null; NUL rejected; at most 2000 Unicode scalars."; break;
                    case "taskId": value.Format = "uuid"; value.Description = "Optional same-Project Task UUID. Only editable before first submission."; break;
                }
            }
        }
        if ((type == typeof(MaterialRequestResponse) || type == typeof(MaterialRequestSummaryResponse)) && schema.Properties?["status"] is OpenApiSchema status)
            status.Enum = MaterialRequestStatusCodes.All.Select(x => (JsonNode)JsonValue.Create(x)!).ToList();
        if (type == typeof(MaterialRequestDecisionResponse) && schema.Properties?["decision"] is OpenApiSchema outcome)
            outcome.Enum = new[] { MaterialRequestStatusCodes.Approved, MaterialRequestStatusCodes.Rejected, MaterialRequestStatusCodes.ModificationRequested }
                .Select(x => (JsonNode)JsonValue.Create(x)!).ToList();
        return Task.CompletedTask;
    }
}
