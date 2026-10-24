using BuildPro.Api.Authentication;
using BuildPro.Application.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace BuildPro.Api.Controllers;

[ApiController]
[Route("api/v1")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(413)]
[ProducesResponseType<ProblemDetails>(415)]
[ProducesResponseType<ProblemDetails>(429)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class AuthenticationController(AuthenticationService authentication, IAuthenticationStore store, IAntiforgery antiforgery) : ControllerBase
{
    [AllowAnonymous, HttpGet("auth/csrf")]
    [ProducesResponseType<CsrfResponse>(200)]
    public ActionResult<CsrfResponse> Csrf() => new CsrfResponse(antiforgery.GetAndStoreTokens(HttpContext).RequestToken!);

    [AllowAnonymous, HttpPost("auth/login"), LoginEndpoint(SessionTransport.WebCookie)]
    [ProducesResponseType<CurrentSession>(200)]
    public async Task<ActionResult<CurrentSession>> WebLogin(LoginRequest request, CancellationToken ct)
    {
        var result = await authentication.LoginAsync(request.Email, request.Password, SessionTransport.WebCookie,
            AuthenticationHttp.Carrier(HttpContext).Digest, ct);
        if (result is null) throw new AuthenticationHttpException(401, "AUTH_INVALID_CREDENTIALS");
        Response.Cookies.Append(AuthenticationHttp.Cookie, result.Secret, AuthenticationHttp.CookieOptions());
        return result.Current;
    }

    [AllowAnonymous, HttpPost("auth/mobile/login"), LoginEndpoint(SessionTransport.MobileBearer)]
    [ProducesResponseType<MobileLoginResponse>(200)]
    public async Task<ActionResult<MobileLoginResponse>> MobileLogin(LoginRequest request, CancellationToken ct)
    {
        var result = await authentication.LoginAsync(request.Email, request.Password, SessionTransport.MobileBearer, null, ct);
        if (result is null) throw new AuthenticationHttpException(401, "AUTH_INVALID_CREDENTIALS");
        return new MobileLoginResponse(result);
    }

    [AllowAnonymous, SessionLogout, HttpPost("auth/logout"), ProducesResponseType(204)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (Request.ContentLength > 0 || await Request.Body.ReadAsync(new byte[1], ct) != 0)
            throw new AuthenticationHttpException(400, "AUTH_INVALID_REQUEST");
        var carrier = AuthenticationHttp.Carrier(HttpContext);
        if (carrier.Digest is not null) await store.RevokeAsync(carrier.Digest, carrier.Transport, ct);
        // Even an absent cookie must not claim successful server revocation while storage is unavailable.
        else await store.RevokeAsync(new byte[32], carrier.Transport, ct);
        if (carrier.Transport == SessionTransport.WebCookie) AuthenticationHttp.ClearCookie(HttpContext);
        return NoContent();
    }

    [Authorize, HttpGet("me"), ProducesResponseType<CurrentSession>(200)]
    public ActionResult<CurrentSession> Me() => (CurrentSession)HttpContext.Items[typeof(CurrentSession)]!;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LoginRequest
{
    [Required, StringLength(254, MinimumLength = 1)]
    public string Email { get; set; } = "";
    [Required(AllowEmptyStrings = true), StringLength(1024, MinimumLength = 1)]
    public string Password { get; set; } = "";
    public override string ToString() => nameof(LoginRequest);
}

public sealed record CsrfResponse(string RequestToken);

public sealed class MobileLoginResponse(IssuedSession issued)
{
    public string SessionToken { get; } = issued.Secret;
    public string TokenType => "Bearer";
    public AuthenticatedUser User { get; } = issued.Current.User;
    public SessionDeadlines Session { get; } = issued.Current.Session;
    public override string ToString() => nameof(MobileLoginResponse);
}
