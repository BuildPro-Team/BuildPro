using System.Security.Claims;
using System.Text.Json.Serialization;
using BuildPro.Api.Authentication;
using BuildPro.Api.Rfqs;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, RfqApi, Authorize]
[Route("api/v1")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class RfqsController(IRfqStore store) : ControllerBase
{
    private const string BuyerRoles = RoleCodes.ProcurementOfficer + "," + RoleCodes.Manager;

    [HttpGet("projects/{projectId}/rfqs"), SessionActivity, Authorize(Roles = BuyerRoles)]
    [ProducesResponseType<RfqBuyerPage>(200)]
    public Task<IActionResult> BuyerList(Guid projectId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        Handle(async () => Ok(await store.ListBuyerAsync(Actor, projectId, Page(page, pageSize), ct)));

    [HttpGet("projects/{projectId}/rfq-source-items"), SessionActivity, Authorize(Roles = RoleCodes.ProcurementOfficer)]
    [ProducesResponseType<RfqPage<RfqDemand>>(200)]
    public Task<IActionResult> Demand(Guid projectId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        Handle(async () => Ok(await store.ListDemandAsync(Actor, projectId, Page(page, pageSize), ct)));

    [HttpGet("rfqs/{rfqId}"), SessionActivity, Authorize(Roles = BuyerRoles)]
    [ProducesResponseType<RfqBuyerDetail>(200)]
    public Task<IActionResult> BuyerDetail(Guid rfqId, CancellationToken ct) =>
        Handle(async () => Versioned(await store.BuyerDetailAsync(Actor, rfqId, ct)));

    [HttpPost("projects/{projectId}/rfqs"), SessionActivity, Authorize(Roles = RoleCodes.ProcurementOfficer)]
    [RequestSizeLimit(32 * 1024), ProducesResponseType<RfqBuyerDetail>(201)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Create(Guid projectId, [FromBody] RfqDraftRequest body, CancellationToken ct) =>
        Handle(async () => Versioned(await store.CreateAsync(Actor, projectId, body.ToDraft(), ct), created: true));

    [HttpPut("rfqs/{rfqId}"), SessionActivity, Authorize(Roles = RoleCodes.ProcurementOfficer)]
    [RequestSizeLimit(32 * 1024), ProducesResponseType<RfqBuyerDetail>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Replace(Guid rfqId, [FromBody] RfqDraftRequest body, CancellationToken ct) =>
        Handle(async () => Versioned(await store.ReplaceAsync(Actor, rfqId, IfMatch, body.ToDraft(), ct)));

    [HttpPost("rfqs/{rfqId}/issue"), SessionActivity, Authorize(Roles = RoleCodes.ProcurementOfficer)]
    [ProducesResponseType<RfqBuyerDetail>(200), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Issue(Guid rfqId, CancellationToken ct) => Handle(async () =>
    {
        await RequireEmptyBodyAsync(ct);
        return Versioned(await store.IssueAsync(Actor, rfqId, IfMatch, ct));
    });

    [HttpPost("rfqs/{rfqId}/cancel"), SessionActivity, Authorize(Roles = RoleCodes.ProcurementOfficer)]
    [ProducesResponseType<RfqBuyerDetail>(200), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Cancel(Guid rfqId, CancellationToken ct) => Handle(async () =>
    {
        await RequireEmptyBodyAsync(ct);
        return Versioned(await store.CancelAsync(Actor, rfqId, IfMatch, ct));
    });

    [HttpGet("supplier/rfqs"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<RfqPage<RfqSummary>>(200)]
    public Task<IActionResult> SupplierList(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        Handle(async () => Ok(await store.ListInvitedAsync(Actor, Page(page, pageSize), ct)));

    [HttpGet("supplier/rfqs/{rfqId}"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<RfqSupplierDetail>(200)]
    public Task<IActionResult> SupplierDetail(Guid rfqId, CancellationToken ct) =>
        Handle(async () => Ok(await store.InvitedDetailAsync(Actor, rfqId, ct)));

    private RfqActor Actor => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organization) ? organization : null);
    private string? IfMatch => Request.Headers.TryGetValue("If-Match", out var value) ? value.ToString() : null;

    private RfqPageQuery Page(int page, int pageSize)
    {
        if (Request.Query.Any(field => field.Key is not ("page" or "pageSize") || field.Value.Count != 1))
            throw new RfqError(400, "RFQ_INVALID_PAGE");
        return new(page, pageSize);
    }

    private async Task RequireEmptyBodyAsync(CancellationToken ct)
    {
        if (Request.ContentLength > 0 || await Request.Body.ReadAsync(new byte[1], ct) != 0)
            throw new RfqError(400, "RFQ_INVALID_REQUEST");
    }

    private IActionResult Versioned(VersionedRfq result, bool created = false)
    {
        Response.Headers.ETag = $"\"{result.Revision}\"";
        return created ? Created($"/api/v1/rfqs/{result.Detail.RfqId}", result.Detail) : Ok(result.Detail);
    }

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (RfqError error)
        {
            var problem = new ProblemDetails
            {
                Status = error.Status,
                Title = error.Status switch
                {
                    403 => "Access is denied.",
                    404 => "The requested resource was not found.",
                    409 => "The request conflicts with the current RFQ state.",
                    412 => "The RFQ has changed. Reload it before retrying.",
                    422 => "RFQ validation failed.",
                    428 => "A current RFQ precondition is required.",
                    503 => "RFQ storage is temporarily unavailable.",
                    _ => "The request is invalid."
                },
                Extensions = { ["code"] = error.Code, ["requestId"] = HttpContext.TraceIdentifier }
            };
            if (error.Field is not null)
                problem.Extensions["errors"] = new Dictionary<string, string[]> { [error.Field] = ["The supplied value is invalid."] };
            return new ObjectResult(problem) { StatusCode = error.Status, ContentTypes = { "application/problem+json" } };
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RfqDraftRequest(
    [property: JsonRequired] string? Title,
    [property: JsonRequired] string? CurrencyCode,
    [property: JsonRequired] string? SubmissionDeadline,
    [property: JsonRequired] RfqSourceRequest?[]? Sources,
    [property: JsonRequired] Guid[]? SupplierIds)
{
    internal RfqDraft ToDraft() => RfqDraftValidation.Parse(Title, CurrencyCode, SubmissionDeadline,
        Sources?.Select(s => s is null ? null : new RfqSourceInput(s.MaterialRequestItemId, s.AllocatedQuantity)).ToArray(), SupplierIds);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RfqSourceRequest([property: JsonRequired] Guid MaterialRequestItemId,
    [property: JsonRequired] string? AllocatedQuantity);
