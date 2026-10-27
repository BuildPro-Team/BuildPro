using BuildPro.Api.Authentication;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BuildPro.Api.Materials;

internal sealed class MaterialCatalogOpenApiDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[MaterialCatalogOpenApi.WebCookie] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Cookie,
            Name = AuthenticationHttp.Cookie,
            Description = "Opaque Web session cookie. Unsafe cookie-authenticated requests also require the CSRF token."
        };
        document.Components.SecuritySchemes[MaterialCatalogOpenApi.MobileBearer] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "Opaque session token",
            Description = "Opaque Mobile session token supplied in the Authorization header."
        };
        document.Components.SecuritySchemes[MaterialCatalogOpenApi.CsrfToken] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = "X-CSRF-TOKEN",
            Description = "Required with WebCookie on unsafe requests. Obtain it from GET /api/v1/auth/csrf; the antiforgery cookie is paired automatically."
        };

        return Task.CompletedTask;
    }
}

internal sealed class MaterialCatalogOpenApiOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<MaterialCatalogApiAttribute>().Any())
        {
            return Task.CompletedTask;
        }

        var webRequirement = new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.WebCookie, context.Document)] = []
        };
        var method = context.Description.HttpMethod ?? string.Empty;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method)
            && !HttpMethods.IsOptions(method) && !HttpMethods.IsTrace(method))
        {
            webRequirement[new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.CsrfToken, context.Document)] = [];
        }

        operation.Security =
        [
            webRequirement,
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(MaterialCatalogOpenApi.MobileBearer, context.Document)] = []
            }
        ];

        if (HttpMethods.IsPatch(method))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "If-Match",
                In = ParameterLocation.Header,
                Required = true,
                Description = "Exactly one strong ETag returned by the corresponding detail GET.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }

        if ((HttpMethods.IsGet(method) && context.Description.RelativePath?.Contains("{", StringComparison.Ordinal) == true)
            || HttpMethods.IsPost(method) || HttpMethods.IsPatch(method))
        {
            var success = HttpMethods.IsPost(method) ? "201" : "200";
            if (operation.Responses?.TryGetValue(success, out var response) == true
                && response is OpenApiResponse concreteResponse)
            {
                concreteResponse.Headers ??= new Dictionary<string, IOpenApiHeader>();
                concreteResponse.Headers["ETag"] = new OpenApiHeader
                {
                    Description = "Strong resource revision required by subsequent PATCH requests.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                };
            }
        }

        return Task.CompletedTask;
    }
}

internal static class MaterialCatalogOpenApi
{
    public const string WebCookie = "WebCookie";
    public const string MobileBearer = "MobileBearer";
    public const string CsrfToken = "CsrfToken";
}
