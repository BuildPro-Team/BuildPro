using System.Text.Json.Nodes;
using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Suppliers;

internal sealed class SupplierOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
            action.ControllerTypeInfo.AsType() != typeof(SuppliersController)) return Task.CompletedTask;

        var method = context.Description.HttpMethod;
        var path = context.Description.RelativePath!;
        var owner = path.StartsWith("api/v1/suppliers/me", StringComparison.Ordinal);
        var write = method is "POST" or "PATCH";
        var lifecycle = action.ActionName is nameof(SuppliersController.Activate) or nameof(SuppliersController.Deactivate);
        var tagResponse = owner && (write || action.ActionName is nameof(SuppliersController.OwnProfile) or nameof(SuppliersController.OwnListing));
        var cookie = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = []
        };
        if (write) cookie[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [cookie, new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = []
        }];
        operation.Description = owner
            ? "Requires a current Supplier role in the owning active Supplier Organization."
            : "Requires a current Procurement Officer role in an active Construction Company. Returns only visible active Supplier catalog data.";
        operation.Description += " All responses use no-store. Interactive foreground request. Errors contain a stable code and requestId.";

        if (write)
        {
            var schema = BodySchema(action.ActionName);
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Description = "UTF-8 JSON object, maximum 16 KiB. Duplicate and unknown fields are rejected.",
                Content = new Dictionary<string, OpenApiMediaType> { ["application/json"] = new() { Schema = schema } }
            };
        }
        if (method == "PATCH")
            AddParameter(operation, "If-Match", ParameterLocation.Header, Text(),
                "Exactly one quoted strong ETag from the same resource.", required: true);
        if (lifecycle)
            operation.Description += " Send the unquoted parent revision as expectedSupplierRevision. Do not send If-Match.";

        if (action.ActionName is nameof(SuppliersController.Directory) or nameof(SuppliersController.OwnListings)
            or nameof(SuppliersController.BuyerListings))
        {
            AddParameter(operation, "search", ParameterLocation.Query, Text(200), "Literal case-insensitive search.");
            AddParameter(operation, "page", ParameterLocation.Query, BoundedInteger(1, 10000), "Page number. Default 1.");
            AddParameter(operation, "pageSize", ParameterLocation.Query, BoundedInteger(25, 100), "Page size. Default 25.");
            AddParameter(operation, "materialId", ParameterLocation.Query, Uuid(), "Filter by Material.");
            AddParameter(operation, "materialCategoryId", ParameterLocation.Query, Uuid(), "Filter by Material category.");
            AddParameter(operation, "availabilityStatus", ParameterLocation.Query, Availability(filter: true),
                "UNSPECIFIED selects null availability.");
        }
        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse details) continue;
            details.Headers ??= new Dictionary<string, IOpenApiHeader>();
            details.Headers["Cache-Control"] = Header("no-store");
            if (tagResponse && response.Key is "200" or "201")
                details.Headers["ETag"] = Header("Strong quoted revision for this resource.");
            if (response.Key == "201") details.Headers["Location"] = Header("URI of the created resource.");
            if (lifecycle && response.Key == "200") details.Headers["Content-Location"] = Header("URI of the Supplier profile.");
        }
        return Task.CompletedTask;
    }

    private static OpenApiSchema BodySchema(string action)
    {
        var schema = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalPropertiesAllowed = false,
            Properties = new Dictionary<string, IOpenApiSchema>()
        };
        if (action is nameof(SuppliersController.CreateProfile) or nameof(SuppliersController.RenameProfile))
        {
            schema.Properties["companyName"] = Text(200);
            schema.Required = new HashSet<string> { "companyName" };
        }
        else if (action is nameof(SuppliersController.Activate) or nameof(SuppliersController.Deactivate))
        {
            schema.Properties["expectedSupplierRevision"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String, Pattern = "^sc-v1\\.[A-Za-z0-9_-]{43}$"
            };
            schema.Required = new HashSet<string> { "expectedSupplierRevision" };
        }
        else
        {
            schema.Properties["supplierProductCode"] = Text(64, nullable: true);
            schema.Properties["availabilityStatus"] = Availability(filter: false);
            schema.Properties["productDescription"] = Text(2000, nullable: true);
            if (action == nameof(SuppliersController.CreateListing))
            {
                schema.Properties["materialId"] = Uuid();
                schema.Required = new HashSet<string> { "materialId" };
            }
            else schema.MinProperties = 1;
        }
        return schema;
    }

    private static OpenApiSchema Text(int? maxLength = null, bool nullable = false) => new()
    {
        Type = nullable ? JsonSchemaType.String | JsonSchemaType.Null : JsonSchemaType.String,
        MaxLength = maxLength
    };

    private static OpenApiSchema Uuid() => new() { Type = JsonSchemaType.String, Format = "uuid" };

    private static OpenApiSchema Availability(bool filter) => new()
    {
        Type = filter ? JsonSchemaType.String : JsonSchemaType.String | JsonSchemaType.Null,
        Enum = [JsonValue.Create("AVAILABLE")!, JsonValue.Create("UNAVAILABLE")!, filter ? JsonValue.Create("UNSPECIFIED")! : null!]
    };

    private static OpenApiSchema BoundedInteger(int defaultValue, int maximum) => new()
    {
        Type = JsonSchemaType.Integer, Minimum = "1",
        Maximum = maximum.ToString(System.Globalization.CultureInfo.InvariantCulture), Default = JsonValue.Create(defaultValue)
    };

    private static void AddParameter(OpenApiOperation operation, string name, ParameterLocation location,
        OpenApiSchema schema, string description, bool required = false)
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = name, In = location, Required = required, Schema = schema, Description = description
        });
    }

    private static OpenApiHeader Header(string description) => new() { Description = description, Schema = Text() };
}
