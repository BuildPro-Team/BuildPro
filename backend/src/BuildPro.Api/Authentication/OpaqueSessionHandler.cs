using System.Security.Claims;
using System.Text.Encodings.Web;
using BuildPro.Application.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace BuildPro.Api.Authentication;

public sealed class OpaqueSessionHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IAuthenticationStore store)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Context.GetEndpoint()?.Metadata.GetMetadata<IgnoreSessionAuthenticationAttribute>() is not null)
            return AuthenticateResult.NoResult();
        var carrier = AuthenticationHttp.Carrier(Context);
        if (carrier.Digest is null) return AuthenticateResult.NoResult();
        var current = await store.ValidateAsync(carrier.Digest, carrier.Transport,
            Context.GetEndpoint()?.Metadata.GetMetadata<SessionActivityAttribute>() is not null, Context.RequestAborted);
        if (current is null) return AuthenticateResult.NoResult();
        Context.Items[typeof(CurrentSession)] = current;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, current.User.Id.ToString()), new(ClaimTypes.Name, current.User.FullName)
        };
        if (current.User.OrganizationId is Guid organization) claims.Add(new Claim("organization_id", organization.ToString()));
        claims.AddRange(current.User.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationHttp.Scheme)), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (AuthenticationHttp.Carrier(Context).Transport == SessionTransport.WebCookie) AuthenticationHttp.ClearCookie(Context);
        Response.Headers.WWWAuthenticate = "Bearer";
        return AuthenticationHttp.Problem(Context, 401, "AUTH_REQUIRED");
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) => AuthenticationHttp.Problem(Context, 403, "ACCESS_DENIED");
}
