using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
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

public enum MaterialRequestWriteScope { Project, Request, Item, Decision }

/// <summary>
/// Write precedence (contract §11): runs after authentication, CSRF and the role policy (401 / 400 CSRF /
/// policy 403) and before the query guard, the body filter and model binding, in this order:
/// concealed 404 / resource 403 (via the store's own access rule) -> 428/400 If-Match. A caller
/// outside the resource's scope therefore learns nothing from its headers or body. The command
/// re-establishes access under locks, so this probe never grants anything by itself.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MaterialRequestWriteAttribute(MaterialRequestWriteScope scope) : Attribute, IAsyncResourceFilter, IOrderedFilter
{
    public const string RevisionKey = "BuildPro.MaterialRequests.Revision";

    /// <summary>Runs before the controller-level query guard and the action-level body filter (both order 0).</summary>
    public int Order => -1;
    internal MaterialRequestWriteScope Scope => scope;

    /// <summary>False only for create, which has no prior representation to match.</summary>
    public bool Conditional { get; init; } = true;

    public static string Revision(HttpContext context) => (string)context.Items[RevisionKey]!;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        var name = scope switch { MaterialRequestWriteScope.Project => "projectId", MaterialRequestWriteScope.Request or MaterialRequestWriteScope.Decision => "requestId", _ => "itemId" };
        // An identifier that cannot name any resource is indistinguishable from an inaccessible one.
        if (!Guid.TryParse(context.RouteData.Values[name] as string, out var id))
        { context.Result = MaterialRequestHttp.Problem(http, 404, MaterialRequestCodes.NotFound); return; }
        var target = scope switch
        {
            MaterialRequestWriteScope.Project => new Application.MaterialRequests.MaterialRequestWriteTarget(id, null, null),
            MaterialRequestWriteScope.Request => new(null, id, null),
            MaterialRequestWriteScope.Decision => new(null, id, null, ManagerDecision: true),
            _ => new(null, null, id)
        };
        var service = http.RequestServices.GetRequiredService<Application.MaterialRequests.MaterialRequestService>();
        var denied = await service.AuthorizeWriteAsync(MaterialRequestHttp.Actor(http.User), target, http.RequestAborted);
        if (denied is not null) { context.Result = MaterialRequestHttp.Error(http, denied); return; }
        if (Conditional)
        {
            var condition = MaterialRequestHttp.IfMatch(http.Request);
            if (condition.Error is not null) { context.Result = condition.Error; return; }
            http.Items[RevisionKey] = condition.Revision;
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
public class MaterialRequestBodyAttribute(params string[] allowed) : Attribute, IAsyncResourceFilter
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    public const int MaximumBytes = 16 * 1024;
    public const string PresentKey = "BuildPro.MaterialRequests.PresentFields";

    public string[] Required { get; init; } = [];
    public bool RequireAny { get; init; }
    protected virtual bool RequireApplicationJson => false;

    protected virtual ObjectResult Failure(HttpContext context, int status, string code) =>
        MaterialRequestHttp.Problem(context, status, code);

    public static IReadOnlySet<string> Present(HttpContext context) =>
        context.Items[PresentKey] as IReadOnlySet<string> ?? new HashSet<string>();

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !request.HasJsonContentType()
            || RequireApplicationJson && (!mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                || mediaType.Parameters.Count(p => p.Name.Equals("charset", StringComparison.OrdinalIgnoreCase)) > 1)
            || mediaType.Charset.HasValue && !Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(mediaType.Charset).Value!.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
        { context.Result = Failure(context.HttpContext, 415, MaterialRequestCodes.UnsupportedMediaType); return; }
        if (request.ContentLength > MaximumBytes)
        { context.Result = Failure(context.HttpContext, 413, MaterialRequestCodes.PayloadTooLarge); return; }

        var bytes = new byte[MaximumBytes + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var read = await request.Body.ReadAsync(bytes.AsMemory(length), context.HttpContext.RequestAborted);
            if (read == 0) break;
            length += read;
        }
        if (length > MaximumBytes)
        { context.Result = Failure(context.HttpContext, 413, MaterialRequestCodes.PayloadTooLarge); return; }
        var present = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            _ = StrictUtf8.GetCharCount(bytes, 0, length);
            using var document = JsonDocument.Parse(bytes.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 4 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!allowed.Contains(property.Name, StringComparer.Ordinal) || !present.Add(property.Name)
                    || property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) throw new JsonException();
                // Force decoding so malformed escaped Unicode cannot reach model binding.
                if (property.Value.ValueKind == JsonValueKind.String) _ = property.Value.GetString();
            }
            if (Required.Any(x => !present.Contains(x)) || RequireAny && present.Count == 0) throw new JsonException();
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException or InvalidOperationException)
        { context.Result = Failure(context.HttpContext, 400, MaterialRequestCodes.InvalidRequest); return; }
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
