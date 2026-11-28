using System.Security.Claims;
using System.Text.Json.Serialization;
using BuildPro.Api.Authentication;
using BuildPro.Api.Quotations;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, PurchaseOrderApi, Authorize, Route("api/v1")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class PurchaseOrdersController(IPurchaseOrderStore store) : ControllerBase
{
    private const string Buyers = RoleCodes.ProcurementOfficer + "," + RoleCodes.Manager;

    [HttpGet("rfqs/{rfqId}/quotation-comparison"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<OrderComparison>(200)]
    public Task<IActionResult> Compare(Guid rfqId, CancellationToken ct) => Handle(async () =>
    {
        var result = await store.CompareAsync(Actor, rfqId, ct);
        Response.Headers.ETag = $"\"{result.Revision}\"";
        return Ok(result.Detail);
    });

    [HttpPost("rfqs/{rfqId}/purchase-orders"), SessionActivity, Authorize(Roles = RoleCodes.ProcurementOfficer)]
    [RequestSizeLimit(64 * 1024), ProducesResponseType<OrderDetail>(201)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Issue(Guid rfqId, [FromBody] IssueOrderRequest input, CancellationToken ct) =>
        Handle(async () =>
        {
            var ifMatch = Request.Headers.TryGetValue("If-Match", out var value) ? value.ToString() : null;
            var order = await store.IssueAsync(Actor, rfqId, ifMatch, input.ToInput(), ct);
            return Created($"/api/v1/purchase-orders/{order.Order.PurchaseOrderId}", order);
        });

    [HttpGet("purchase-orders"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<RfqPage<OrderSummary>>(200)]
    public Task<IActionResult> BuyerList(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        List(false, page, pageSize, ct);

    [HttpGet("purchase-orders/{orderId}"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<OrderDetail>(200)]
    public Task<IActionResult> BuyerDetail(Guid orderId, CancellationToken ct) =>
        Handle(async () => Ok(await store.DetailAsync(Actor, false, orderId, ct)));

    [HttpGet("supplier/purchase-orders"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<RfqPage<OrderSummary>>(200)]
    public Task<IActionResult> SupplierList(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        List(true, page, pageSize, ct);

    [HttpGet("supplier/purchase-orders/{orderId}"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<OrderDetail>(200)]
    public Task<IActionResult> SupplierDetail(Guid orderId, CancellationToken ct) =>
        Handle(async () => Ok(await store.DetailAsync(Actor, true, orderId, ct)));

    private Task<IActionResult> List(bool supplier, int page, int pageSize, CancellationToken ct) =>
        Handle(async () =>
        {
            if (Request.Query.Any(field => field.Key is not ("page" or "pageSize") || field.Value.Count != 1))
                throw new PurchaseOrderError(400, "PO_INVALID_PAGE");
            return Ok(await store.ListAsync(Actor, supplier, page, pageSize, ct));
        });

    private RfqActor Actor => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organization) ? organization : null);

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (PurchaseOrderError error)
        {
            var problem = new ProblemDetails
            {
                Status = error.Status,
                Title = error.Status switch
                {
                    403 => "Access is denied.",
                    404 => "The requested resource was not found.",
                    409 => "The purchase order conflicts with current state.",
                    412 => "The comparison has changed. Reload it before retrying.",
                    422 => "Purchase order validation failed.",
                    428 => "A current comparison precondition is required.",
                    503 => "Purchase order storage is temporarily unavailable.",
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
public sealed record IssueOrderRequest([property: JsonRequired] Guid QuotationId, [property: JsonRequired] OrderLineRequest?[]? Items)
{
    internal IssueOrderInput ToInput() => new(QuotationId,
        Items?.Select(x => x is null ? null : new OrderLineInput(x.QuotationItemId, x.OrderedQuantity)).ToArray());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OrderLineRequest([property: JsonRequired] Guid QuotationItemId, [property: JsonRequired] string? OrderedQuantity);
