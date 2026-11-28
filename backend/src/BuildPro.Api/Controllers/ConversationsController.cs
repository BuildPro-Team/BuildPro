using System.Security.Claims;
using System.Text.Json.Serialization;
using BuildPro.Api.Authentication;
using BuildPro.Api.Messaging;
using BuildPro.Application.Messaging;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, MessagingApi, Authorize(Roles = Readers), Route("api/v1")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class ConversationsController(IMessagingStore store) : ControllerBase
{
    private const string Buyers = RoleCodes.Manager + "," + RoleCodes.ProcurementOfficer + "," + RoleCodes.SiteEngineer;
    private const string Readers = Buyers + "," + RoleCodes.Supplier;

    [HttpGet("conversations"), SessionActivity]
    [ProducesResponseType<RfqPage<ConversationView>>(200)]
    public Task<IActionResult> List(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        Handle(async () =>
        {
            RequireQuery("page", "pageSize");
            return Ok(await store.ListAsync(Actor, page, pageSize, ct));
        });

    [HttpGet("conversation-contexts/{contextType}/{resourceId}/recipients"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<RecipientsView>(200), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Recipients(string contextType, Guid resourceId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        Handle(async () =>
        {
            RequireQuery("page", "pageSize");
            return Ok(await store.RecipientsAsync(Actor, new(contextType, resourceId), page, pageSize, ct));
        });

    [HttpGet("conversations/{conversationId}"), SessionActivity]
    [ProducesResponseType<HistoryView>(200)]
    public Task<IActionResult> History(Guid conversationId, CancellationToken ct, [FromQuery] Guid? beforeMessageId = null,
        [FromQuery] int pageSize = 25) => Handle(async () =>
    {
        RequireQuery("beforeMessageId", "pageSize");
        if (beforeMessageId == Guid.Empty || beforeMessageId is null && Request.Query.ContainsKey("beforeMessageId"))
            throw MessagingError.InvalidPage();
        return Ok(await store.HistoryAsync(Actor, conversationId, beforeMessageId, pageSize, ct));
    });

    [HttpPost("conversations"), SessionActivity, Authorize(Roles = Buyers)]
    [RequestSizeLimit(24 * 1024), ProducesResponseType<ConversationView>(201)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Create(CreateConversationRequest request, CancellationToken ct) => Handle(async () =>
    {
        var conversation = await store.CreateAsync(Actor, new(request.ContextType, request.ResourceId, request.ParticipantIds), ct);
        return Created($"/api/v1/conversations/{conversation.ConversationId}", conversation);
    });

    [HttpPost("conversations/{conversationId}/messages"), SessionActivity]
    [RequestSizeLimit(24 * 1024), ProducesResponseType<MessageView>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Send(Guid conversationId, SendMessageRequest request, CancellationToken ct) =>
        Handle(async () => Ok(await store.SendAsync(Actor, conversationId, request.Content, ct, request.ClientMessageId)));

    private RfqActor Actor => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var org) ? org : null);

    private void RequireQuery(params string[] fields)
    {
        if (Request.Query.Any(field => !fields.Contains(field.Key, StringComparer.Ordinal) || field.Value.Count != 1))
            throw MessagingError.InvalidPage();
    }

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (MessagingError error)
        {
            var body = new ProblemDetails
            {
                Status = error.Status,
                Title = error.Status switch
                {
                    403 => "Access is denied.",
                    404 => "The requested resource was not found.",
                    409 => "This message ID was already used with different content.",
                    422 => "Messaging validation failed.",
                    503 => "Messaging storage is temporarily unavailable.",
                    _ => "The request is invalid."
                },
                Extensions = { ["code"] = error.Code, ["requestId"] = HttpContext.TraceIdentifier }
            };
            if (error.Field is not null)
                body.Extensions["errors"] = new Dictionary<string, string[]> { [error.Field] = ["The supplied value is invalid."] };
            return new ObjectResult(body) { StatusCode = error.Status, ContentTypes = { "application/problem+json" } };
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateConversationRequest([property: JsonRequired] string? ContextType,
    [property: JsonRequired] Guid ResourceId, [property: JsonRequired] Guid[]? ParticipantIds);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendMessageRequest([property: JsonRequired] string? Content, Guid? ClientMessageId = null);
