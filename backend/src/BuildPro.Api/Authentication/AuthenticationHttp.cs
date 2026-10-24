using BuildPro.Application.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Authentication;

[AttributeUsage(AttributeTargets.Method)]
public sealed class LoginEndpointAttribute(SessionTransport transport) : Attribute
{
    public SessionTransport Transport { get; } = transport;
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class SessionActivityAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
public sealed class SessionLogoutAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class IgnoreSessionAuthenticationAttribute : Attribute;

public sealed class AuthenticationHttpException(int status, string code) : Exception("Authentication request rejected.")
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public sealed class SessionCarrier
{
    public SessionTransport Transport { get; init; } = SessionTransport.WebCookie;
    public bool Present { get; init; }
    public byte[]? Digest { get; init; }
    public override string ToString() => nameof(SessionCarrier);
}

public static class AuthenticationHttp
{
    public const string Scheme = "OpaqueSession";
    public const string Cookie = "__Host-buildpro-session";
    public static CookieOptions CookieOptions() => new()
    {
        Secure = true, HttpOnly = true, SameSite = SameSiteMode.Lax, Path = "/", IsEssential = true
    };
    public static SessionCarrier Carrier(HttpContext context) => (SessionCarrier)context.Items[typeof(SessionCarrier)]!;
    public static void ClearCookie(HttpContext context) => context.Response.Cookies.Delete(Cookie, CookieOptions());

    public static Task Problem(HttpContext context, int status, string code)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status, Title = status == 503 ? "Authentication is temporarily unavailable." : "Authentication request rejected.",
            Extensions = { ["code"] = code, ["requestId"] = context.TraceIdentifier }
        }, options: (System.Text.Json.JsonSerializerOptions?)null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}
