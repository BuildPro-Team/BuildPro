using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BuildPro.Api.MaterialRequests;

/// <summary>Marker plus query guard: unknown or repeated query keys are rejected (400).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class MaterialRequestApiAttribute : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var allowed = context.ActionDescriptor.Parameters.Where(x => x.BindingInfo?.BindingSource?.Id == "Query")
            .Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
        if (context.HttpContext.Request.Query.Any(x => !allowed.Contains(x.Key) || x.Value.Count != 1))
        {
            context.Result = MaterialRequestHttp.Problem(context.HttpContext, 400, MaterialRequestCodes.InvalidRequest);
            return;
        }
        await next();
    }
}

/// <summary>
/// Strict JSON body: utf-8 JSON object of at most 16 KiB, only the allow-listed camelCase names,
/// no duplicates, values string-or-null. The set of names actually present is recorded so PATCH
/// can distinguish "omitted" from "explicit null".
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MaterialRequestBodyAttribute(params string[] allowed) : Attribute, IAsyncResourceFilter
{
    public const int MaximumBytes = 16 * 1024;
    public const string PresentKey = "BuildPro.MaterialRequests.PresentFields";

    public string[] Required { get; init; } = [];
    public bool RequireAny { get; init; }

    public static IReadOnlySet<string> Present(HttpContext context) =>
        context.Items[PresentKey] as IReadOnlySet<string> ?? new HashSet<string>();

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !request.HasJsonContentType()
            || mediaType.Charset.HasValue && !Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(mediaType.Charset).Value!.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
        { context.Result = MaterialRequestHttp.Problem(context.HttpContext, 415, MaterialRequestCodes.UnsupportedMediaType); return; }
        if (request.ContentLength > MaximumBytes)
        { context.Result = MaterialRequestHttp.Problem(context.HttpContext, 413, MaterialRequestCodes.PayloadTooLarge); return; }

        var bytes = new byte[MaximumBytes + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var read = await request.Body.ReadAsync(bytes.AsMemory(length), context.HttpContext.RequestAborted);
            if (read == 0) break;
            length += read;
        }
        if (length > MaximumBytes)
        { context.Result = MaterialRequestHttp.Problem(context.HttpContext, 413, MaterialRequestCodes.PayloadTooLarge); return; }
        var present = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(bytes.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 4 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!allowed.Contains(property.Name, StringComparer.Ordinal) || !present.Add(property.Name)
                    || property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) throw new JsonException();
            }
            if (Required.Any(x => !present.Contains(x)) || RequireAny && present.Count == 0) throw new JsonException();
        }
        catch (JsonException)
        { context.Result = MaterialRequestHttp.Problem(context.HttpContext, 400, MaterialRequestCodes.InvalidRequest); return; }
        context.HttpContext.Items[PresentKey] = present;
        request.Body = new MemoryStream(bytes, 0, length, writable: false);
        await next();
    }
}

// Run before auth/CSRF so even early challenge/forbid responses are never cached. The nested
// /api/v1/projects/{id}/material-requests routes are already covered by ProjectResponseMiddleware.
public sealed class MaterialRequestResponseMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api/v1/material-requests")
            || context.Request.Path.StartsWithSegments("/api/v1/material-request-items"))
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.OnStarting(() => { context.Response.Headers.CacheControl = "no-store"; return Task.CompletedTask; });
        }
        return next(context);
    }
}
