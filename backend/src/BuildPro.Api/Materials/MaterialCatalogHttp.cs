using System.Security.Claims;
using BuildPro.Application.Materials;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Materials;

public static class MaterialCatalogHttp
{
    public static MaterialCatalogActor Actor(ClaimsPrincipal principal)
    {
        var userId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedUserId)
            ? parsedUserId
            : Guid.Empty;
        var organizationId = Guid.TryParse(principal.FindFirstValue("organization_id"), out var parsedOrganizationId)
            ? parsedOrganizationId
            : (Guid?)null;
        return new MaterialCatalogActor(userId, organizationId);
    }

    public static ActionResult<T> Result<T>(ControllerBase controller, MaterialCatalogResult<T> result)
    {
        if (result.IsSuccess)
        {
            return result.Value!;
        }

        var error = result.Error!;
        var status = error.Kind switch
        {
            MaterialCatalogErrorKind.InvalidRequest => StatusCodes.Status400BadRequest,
            MaterialCatalogErrorKind.Validation => StatusCodes.Status422UnprocessableEntity,
            MaterialCatalogErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            MaterialCatalogErrorKind.NotFound => StatusCodes.Status404NotFound,
            MaterialCatalogErrorKind.Conflict => StatusCodes.Status409Conflict,
            MaterialCatalogErrorKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };
        var problem = new ProblemDetails
        {
            Status = status,
            Title = Title(status),
            Detail = status == StatusCodes.Status503ServiceUnavailable
                ? "The material catalog is temporarily unavailable."
                : null,
            Extensions =
            {
                ["code"] = error.Code,
                ["requestId"] = controller.HttpContext.TraceIdentifier
            }
        };
        if (error.Field is not null)
        {
            problem.Extensions["errors"] = new Dictionary<string, string[]>
            {
                [error.Field] = [error.Message ?? "The supplied value is invalid."]
            };
        }

        return new ObjectResult(problem)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" }
        };
    }

    private static string Title(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "The request is invalid.",
        StatusCodes.Status403Forbidden => "Access is denied.",
        StatusCodes.Status404NotFound => "The requested catalog resource was not found.",
        StatusCodes.Status409Conflict => "The request conflicts with the current catalog.",
        StatusCodes.Status422UnprocessableEntity => "Catalog validation failed.",
        StatusCodes.Status503ServiceUnavailable => "The material catalog is temporarily unavailable.",
        _ => "The request could not be completed."
    };
}
