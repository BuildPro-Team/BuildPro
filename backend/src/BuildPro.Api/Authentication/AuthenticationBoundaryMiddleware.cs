using System.Text.Json;
using BuildPro.Application.Authentication;
using Microsoft.AspNetCore.Antiforgery;

namespace BuildPro.Api.Authentication;

public sealed class AuthenticationBoundaryMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, LoginAttemptLimiter limiter)
    {
        IDisposable? admission = null;
        var authRoute = context.Request.Path.StartsWithSegments("/api/v1/auth") || context.Request.Path.StartsWithSegments("/api/v1/me");
        if (authRoute || context.Request.Path.StartsWithSegments("/api/v1/notifications")
            || context.Request.Path.StartsWithSegments("/api/v1/dashboard")
            || context.Request.Path.StartsWithSegments("/api/v1/admin")
            || context.Request.Path.StartsWithSegments("/api/v1/images")
            || context.Request.Path.StartsWithSegments("/api/v1/tasks")
            || context.Request.Path.StartsWithSegments("/api/v1/task-material-requirements"))
            context.Response.Headers.CacheControl = "no-store";
        try
        {
            var carrier = Parse(context.Request);
            context.Items[typeof(SessionCarrier)] = carrier;
            var login = context.GetEndpoint()?.Metadata.GetMetadata<LoginEndpointAttribute>();
            if (login is not null)
                admission = limiter.Begin(context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
            if (!context.Request.IsHttps && (carrier.Present || login is not null || authRoute))
                throw new AuthenticationHttpException(400, "AUTH_INVALID_REQUEST");
            if (context.Request.Query.Keys.Any(x => new[] { "token", "access_token", "sessionToken", "password" }.Contains(x, StringComparer.OrdinalIgnoreCase)))
                throw new AuthenticationHttpException(400, "AUTH_INVALID_REQUEST");
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
                VerifyOrigin(context.Request);
            if (login is not null)
            {
                if (context.Request.Headers.ContainsKey("Authorization") || login.Transport == SessionTransport.MobileBearer && carrier.Present)
                    throw new AuthenticationHttpException(400, "AUTH_TRANSPORT_CONFLICT");
                await ValidateLoginBody(context.Request, context.RequestAborted);
            }
            await next(context);
        }
        catch (AuthenticationHttpException exception) { await AuthenticationHttp.Problem(context, exception.Status, exception.Code); }
        catch (AuthenticationTransportException) { await AuthenticationHttp.Problem(context, 400, "AUTH_TRANSPORT_CONFLICT"); }
        catch (AuthenticationUnavailableException) { await AuthenticationHttp.Problem(context, 503, "AUTH_UNAVAILABLE"); }
        catch (LoginRateLimitException exception)
        {
            context.Response.Headers.RetryAfter = exception.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await AuthenticationHttp.Problem(context, 429, "AUTH_RATE_LIMITED");
        }
        catch (AntiforgeryValidationException) { await AuthenticationHttp.Problem(context, 400, "AUTH_CSRF_INVALID"); }
        finally { admission?.Dispose(); }
    }

    private static SessionCarrier Parse(HttpRequest request)
    {
        var names = request.Headers.Cookie.SelectMany(x => (x ?? "").Split(';')).Select(x => x.Split('=', 2)[0].Trim()).ToArray();
        // Cookie names are case-sensitive on the wire. Do not accept a parser alias that
        // bypasses the browser's exact __Host- prefix rules or obscures duplicate cookies.
        foreach (var reserved in new[] { AuthenticationHttp.Cookie, "__Host-buildpro-antiforgery" })
        {
            var matches = names.Where(x => x.Equals(reserved, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length > 1 || matches.Any(x => !x.Equals(reserved, StringComparison.Ordinal)))
                throw new AuthenticationHttpException(400, "AUTH_TRANSPORT_CONFLICT");
        }
        var count = names.Count(x => x.Equals(AuthenticationHttp.Cookie, StringComparison.Ordinal));
        var hasCookie = count > 0 || request.Cookies.ContainsKey(AuthenticationHttp.Cookie);
        if (count > 1 || hasCookie && request.Headers.ContainsKey("Authorization"))
            throw new AuthenticationHttpException(400, "AUTH_TRANSPORT_CONFLICT");
        if (request.Headers.TryGetValue("Authorization", out var authorization))
        {
            var value = authorization.ToString();
            if (authorization.Count != 1 || !value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                || !SessionSecret.TryDigest(value[7..], out var digest))
                throw new AuthenticationHttpException(401, "AUTH_REQUIRED");
            return new SessionCarrier { Present = true, Transport = SessionTransport.MobileBearer, Digest = digest };
        }
        SessionSecret.TryDigest(request.Cookies[AuthenticationHttp.Cookie], out var cookieDigest);
        return new SessionCarrier { Present = hasCookie, Digest = cookieDigest.Length == 32 ? cookieDigest : null };
    }

    private static void VerifyOrigin(HttpRequest request)
    {
        if (request.Headers.TryGetValue("Origin", out var origins)
            && (origins.Count != 1 || !string.Equals(origins[0], $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase)))
            throw new AuthenticationHttpException(400, "AUTH_CSRF_INVALID");
        if (request.Headers["Sec-Fetch-Site"].Any(x => x == "cross-site"))
            throw new AuthenticationHttpException(400, "AUTH_CSRF_INVALID");
    }

    private static async Task ValidateLoginBody(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > 16_384) throw new AuthenticationHttpException(413, "AUTH_PAYLOAD_TOO_LARGE");
        if (!request.HasJsonContentType()) throw new AuthenticationHttpException(415, "AUTH_UNSUPPORTED_MEDIA_TYPE");
        var buffer = new byte[16_385];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await request.Body.ReadAsync(buffer.AsMemory(length), ct);
            if (read == 0) break;
            length += read;
        }
        if (length > 16_384) throw new AuthenticationHttpException(413, "AUTH_PAYLOAD_TOO_LARGE");
        try
        {
            using var json = JsonDocument.Parse(buffer.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 4 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (property.Name is not ("email" or "password") || !seen.Add(property.Name)
                    || property.Value.ValueKind != JsonValueKind.String) throw new JsonException();
            }
            if (seen.Count != 2) throw new JsonException();
            var email = json.RootElement.GetProperty("email").GetString()!;
            var password = json.RootElement.GetProperty("password").GetString()!;
            if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || email.Contains('\0') || password.Length is < 1 or > 1024)
                throw new JsonException();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // JsonDocument validates escape syntax on parse and decodes the strings on access.
            throw new AuthenticationHttpException(400, "AUTH_INVALID_REQUEST");
        }
        request.Body = new MemoryStream(buffer, 0, length, writable: false);
    }
}
