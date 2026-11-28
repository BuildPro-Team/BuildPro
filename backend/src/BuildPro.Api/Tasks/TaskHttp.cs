using BuildPro.Api.MaterialRequests;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BuildPro.Api.Tasks;

public sealed record TaskBodyDto(string? Title, string? AssignedToUserId, string? DueDate);
public sealed record NewTaskRequirementBody(string? MaterialId, string? RequiredQuantity);
public sealed record ChangeTaskRequirementBody(string? RequiredQuantity);

[AttributeUsage(AttributeTargets.Class)]
public sealed class TaskApiAttribute : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var names = context.ActionDescriptor.Parameters.Where(p => p.BindingInfo?.BindingSource?.Id == "Query")
            .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (context.HttpContext.Request.Query.Any(q => !names.Contains(q.Key) || q.Value.Count != 1))
        {
            context.Result = TaskHttp.Problem(context.HttpContext, 400, "TASK_INVALID_REQUEST");
            return;
        }
        await next();
    }
}

public sealed class TaskBodyAttribute(params string[] allowed) : MaterialRequestBodyAttribute(allowed)
{
    protected override bool RequireApplicationJson => true;
    protected override ObjectResult Failure(HttpContext context, int status, string code) =>
        TaskHttp.Problem(context, status, status switch
        {
            413 => "TASK_PAYLOAD_TOO_LARGE",
            415 => "TASK_UNSUPPORTED_MEDIA_TYPE",
            _ => "TASK_INVALID_REQUEST"
        });
}

internal static class TaskHttp
{
    public static ObjectResult Problem(HttpContext context, int status, string code, string? field = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status switch
            {
                403 => "Task access is denied.",
                404 => "The requested resource was not found.",
                409 => "The request conflicts with the current Task or Project state.",
                412 => "The resource has changed.",
                422 => "Task validation failed.",
                428 => "A current resource precondition is required.",
                503 => "Task storage is temporarily unavailable.",
                _ => "The request could not be accepted."
            },
            Extensions = { ["code"] = code, ["requestId"] = context.TraceIdentifier }
        };
        if (field is not null) problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = ["The supplied value is invalid."] };
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
