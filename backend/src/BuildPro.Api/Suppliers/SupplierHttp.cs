using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BuildPro.Application.Suppliers;
using BuildPro.Domain.Suppliers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace BuildPro.Api.Suppliers;

internal static class SupplierHttp
{
    private const int BodyLimit = 16 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly HashSet<string> ListParameters = new(StringComparer.Ordinal)
    {
        "search", "page", "pageSize", "materialId", "materialCategoryId", "availabilityStatus"
    };

    public static SupplierActor Actor(ClaimsPrincipal principal) => new(
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(principal.FindFirstValue("organization_id"), out var organization) ? organization : null);

    public static void SetETag(HttpResponse response, string revision) => response.Headers.ETag = $"\"{revision}\"";

    public static ObjectResult Problem(HttpContext context, SupplierError error)
    {
        var (status, code) = error.Kind switch
        {
            SupplierFailure.Denied => (403, "ACCESS_DENIED"),
            SupplierFailure.Missing => (404, "RESOURCE_NOT_FOUND"),
            SupplierFailure.InvalidRequest => (400, "SUPPLIER_INVALID_REQUEST"),
            SupplierFailure.Inactive => (409, "SUPPLIER_INACTIVE"),
            SupplierFailure.MissingPrecondition => (428, "SUPPLIER_PRECONDITION_REQUIRED"),
            SupplierFailure.StalePatch => (412, "SUPPLIER_VERSION_CONFLICT"),
            SupplierFailure.StaleLifecycle => (409, "SUPPLIER_VERSION_CONFLICT"),
            SupplierFailure.Validation => (422, "SUPPLIER_VALIDATION_FAILED"),
            SupplierFailure.ProfileExists => (409, "SUPPLIER_PROFILE_EXISTS"),
            SupplierFailure.MaterialExists => (409, "SUPPLIER_MATERIAL_EXISTS"),
            SupplierFailure.SkuExists => (409, "SUPPLIER_SKU_EXISTS"),
            SupplierFailure.Unavailable => (503, "SUPPLIER_UNAVAILABLE"),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        };
        return Problem(context, status, code, error.Field);
    }

