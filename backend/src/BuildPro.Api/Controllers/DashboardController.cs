using System.Security.Claims;
using BuildPro.Api.Authentication;
using BuildPro.Application.Dashboards;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, Authorize, Route("api/v1/dashboard")]
public sealed class DashboardController(IDashboardQueries queries) : ControllerBase
{
    [HttpGet, SessionActivity, ProducesResponseType<DashboardSummary>(200)]
    [ProducesResponseType<ProblemDetails>(400)]
    [ProducesResponseType<ProblemDetails>(401)]
    [ProducesResponseType<ProblemDetails>(403)]
    [ProducesResponseType<ProblemDetails>(503)]
    public async Task<IActionResult> Read([FromQuery] string? role, CancellationToken ct)
    {
        if (Request.Query.Count != 1 || Request.Query["role"].Count != 1
            || role is not (RoleCodes.Manager or RoleCodes.ProcurementOfficer or RoleCodes.SiteEngineer or RoleCodes.Supplier))
            return Failure(400, "DASHBOARD_INVALID_REQUEST", "Select a supported dashboard role.");

        var actor = new DashboardActor(
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
            Guid.TryParse(User.FindFirstValue("organization_id"), out var organization) ? organization : null);
        try
        {
            var result = await queries.ReadAsync(actor, role, ct);
            return result is null
                ? Failure(403, "ACCESS_DENIED", "This dashboard is unavailable to your account.")
                : Ok(result);
        }
        catch (DashboardUnavailableException)
        {
            return Failure(503, "DASHBOARD_UNAVAILABLE", "The dashboard is temporarily unavailable.");
        }
    }

    private ObjectResult Failure(int status, string code, string title) => new(
        new ProblemDetails
        {
            Status = status,
            Title = title,
            Extensions = { ["code"] = code, ["requestId"] = HttpContext.TraceIdentifier }
        }) { StatusCode = status, ContentTypes = { "application/problem+json" } };
}
