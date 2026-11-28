using System.Security.Claims;
using System.Text.Json.Serialization;
using BuildPro.Api.Authentication;
using BuildPro.Api.Deliveries;
using BuildPro.Application.Deliveries;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, DeliveryApi, Authorize, Route("api/v1")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class DeliveriesController(IDeliveryStore store) : ControllerBase
{
    private const string Buyers = RoleCodes.Manager + "," + RoleCodes.ProcurementOfficer + "," + RoleCodes.SiteEngineer;
    private const int BodyLimit = 64 * 1024;

    [HttpGet("deliveries"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<RfqPage<ShipmentSummary>>(200)]
    public Task<IActionResult> BuyerList(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        List(false, page, pageSize, ct);

    [HttpGet("supplier/deliveries"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<RfqPage<ShipmentSummary>>(200)]
    public Task<IActionResult> SupplierList(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        List(true, page, pageSize, ct);

    [HttpGet("deliveries/{deliveryId}"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<ShipmentDetail>(200)]
    public Task<IActionResult> BuyerDetail(Guid deliveryId, CancellationToken ct) =>
        Handle(async () => Versioned(await store.DetailAsync(Actor, false, deliveryId, ct)));

    [HttpGet("supplier/deliveries/{deliveryId}"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<ShipmentDetail>(200)]
    public Task<IActionResult> SupplierDetail(Guid deliveryId, CancellationToken ct) =>
        Handle(async () => Versioned(await store.DetailAsync(Actor, true, deliveryId, ct)));

    [HttpGet("purchase-orders/{orderId}/deliveries"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<FulfillmentView>(200)]
    public Task<IActionResult> BuyerFulfillment(Guid orderId, CancellationToken ct) =>
        Handle(async () => Versioned(await store.FulfillmentAsync(Actor, false, orderId, ct)));

    [HttpGet("supplier/purchase-orders/{orderId}/deliveries"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<FulfillmentView>(200)]
    public Task<IActionResult> SupplierFulfillment(Guid orderId, CancellationToken ct) =>
        Handle(async () => Versioned(await store.FulfillmentAsync(Actor, true, orderId, ct)));

    [HttpPost("supplier/purchase-orders/{orderId}/deliveries"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [RequestSizeLimit(BodyLimit), ProducesResponseType<ShipmentDetail>(201)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Create(Guid orderId, ShipmentRequest request, CancellationToken ct) => Handle(async () =>
    {
        var result = await store.CreateAsync(Actor, orderId, IfMatch, new(request.ExpectedDeliveryDate,
            request.Items?.Select(x => x is null ? null : new ShipmentLineInput(x.PurchaseOrderItemId, x.ShippedQuantity)).ToArray()), ct);
        SetTag(result.Revision);
        return Created($"/api/v1/supplier/deliveries/{result.Detail.Shipment.DeliveryId}", result.Detail);
    });

    [HttpPut("supplier/deliveries/{deliveryId}/expected-date"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [RequestSizeLimit(BodyLimit), ProducesResponseType<ShipmentDetail>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> ExpectedDate(Guid deliveryId, ExpectedDateRequest request, CancellationToken ct) =>
        Handle(async () => Versioned(await store.UpdateAsync(Actor, deliveryId, IfMatch, LogisticsAction.ExpectedDate, request.ExpectedDeliveryDate, ct)));

    [HttpPost("supplier/deliveries/{deliveryId}/dispatch"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<ShipmentDetail>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Dispatch(Guid deliveryId, CancellationToken ct) => Command(deliveryId, LogisticsAction.Dispatch, ct);

    [HttpPost("supplier/deliveries/{deliveryId}/deliver"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<ShipmentDetail>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Arrive(Guid deliveryId, CancellationToken ct) => Command(deliveryId, LogisticsAction.Arrival, ct);

    [HttpPost("deliveries/{deliveryId}/items/{itemId}/receive"), SessionActivity, Authorize(Roles = RoleCodes.SiteEngineer)]
    [RequestSizeLimit(BodyLimit), ProducesResponseType<ShipmentDetail>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Receive(Guid deliveryId, Guid itemId, ReceiveRequest request, CancellationToken ct) =>
        Handle(async () => Versioned(await store.ReceiveAsync(Actor, deliveryId, itemId, IfMatch,
            new(request.ReceivedQuantity, request.AcceptedQuantity, request.Discrepancies?
                .Select(x => x is null ? null : new DiscrepancyInput(x.Type, x.AffectedQuantity, x.Description)).ToArray()), ct)));

    private Task<IActionResult> Command(Guid deliveryId, LogisticsAction action, CancellationToken ct) => Handle(async () =>
    {
        if (Request.ContentLength > 0 || await Request.Body.ReadAsync(new byte[1], ct) != 0)
            throw new DeliveryError(400, "DELIVERY_INVALID_REQUEST");
        return Versioned(await store.UpdateAsync(Actor, deliveryId, IfMatch, action, null, ct));
    });

    private Task<IActionResult> List(bool supplier, int page, int pageSize, CancellationToken ct) => Handle(async () =>
    {
        if (Request.Query.Any(field => field.Key is not ("page" or "pageSize") || field.Value.Count != 1))
            throw new DeliveryError(400, "DELIVERY_INVALID_PAGE");
        return Ok(await store.ListAsync(Actor, supplier, page, pageSize, ct));
    });

    private RfqActor Actor => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var org) ? org : null);
    private string? IfMatch => Request.Headers.TryGetValue("If-Match", out var value) ? value.ToString() : null;
    private void SetTag(string revision) => Response.Headers.ETag = $"\"{revision}\"";

    private IActionResult Versioned<T>(VersionedDelivery<T> result)
    {
        SetTag(result.Revision);
        return Ok(result.Detail);
    }

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (DeliveryError error)
        {
            var problem = new ProblemDetails
            {
                Status = error.Status,
                Title = error.Status switch
                {
                    403 => "Access is denied.",
                    404 => "The requested resource was not found.",
                    409 => "The delivery conflicts with current state.",
                    412 => "Delivery information has changed. Reload before retrying.",
                    422 => "Delivery validation failed.",
                    428 => "A current delivery precondition is required.",
                    503 => "Delivery storage is temporarily unavailable.",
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
public sealed record ShipmentRequest(DateOnly? ExpectedDeliveryDate, [property: JsonRequired] ShipmentLineRequest?[]? Items);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipmentLineRequest([property: JsonRequired] Guid PurchaseOrderItemId, [property: JsonRequired] string? ShippedQuantity);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExpectedDateRequest([property: JsonRequired] DateOnly? ExpectedDeliveryDate);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReceiveRequest([property: JsonRequired] string? ReceivedQuantity, [property: JsonRequired] string? AcceptedQuantity,
    DiscrepancyRequest?[]? Discrepancies);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DiscrepancyRequest([property: JsonRequired] string? Type, [property: JsonRequired] string? AffectedQuantity, string? Description);
