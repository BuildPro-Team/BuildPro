using BuildPro.Infrastructure.Health;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using BuildPro.Api.Authentication;

namespace BuildPro.Api.Controllers;

[AllowAnonymous]
[IgnoreSessionAuthentication]
[ApiController]
[Route("api/v1/health/database")]
public sealed class DatabaseHealthController(
    IWebHostEnvironment environment,
    IDatabaseConnectivityProbe databaseConnectivityProbe) : ControllerBase
{
    [HttpGet]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ProducesResponseType<DatabaseHealthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DatabaseHealthResponse>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DatabaseHealthResponse>> Get(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        var result = await databaseConnectivityProbe.CheckAsync(cancellationToken);
        var response = new DatabaseHealthResponse(
            result.Available ? "healthy" : "unavailable",
            result.Configured,
            result.Available);

        return result.Available
            ? Ok(response)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }
}

public sealed record DatabaseHealthResponse(
    string Status,
    bool Configured,
    bool Available);
