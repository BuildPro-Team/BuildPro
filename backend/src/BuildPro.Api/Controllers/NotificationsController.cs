using System.Security.Claims;
using BuildPro.Api.Authentication;
using BuildPro.Application.Notifications;
using BuildPro.Application.Rfqs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, Authorize, Route("api/v1/notifications")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class NotificationsController(INotificationStore store, NotificationNavigation navigation) : ControllerBase
{
    [HttpGet, SessionActivity, ProducesResponseType<NotificationPage>(200)]
    public Task<IActionResult> List(CancellationToken ct, [FromQuery] bool? isRead = null,
        [FromQuery] Guid? cursor = null, [FromQuery] int limit = 25) => Handle(async () =>
    {
        if (Request.Query.Any(q => q.Key is not ("isRead" or "cursor" or "limit") ||
                q.Value.Count != 1 || string.IsNullOrWhiteSpace(q.Value[0])))
            throw NotificationError.Invalid();
        return Ok(await store.ListAsync(Actor.UserId, isRead, cursor, limit, ct));
    });

    [HttpGet("unread-count"), SessionActivity, ProducesResponseType<UnreadNotifications>(200)]
    public Task<IActionResult> Count(CancellationToken ct) =>
        Handle(async () => Ok(new UnreadNotifications(await store.UnreadCountAsync(Actor.UserId, ct))));

    [HttpPost("{notificationId}/mark-read"), SessionActivity, ProducesResponseType(204), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> MarkRead(Guid notificationId, CancellationToken ct) => Handle(async () =>
    {
        if (!await store.MarkReadAsync(Actor.UserId, notificationId, ct)) throw NotificationError.Missing();
        return NoContent();
    });

    [HttpGet("{notificationId}/destination"), SessionActivity, ProducesResponseType<NotificationDestination>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> Destination(Guid notificationId, CancellationToken ct) =>
        Handle(async () => Ok(await navigation.OpenAsync(Actor, notificationId, ct)));

    private RfqActor Actor => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var org) ? org : null);

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (NotificationError error)
        {
            return new ObjectResult(new ProblemDetails
            {
                Status = error.Status,
                Title = error.Status switch
                {
                    404 => "The requested resource was not found.",
                    503 => "Notifications are temporarily unavailable.",
                    _ => "The request is invalid."
                },
                Extensions = { ["code"] = error.Code, ["requestId"] = HttpContext.TraceIdentifier }
            }) { StatusCode = error.Status, ContentTypes = { "application/problem+json" } };
        }
    }
}
