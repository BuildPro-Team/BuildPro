using System.Security.Claims;
using BuildPro.Application.MaterialRequests;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.MaterialRequests;

public static class MaterialRequestCodes
{
    public const string InvalidRequest = "MATERIAL_REQUEST_INVALID_REQUEST";
    public const string ValidationFailed = "MATERIAL_REQUEST_VALIDATION_FAILED";
    public const string Empty = "MATERIAL_REQUEST_EMPTY";
    public const string InvalidTransition = "MATERIAL_REQUEST_INVALID_TRANSITION";
    public const string ItemExists = "MATERIAL_REQUEST_ITEM_EXISTS";
    public const string VersionConflict = "MATERIAL_REQUEST_VERSION_CONFLICT";
    public const string PreconditionRequired = "MATERIAL_REQUEST_PRECONDITION_REQUIRED";
    public const string PayloadTooLarge = "MATERIAL_REQUEST_PAYLOAD_TOO_LARGE";
    public const string UnsupportedMediaType = "MATERIAL_REQUEST_UNSUPPORTED_MEDIA_TYPE";
    public const string Unavailable = "MATERIAL_REQUEST_UNAVAILABLE";
    public const string AccessDenied = "ACCESS_DENIED";
    public const string NotFound = "RESOURCE_NOT_FOUND";
}

public static class MaterialRequestHttp
{
    public static MaterialRequestActor Actor(ClaimsPrincipal principal) => new(
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(principal.FindFirstValue("organization_id"), out var organization) ? organization : null);

    public static void ETag(HttpResponse response, string revision) => response.Headers.ETag = $"\"{revision}\"";

    public static ObjectResult Error(HttpContext context, MaterialRequestError error)
    {
        var (status, code) = error.Kind switch
        {
            MaterialRequestErrorKind.InvalidRequest => (400, MaterialRequestCodes.InvalidRequest),
            MaterialRequestErrorKind.Validation => (422, MaterialRequestCodes.ValidationFailed),
            MaterialRequestErrorKind.Empty => (422, MaterialRequestCodes.Empty),
            MaterialRequestErrorKind.Forbidden => (403, MaterialRequestCodes.AccessDenied),
            MaterialRequestErrorKind.NotFound => (404, MaterialRequestCodes.NotFound),
            MaterialRequestErrorKind.InvalidTransition => (409, MaterialRequestCodes.InvalidTransition),
            MaterialRequestErrorKind.ItemExists => (409, MaterialRequestCodes.ItemExists),
            MaterialRequestErrorKind.StaleRevision => (412, MaterialRequestCodes.VersionConflict),
            _ => (503, MaterialRequestCodes.Unavailable)
        };
        return Problem(context, status, code, error.Kind == MaterialRequestErrorKind.ItemExists ? "materialId" : error.Field);
    }

    public static ObjectResult Problem(HttpContext context, int status, string code, string? field = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status switch
            {
                400 => "The request is invalid.",
                403 => "Access is denied.",
                404 => "The requested resource was not found.",
                409 => "The request conflicts with the current Material Request state.",
                412 => "The resource has changed.",
                413 => "The request body is too large.",
                415 => "The request content type is not supported.",
                422 => "Material Request validation failed.",
                428 => "A current resource precondition is required.",
                503 => "Material Request storage is temporarily unavailable.",
                _ => "The request could not be completed."
            },
            Extensions = { ["code"] = code, ["requestId"] = context.TraceIdentifier }
        };
        if (field is not null) problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = ["The supplied value is invalid."] };
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }

    /// <summary>Exactly one quoted strong mr-v1 tag. Missing = 428; malformed/weak/list/wildcard = 400.</summary>
    public static (string? Revision, ObjectResult? Error) IfMatch(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("If-Match", out var values))
            return (null, Problem(request.HttpContext, 428, MaterialRequestCodes.PreconditionRequired));
        var raw = values.Count == 1 ? values[0] : null;
        if (raw is not null && raw.Length is > 2 and < 128 && raw[0] == '"' && raw[^1] == '"')
        {
            var revision = raw[1..^1];
            if (MaterialRequestRevision.IsWellFormed(revision)) return (revision, null);
        }
        return (null, Problem(request.HttpContext, 400, MaterialRequestCodes.InvalidRequest, "If-Match"));
    }
}
