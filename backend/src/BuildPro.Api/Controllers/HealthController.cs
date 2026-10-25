using BuildPro.Api.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using BuildPro.Api.Authentication;

namespace BuildPro.Api.Controllers;

[AllowAnonymous]
[IgnoreSessionAuthentication]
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
