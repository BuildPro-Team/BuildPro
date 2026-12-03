using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Tasks;

internal sealed class TaskOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
            action.ControllerTypeInfo.AsType() != typeof(TasksController)) return Task.CompletedTask;

        var cookie = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = []
        };
        if (context.Description.HttpMethod != "GET")
            cookie[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [cookie, new()
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = []
        }];

        if (operation.Responses?.ContainsKey("428") == true)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "If-Match", In = ParameterLocation.Header, Required = true,
                Description = "One exact quoted strong Task or requirement ETag.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }

        foreach (var (status, entry) in operation.Responses ?? [])
        {
            if (entry is not OpenApiResponse response) continue;
            response.Headers ??= new Dictionary<string, IOpenApiHeader>();
            response.Headers["Cache-Control"] = StringHeader("no-store");
            if (status is "200" or "201" && action.ActionName is not ("List" or "Requirements"))
                response.Headers["ETag"] = StringHeader("Current strong resource ETag.");
        }
        return Task.CompletedTask;
    }

    private static OpenApiHeader StringHeader(string description) =>
        new() { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
