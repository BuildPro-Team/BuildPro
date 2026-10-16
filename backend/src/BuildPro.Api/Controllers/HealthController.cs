using BuildPro.Api.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController]
[Route("api/v1/health")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Get()
    {
        return Ok(new HealthResponse(
            "healthy",
            "BuildPro.Api",
            "v1",
            DateTimeOffset.UtcNow));
    }
}
