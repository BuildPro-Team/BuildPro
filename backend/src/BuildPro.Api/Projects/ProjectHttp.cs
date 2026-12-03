using System.Security.Claims;
using BuildPro.Application.Projects;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Projects;

public static class ProjectHttp
{
    public static ProjectActor Actor(ClaimsPrincipal principal) => new(
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(principal.FindFirstValue("organization_id"), out var organization) ? organization : null);

    public static string Quote(string revision) => $"\"{revision}\"";
    public static void ETag(HttpResponse response, string revision) => response.Headers.ETag = Quote(revision);

    public static ActionResult<T> Error<T>(ControllerBase controller, ProjectError error, bool completion = false)
    {
        var (status, code) = error.Kind switch
        {
            ProjectErrorKind.InvalidRequest => (400, "PROJECT_INVALID_REQUEST"),
            ProjectErrorKind.Validation => (422, "PROJECT_VALIDATION_FAILED"),
            ProjectErrorKind.Forbidden => (403, "ACCESS_DENIED"),
            ProjectErrorKind.NotFound => (404, "RESOURCE_NOT_FOUND"),
            ProjectErrorKind.InvalidTransition => (409, "PROJECT_INVALID_TRANSITION"),
            ProjectErrorKind.MemberExists => (409, "PROJECT_MEMBER_EXISTS"),
            ProjectErrorKind.UnfinishedTasks => (409, "PROJECT_HAS_UNFINISHED_TASKS"),
            ProjectErrorKind.UnfulfilledPurchaseOrders => (409, "PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS"),
            ProjectErrorKind.MemberAssignedTask => (409, "PROJECT_MEMBER_ASSIGNED_TASK"),
            ProjectErrorKind.StaleRevision => (completion ? 409 : 412, "PROJECT_VERSION_CONFLICT"),
            ProjectErrorKind.Unavailable => (503, "PROJECT_UNAVAILABLE"),
            _ => (500, "PROJECT_UNAVAILABLE")
        };
        return Problem(controller.HttpContext, status, code, error.Field);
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
                409 => "The request conflicts with the current Project state.",
                412 => "The resource has changed.",
                413 => "The request body is too large.",
                415 => "The request content type is not supported.",
                422 => "Project validation failed.",
                428 => "A current resource precondition is required.",
                503 => "Project storage is temporarily unavailable.",
                _ => "The request could not be completed."
            },
            Extensions = { ["code"] = code, ["requestId"] = context.TraceIdentifier }
        };
        if (field is not null) problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = ["The supplied value is invalid."] };
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }

    public static (string? Revision, ObjectResult? Error) IfMatch(HttpRequest request, string prefix)
    {
        if (!request.Headers.TryGetValue("If-Match", out var values))
            return (null, Problem(request.HttpContext, 428, "PROJECT_PRECONDITION_REQUIRED"));
        var raw = values.Count == 1 ? values[0] : null;
        if (raw is not null && raw.Length is > 2 and < 128 && raw[0] == '"' && raw[^1] == '"')
        {
            var revision = raw[1..^1];
            if (revision.StartsWith(prefix + ".", StringComparison.Ordinal) && ProjectRevision.IsWellFormed(revision))
                return (revision, null);
        }
        return (null, Problem(request.HttpContext, 400, "PROJECT_INVALID_REQUEST", "If-Match"));
    }

    public static ProjectError? SortError(string? sort, string? direction, bool members, HttpRequest request)
    {
        if (sort != (members ? "fullName" : "name")) return new(ProjectErrorKind.InvalidRequest, "sort");
        if (direction is not ("asc" or "desc")) return new(ProjectErrorKind.InvalidRequest, "direction");
        if (!members && request.Query.TryGetValue("status", out var status) && status[0] is not ("ACTIVE" or "COMPLETED"))
            return new(ProjectErrorKind.InvalidRequest, "status");
        return null;
    }
}
