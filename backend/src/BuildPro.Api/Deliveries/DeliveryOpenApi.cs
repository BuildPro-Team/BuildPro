using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Deliveries;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class DeliveryApiAttribute : Attribute;

internal sealed class DeliveryOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
            action.ControllerTypeInfo.AsType() != typeof(DeliveriesController)) return Task.CompletedTask;

        var write = context.Description.HttpMethod is "POST" or "PUT";
        var versioned = action.ActionName is not (nameof(DeliveriesController.BuyerList) or nameof(DeliveriesController.SupplierList));
        var cookie = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = []
        };
        if (write) cookie[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [cookie, new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = []
        }];

        if (write)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "If-Match",
                In = ParameterLocation.Header,
                Required = true,
                Description = "One strong ETag from the current shipment or supplier PO fulfillment view.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse value) continue;
            value.Headers ??= new Dictionary<string, IOpenApiHeader>();
            value.Headers["Cache-Control"] = Header("no-store");
            if (versioned && response.Key is "200" or "201") value.Headers["ETag"] = Header("Strong delivery revision.");
            if (response.Key == "201") value.Headers["Location"] = Header("URI of the supplier shipment.");
        }
        return Task.CompletedTask;
    }

    private static OpenApiHeader Header(string description) =>
        new() { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
