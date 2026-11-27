using System.Security.Claims;
using System.Text.Json.Serialization;
using BuildPro.Api.Authentication;
using BuildPro.Api.Quotations;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, QuotationApi, Authorize, Route("api/v1")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class QuotationsController(IQuotationStore store) : ControllerBase
{
    private const string Buyers = RoleCodes.ProcurementOfficer + "," + RoleCodes.Manager;

    [HttpGet("supplier/rfqs/{rfqId}/quotations"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<SupplierQuotationWorkspace>(200)]
    public Task<IActionResult> SupplierWorkspace(Guid rfqId, CancellationToken ct) =>
        Handle(async () => Ok(await store.SupplierWorkspaceAsync(Actor, rfqId, ct)));

    [HttpPost("supplier/rfqs/{rfqId}/quotations"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [RequestSizeLimit(64 * 1024), ProducesResponseType<SupplierQuotation>(201)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Create(Guid rfqId, [FromBody] QuotationDraftRequest input, CancellationToken ct) =>
        Handle(async () => Versioned(await store.CreateAsync(Actor, rfqId, input.ToInput(), ct), true));

    [HttpGet("supplier/quotations/{quotationId}"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<SupplierQuotation>(200)]
    public Task<IActionResult> SupplierDetail(Guid quotationId, CancellationToken ct) =>
        Handle(async () => Versioned(await store.SupplierDetailAsync(Actor, quotationId, ct)));

    [HttpPut("supplier/quotations/{quotationId}"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [RequestSizeLimit(64 * 1024), ProducesResponseType<SupplierQuotation>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413)]
    [ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Replace(Guid quotationId, [FromBody] QuotationDraftRequest input, CancellationToken ct) =>
        Handle(async () => Versioned(await store.ReplaceAsync(Actor, quotationId, IfMatch, input.ToInput(), ct)));

    [HttpPost("supplier/quotations/{quotationId}/submit"), SessionActivity, Authorize(Roles = RoleCodes.Supplier)]
    [ProducesResponseType<SupplierQuotation>(200)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Submit(Guid quotationId, CancellationToken ct) => Handle(async () =>
    {
        if (Request.ContentLength > 0 || await Request.Body.ReadAsync(new byte[1], ct) != 0)
            throw new QuotationError(400, "QUOTATION_INVALID_REQUEST");
        return Versioned(await store.SubmitAsync(Actor, quotationId, IfMatch, ct));
    });

    [HttpGet("rfqs/{rfqId}/quotations"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<BuyerQuotationPage>(200)]
    public Task<IActionResult> BuyerList(Guid rfqId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
        Handle(async () =>
        {
            if (Request.Query.Any(field => field.Key is not ("page" or "pageSize") || field.Value.Count != 1))
                throw new QuotationError(400, "QUOTATION_INVALID_PAGE");
            return Ok(await store.BuyerListAsync(Actor, rfqId, page, pageSize, ct));
        });

    [HttpGet("quotations/{quotationId}"), SessionActivity, Authorize(Roles = Buyers)]
    [ProducesResponseType<BuyerQuotation>(200)]
    public Task<IActionResult> BuyerDetail(Guid quotationId, CancellationToken ct) =>
        Handle(async () => Ok(await store.BuyerDetailAsync(Actor, quotationId, ct)));

    private RfqActor Actor => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organization) ? organization : null);
    private string? IfMatch => Request.Headers.TryGetValue("If-Match", out var value) ? value.ToString() : null;

    private IActionResult Versioned(VersionedQuotation result, bool created = false)
    {
        Response.Headers.ETag = $"\"{result.Revision}\"";
        return created ? Created($"/api/v1/supplier/quotations/{result.Detail.QuotationId}", result.Detail) : Ok(result.Detail);
    }

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (QuotationError error)
        {
            var problem = new ProblemDetails
            {
                Status = error.Status,
                Title = error.Status switch
                {
                    403 => "Access is denied.",
                    404 => "The requested resource was not found.",
                    409 => "The quotation request conflicts with current state.",
                    412 => "The quotation has changed. Reload it before retrying.",
                    422 => "Quotation validation failed.",
                    428 => "A current quotation precondition is required.",
                    503 => "Quotation storage is temporarily unavailable.",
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
public sealed record QuotationDraftRequest([property: JsonRequired] string? CurrencyCode,
    string? PaymentTerms, [property: JsonRequired] QuotationLineRequest?[]? Items)
{
    internal QuotationDraftInput ToInput() => new(CurrencyCode, PaymentTerms,
        Items?.Select(item => item is null ? null : new QuotationLineInput(item.RfqItemId, item.OfferedQuantity,
            item.UnitPrice, item.EstimatedDeliveryDays)).ToArray());
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuotationLineRequest([property: JsonRequired] Guid RfqItemId,
    [property: JsonRequired] string? OfferedQuantity, [property: JsonRequired] string? UnitPrice, int? EstimatedDeliveryDays);