    public static ObjectResult Problem(HttpContext context, int status, string code, string? field = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status switch
            {
                403 => "Access is denied.",
                404 => "The requested resource was not found.",
                409 => "The request conflicts with the current Supplier Catalog state.",
                412 => "The resource has changed.",
                413 => "The request body is too large.",
                415 => "The request content type is not supported.",
                422 => "Supplier Catalog validation failed.",
                428 => "A current resource precondition is required.",
                503 => "Supplier Catalog storage is temporarily unavailable.",
                _ => "The request is invalid."
            },
            Extensions = { ["code"] = code, ["requestId"] = context.TraceIdentifier }
        };
        if (field is not null)
            problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = ["The supplied value is invalid."] };
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }

    public static SupplierCondition PatchCondition(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("If-Match", out var values))
            return new(null, new(SupplierFailure.MissingPrecondition));
        if (values.Count == 1 && values[0] is { Length: 51 } value && value[0] == '"' && value[^1] == '"')
        {
            var revision = value[1..^1];
            if (SupplierRevision.IsWellFormed(revision)) return new(revision, null);
        }
        return new(null, new(SupplierFailure.InvalidRequest, "If-Match"));
    }

    public static SupplierCondition LifecycleCondition(HttpRequest request, JsonElement body)
    {
        if (request.Headers.ContainsKey("If-Match")) return new(null, new(SupplierFailure.InvalidRequest, "If-Match"));
        const string field = "expectedSupplierRevision";
        if (body.TryGetProperty(field, out var element) && element.ValueKind == JsonValueKind.String)
        {
            try
            {
                var revision = element.GetString();
                if (SupplierRevision.IsWellFormed(revision)) return new(revision, null);
            }
            catch (InvalidOperationException)
            {
                // The revision field is validated as a business precondition after resource scope.
            }
        }
        return new(null, new(SupplierFailure.Validation, field));
    }

    public static async Task<JsonDocument> ReadBodyAsync(HttpRequest request, string[] allowed, bool requireField,
        CancellationToken ct)
    {
        if (request.ContentLength > BodyLimit) throw TooLarge();
        var buffer = new byte[BodyLimit + 1];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await request.Body.ReadAsync(buffer.AsMemory(length), ct);
            if (read == 0) break;
            length += read;
        }
        if (length > BodyLimit) throw TooLarge();

        if (!IsJsonContentType(request.ContentType))
            throw new SupplierRequestException(415, "SUPPLIER_UNSUPPORTED_MEDIA_TYPE");

        try
        {
            StrictUtf8.GetCharCount(buffer, 0, length);
            var body = JsonDocument.Parse(buffer.AsMemory(0, length));
            try
            {
                var fields = new HashSet<string>(StringComparer.Ordinal);
                if (body.RootElement.ValueKind != JsonValueKind.Object) throw Invalid();
                foreach (var property in body.RootElement.EnumerateObject())
                {
                    if (!allowed.Contains(property.Name, StringComparer.Ordinal) || !fields.Add(property.Name))
                        throw Invalid();
                }
                if (requireField && fields.Count == 0) throw Invalid();
                return body;
            }
            catch
            {
                body.Dispose();
                throw;
            }
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException or InvalidOperationException)
        {
            throw Invalid();
        }
    }

    private static bool IsJsonContentType(string? contentType)
    {
        var mediaType = contentType.AsSpan();
        var parameterStart = mediaType.IndexOf(';');
        if (parameterStart >= 0) mediaType = mediaType[..parameterStart];
        if (!mediaType.Trim(" \t").Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || !MediaTypeHeaderValue.TryParse(contentType, out var type) || type is null) return false;

        var hasCharset = false;
        foreach (var parameter in type.Parameters)
        {
            if (parameter.Value.Length == 0 || parameter.Value.Offset != parameter.Name.Offset + parameter.Name.Length + 1)
                return false;
            if (!parameter.Name.Equals("charset", StringComparison.OrdinalIgnoreCase)) continue;
            if (hasCharset || !parameter.GetUnescapedValue().Equals("utf-8", StringComparison.OrdinalIgnoreCase)) return false;
            hasCharset = true;
        }
        return true;
    }

    public static SupplierField<string?> StringField(JsonElement body, string name, bool nullable = false)
    {
        if (!body.TryGetProperty(name, out var value)) return default;
        if (nullable && value.ValueKind == JsonValueKind.Null) return new(true, null);
        if (value.ValueKind != JsonValueKind.String) throw Invalid(name);
        try
        {
            return new(true, value.GetString());
        }
        catch (InvalidOperationException)
        {
            throw Invalid(name);
        }
    }

    public static void CheckNoQuery(HttpRequest request)
    {
        if (request.Query.Count != 0) throw Invalid();
    }

    public static Guid PathId(string id) => ParseId(id) ?? throw Invalid("id");

    public static Guid? ParseId(string? id) =>
        id is { Length: 36 } && Guid.TryParseExact(id, "D", out var value) && value != Guid.Empty ? value : null;

    public static SupplierQuery Query(HttpRequest request)
    {
        ValidateQueryEncoding(request.QueryString.Value);
        var query = request.Query;
        if (query.Any(parameter => !ListParameters.Contains(parameter.Key) || parameter.Value.Count != 1))
            throw Invalid();

        string? search;
        try { search = SupplierCatalogText.Search(query.TryGetValue("search", out var value) ? value[0] : null); }
        catch (ArgumentException) { throw Invalid("search"); }

        var filterAvailability = query.TryGetValue("availabilityStatus", out var raw);
        SupplierAvailabilityStatus? availability = null;
        if (filterAvailability && raw[0] != "UNSPECIFIED" &&
            (!SupplierCatalogService.TryAvailability(raw[0], out availability) || availability is null))
            throw Invalid("availabilityStatus");

        return new(search, ParsePage(query, "page", 1, 10000), ParsePage(query, "pageSize", 25, 100),
            QueryId(query, "materialId"), QueryId(query, "materialCategoryId"), filterAvailability, availability);
    }

    // The framework's permissive query decoding can leave invalid percent-encoded
    // UTF-8 in the decoded value. Validate the encoded bytes before using that value.
    private static void ValidateQueryEncoding(string? query)
    {
        if (query is null || !query.Contains('%')) return;
        var bytes = new byte[query.Length / 3];
        try
        {
            for (var index = 0; index < query.Length;)
            {
                if (query[index] != '%')
                {
                    index++;
                    continue;
                }

                var count = 0;
                do
                {
                    if (index > query.Length - 3 || !byte.TryParse(query.AsSpan(index + 1, 2),
                        NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[count]))
                        throw Invalid();
                    count++;
                    index += 3;
                }
                while (index < query.Length && query[index] == '%');
                StrictUtf8.GetCharCount(bytes, 0, count);
            }
        }
        catch (DecoderFallbackException)
        {
            throw Invalid();
        }
    }

    private static Guid? QueryId(IQueryCollection query, string field) =>
        query.TryGetValue(field, out var raw) ? ParseId(raw[0]) ?? throw Invalid(field) : null;

    private static int ParsePage(IQueryCollection query, string field, int defaultValue, int maximum)
    {
        if (!query.TryGetValue(field, out StringValues raw)) return defaultValue;
        if (int.TryParse(raw[0], NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 1 && value <= maximum)
            return value;
        throw Invalid(field);
    }

    private static SupplierRequestException Invalid(string? field = null) => new(400, "SUPPLIER_INVALID_REQUEST", field);
    private static SupplierRequestException TooLarge() => new(413, "SUPPLIER_PAYLOAD_TOO_LARGE");
}

internal sealed class SupplierRequestException(int status, string code, string? field = null) : Exception
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;
}

internal sealed class SupplierResponseMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api/v1/suppliers"))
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
