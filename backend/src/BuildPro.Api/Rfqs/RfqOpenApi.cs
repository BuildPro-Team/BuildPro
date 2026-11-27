using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Rfqs;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class RfqApiAttribute : Attribute;

internal sealed class RfqResponseMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RfqApiAttribute>() is not null)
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

internal sealed class RfqOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
            action.ControllerTypeInfo.AsType() != typeof(RfqsController)) return Task.CompletedTask;

        var write = context.Description.HttpMethod is "POST" or "PUT";
        var conditional = action.ActionName is nameof(RfqsController.Replace) or nameof(RfqsController.Issue) or nameof(RfqsController.Cancel);
        var tag = write || action.ActionName == nameof(RfqsController.BuyerDetail);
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
                Description = "One quoted strong ETag from this RFQ.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }

        if (operation.RequestBody is OpenApiRequestBody body)
            body.Description = "Complete draft with a deadline carrying a UTC offset and quantities as exact decimal strings.";

        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse details) continue;
            details.Headers ??= new Dictionary<string, IOpenApiHeader>();
            details.Headers["Cache-Control"] = Header("no-store");
            if (tag && response.Key is "200" or "201")
                details.Headers["ETag"] = Header("Strong aggregate revision.");
            if (response.Key == "201") details.Headers["Location"] = Header("URI of the created draft.");
        }
        return Task.CompletedTask;
    }

    private static OpenApiHeader Header(string description) =>
        new() { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
