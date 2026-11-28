using BuildPro.Api.Controllers;
using BuildPro.Api.Deliveries;
using BuildPro.Api.Messaging;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Quotations;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class QuotationApiAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class PurchaseOrderApiAttribute : Attribute;

internal sealed class QuotationResponseMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var metadata = context.GetEndpoint()?.Metadata;
        if (metadata?.GetMetadata<QuotationApiAttribute>() is not null || metadata?.GetMetadata<PurchaseOrderApiAttribute>() is not null ||
            metadata?.GetMetadata<DeliveryApiAttribute>() is not null || metadata?.GetMetadata<MessagingApiAttribute>() is not null)
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
        }
        return next(context);
    }
}

internal sealed class QuotationOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action) return Task.CompletedTask;
        var controller = action.ControllerTypeInfo.AsType();
        var purchaseOrder = controller == typeof(PurchaseOrdersController);
        if (!purchaseOrder && controller != typeof(QuotationsController)) return Task.CompletedTask;

        var write = context.Description.HttpMethod is "POST" or "PUT";
        var conditional = purchaseOrder ? write
            : action.ActionName is nameof(QuotationsController.Replace) or nameof(QuotationsController.Submit);
        var tag = purchaseOrder ? action.ActionName == nameof(PurchaseOrdersController.Compare)
            : write || action.ActionName == nameof(QuotationsController.SupplierDetail);
        var cookie = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = []
        };
        if (write) cookie[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [cookie, new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = []
        }];
        if (conditional)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "If-Match", In = ParameterLocation.Header, Required = true,
                Description = purchaseOrder ? "One strong ETag from the same RFQ comparison." : "One strong ETag from the same quotation.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        if (operation.RequestBody is OpenApiRequestBody body)
            body.Description = purchaseOrder ? "One submitted quotation and exact decimal-string quantities for the selected lines."
                : "Complete draft terms with an RFQ-matching currency and exact, non-exponential decimal strings.";

        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse details) continue;
            details.Headers ??= new Dictionary<string, IOpenApiHeader>();
            details.Headers["Cache-Control"] = Header("no-store");
            if (tag && response.Key is "200" or "201") details.Headers["ETag"] = Header(purchaseOrder ? "Strong RFQ comparison revision." : "Strong quotation revision.");
            if (response.Key == "201") details.Headers["Location"] = Header(purchaseOrder ? "URI of the issued order." : "URI of the created quotation.");
        }
        return Task.CompletedTask;
    }

    private static OpenApiHeader Header(string description) =>
        new() { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
