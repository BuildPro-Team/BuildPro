using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Dashboards;

internal sealed class DashboardOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
            action.ControllerTypeInfo.AsType() != typeof(DashboardController)) return Task.CompletedTask;

        operation.Summary = "Read the current authorized dashboard";
        operation.Description = "Select MANAGER, PROCUREMENT_OFFICER, SITE_ENGINEER or SUPPLIER. "
            + "Counts and a preview are scoped to the current user, organization and selected role.";
        var role = operation.Parameters?.Single(p => p.Name == "role");
        if (role is OpenApiParameter parameter) parameter.Required = true;
        operation.Security =
        [
            new() { [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = [] },
            new() { [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = [] }
        ];
        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse value) continue;
            value.Headers ??= new Dictionary<string, IOpenApiHeader>();
            value.Headers["Cache-Control"] = new OpenApiHeader
            {
                Description = "no-store", Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            };
        }
        return Task.CompletedTask;
    }
}
