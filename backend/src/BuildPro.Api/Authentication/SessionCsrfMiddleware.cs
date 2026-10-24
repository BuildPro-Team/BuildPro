using BuildPro.Application.Authentication;
using Microsoft.AspNetCore.Antiforgery;

namespace BuildPro.Api.Authentication;

public sealed class SessionCsrfMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var request = context.Request;
        var login = context.GetEndpoint()?.Metadata.GetMetadata<LoginEndpointAttribute>();
        var unsafeMethod = !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && !HttpMethods.IsOptions(request.Method);
        var carrier = AuthenticationHttp.Carrier(context);
        if (unsafeMethod && (login?.Transport == SessionTransport.WebCookie
            || context.GetEndpoint()?.Metadata.GetMetadata<SessionLogoutAttribute>() is not null && carrier.Transport == SessionTransport.WebCookie
            || carrier.Present && carrier.Transport == SessionTransport.WebCookie))
            await antiforgery.ValidateRequestAsync(context);
        await next(context);
    }
}
