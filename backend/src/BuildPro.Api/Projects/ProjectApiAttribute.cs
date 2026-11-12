using Microsoft.AspNetCore.Mvc.Filters;

namespace BuildPro.Api.Projects;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ProjectApiAttribute : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var allowed = context.ActionDescriptor.Parameters.Where(x => x.BindingInfo?.BindingSource?.Id == "Query")
            .Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
        if (context.HttpContext.Request.Query.Any(x => !allowed.Contains(x.Key) || x.Value.Count != 1))
        {
            context.Result = ProjectHttp.Problem(context.HttpContext, 400, "PROJECT_INVALID_REQUEST");
            return;
        }
        await next();
    }
}

// Run before auth/CSRF so even early transport/challenge/forbid responses are never cached.
public sealed class ProjectResponseMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api/v1/projects"))
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.OnStarting(() => { context.Response.Headers.CacheControl = "no-store"; return Task.CompletedTask; });
        }
        return next(context);
    }
}
