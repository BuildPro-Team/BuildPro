using BuildPro.Application.Materials;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BuildPro.Api.Materials;

[AttributeUsage(AttributeTargets.Method)]
public sealed class MaterialCatalogBodyLimitAttribute(int maximumBytes) : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!request.HasJsonContentType())
        {
            context.Result = UnsupportedMediaType(context.HttpContext);
            return;
        }

        if (request.ContentLength is > 0 && request.ContentLength > maximumBytes)
        {
            context.Result = TooLarge(context.HttpContext);
            return;
        }

        request.EnableBuffering(bufferThreshold: maximumBytes, bufferLimit: maximumBytes + 1L);
        var buffer = new byte[4096];
        var total = 0;
        try
        {
            int read;
            while ((read = await request.Body.ReadAsync(buffer, context.HttpContext.RequestAborted)) != 0)
            {
                total += read;
                if (total > maximumBytes)
                {
                    context.Result = TooLarge(context.HttpContext);
                    return;
                }
            }
        }
        catch (IOException)
        {
            context.Result = TooLarge(context.HttpContext);
            return;
        }
        finally
        {
            request.Body.Position = 0;
        }

        await next();
    }

    private static ObjectResult TooLarge(HttpContext context) => new(new ProblemDetails
    {
        Status = StatusCodes.Status413PayloadTooLarge,
        Title = "The request body is too large.",
        Extensions =
        {
            ["code"] = "CATALOG_REQUEST_TOO_LARGE",
            ["requestId"] = context.TraceIdentifier
        }
    })
    {
        StatusCode = StatusCodes.Status413PayloadTooLarge,
        ContentTypes = { "application/problem+json" }
    };

    private static ObjectResult UnsupportedMediaType(HttpContext context) => new(new ProblemDetails
    {
        Status = StatusCodes.Status415UnsupportedMediaType,
        Title = "The request content type is not supported.",
        Extensions =
        {
            ["code"] = MaterialCatalogErrorCodes.UnsupportedMediaType,
            ["requestId"] = context.TraceIdentifier
        }
    })
    {
        StatusCode = StatusCodes.Status415UnsupportedMediaType,
        ContentTypes = { "application/problem+json" }
    };
}
