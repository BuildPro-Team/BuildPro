using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BuildPro.Api.Projects;

[AttributeUsage(AttributeTargets.Method)]
public sealed class ProjectBodyAttribute(string field) : Attribute, IAsyncResourceFilter
{
    public const int MaximumBytes = 16 * 1024;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !request.HasJsonContentType()
            || mediaType.Charset.HasValue && !Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(mediaType.Charset).Value!.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
        { context.Result = ProjectHttp.Problem(context.HttpContext, 415, "PROJECT_UNSUPPORTED_MEDIA_TYPE"); return; }
        if (request.ContentLength > MaximumBytes)
        { context.Result = ProjectHttp.Problem(context.HttpContext, 413, "PROJECT_PAYLOAD_TOO_LARGE"); return; }

        var bytes = new byte[MaximumBytes + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var read = await request.Body.ReadAsync(bytes.AsMemory(length), context.HttpContext.RequestAborted);
            if (read == 0) break;
            length += read;
        }
        if (length > MaximumBytes)
        { context.Result = ProjectHttp.Problem(context.HttpContext, 413, "PROJECT_PAYLOAD_TOO_LARGE"); return; }
        try
        {
            using var document = JsonDocument.Parse(bytes.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 4 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
            var seen = false;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name != field || seen || property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) throw new JsonException();
                seen = true;
            }
        }
        catch (JsonException)
        { context.Result = ProjectHttp.Problem(context.HttpContext, 400, "PROJECT_INVALID_REQUEST"); return; }
        request.Body = new MemoryStream(bytes, 0, length, writable: false);
        await next();
    }
}
