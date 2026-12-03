using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Messaging;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class MessagingApiAttribute : Attribute;

internal sealed class MessagingOpenApi : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action ||
            action.ControllerTypeInfo.AsType() != typeof(ConversationsController)) return Task.CompletedTask;

        var cookie = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = []
        };
        if (context.Description.HttpMethod == "POST")
            cookie[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        operation.Security = [cookie, new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = []
        }];
        foreach (var response in operation.Responses ?? [])
        {
            if (response.Value is not OpenApiResponse value) continue;
            value.Headers ??= new Dictionary<string, IOpenApiHeader>();
            value.Headers["Cache-Control"] = Header("no-store");
            if (response.Key == "201") value.Headers["Location"] = Header("URI of the conversation.");
        }
        return Task.CompletedTask;
    }

    private static OpenApiHeader Header(string description) =>
        new() { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
