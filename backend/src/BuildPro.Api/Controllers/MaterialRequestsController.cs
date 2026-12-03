using BuildPro.Api.Authentication;
using BuildPro.Api.MaterialRequests;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.MaterialRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, MaterialRequestApi]
[Authorize(Policy = MaterialRequestAuthorization.Read)]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class MaterialRequestsController(MaterialRequestService requests) : ControllerBase
{
    [HttpGet("api/v1/projects/{projectId}/material-requests"), SessionActivity]
    [ProducesResponseType<MaterialRequestPageResponse>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<MaterialRequestPageResponse>> List(Guid projectId, [FromQuery] string? status = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = MaterialRequestService.DefaultPageSize, CancellationToken ct = default)
    {
        var result = await requests.ListAsync(MaterialRequestHttp.Actor(User), projectId, new(page, pageSize, status), ct);
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        return new MaterialRequestPageResponse(result.Value!.Data.Select(MaterialRequestSummaryResponse.From).ToArray(), result.Value.Page);
    }

    [HttpPost("api/v1/projects/{projectId}/material-requests"), SessionActivity, MaterialRequestBody("requiredDate", "taskId")]
    [MaterialRequestWrite(MaterialRequestWriteScope.Project, Conditional = false)]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(201), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public async Task<ActionResult<MaterialRequestResponse>> Create(Guid projectId, [FromBody] CreateMaterialRequestRequest? request, CancellationToken ct)
    {
        var result = await requests.CreateAsync(MaterialRequestHttp.Actor(User), projectId, request?.RequiredDate, request?.TaskId, ct);
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        MaterialRequestHttp.ETag(Response, result.Value!.Revision);
        return Created($"/api/v1/material-requests/{result.Value.Value.MaterialRequestId}", MaterialRequestResponse.From(result.Value.Value));
    }

    [HttpGet("api/v1/material-requests/{requestId}"), SessionActivity]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<MaterialRequestResponse>> Detail(Guid requestId, CancellationToken ct)
    {
        var result = await requests.DetailAsync(MaterialRequestHttp.Actor(User), requestId, ct);
        return Versioned(result);
    }

    [HttpPatch("api/v1/material-requests/{requestId}"), SessionActivity, MaterialRequestBody("requiredDate", "taskId", RequireAny = true)]
    [MaterialRequestWrite(MaterialRequestWriteScope.Request)]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> UpdateHeader(Guid requestId, [FromBody] UpdateMaterialRequestRequest? request, CancellationToken ct)
    {
        var present = MaterialRequestBodyAttribute.Present(HttpContext);
        return Versioned(await requests.UpdateHeaderAsync(MaterialRequestHttp.Actor(User), requestId, Revision,
            request?.RequiredDate, present.Contains("requiredDate"), request?.TaskId, present.Contains("taskId"), ct));
    }

    [HttpPost("api/v1/material-requests/{requestId}/items"), SessionActivity, MaterialRequestWrite(MaterialRequestWriteScope.Request)]
    [MaterialRequestBody("materialId", "requestedQuantity", "specification", Required = ["materialId", "requestedQuantity"])]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(201), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> AddItem(Guid requestId, [FromBody] AddMaterialRequestItemRequest? request, CancellationToken ct)
    {
        var result = await requests.AddItemAsync(MaterialRequestHttp.Actor(User), requestId, Revision,
            request?.MaterialId, request?.RequestedQuantity, request?.Specification, ct);
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        MaterialRequestHttp.ETag(Response, result.Value!.Revision);
        var materialId = Guid.Parse(request!.MaterialId!);
        var item = result.Value.Value.Items.Single(x => x.MaterialId == materialId);
        return Created($"/api/v1/material-request-items/{item.MaterialRequestItemId}", MaterialRequestResponse.From(result.Value.Value));
    }

    [HttpPatch("api/v1/material-request-items/{itemId}"), SessionActivity, MaterialRequestWrite(MaterialRequestWriteScope.Item)]
    [MaterialRequestBody("requestedQuantity", "specification", RequireAny = true)]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> ChangeItem(Guid itemId, [FromBody] ChangeMaterialRequestItemRequest? request, CancellationToken ct)
    {
        var present = MaterialRequestBodyAttribute.Present(HttpContext);
        return Versioned(await requests.ChangeItemAsync(MaterialRequestHttp.Actor(User), itemId, Revision,
            present.Contains("requestedQuantity"), request?.RequestedQuantity, present.Contains("specification"), request?.Specification, ct));
    }

    [HttpDelete("api/v1/material-request-items/{itemId}"), SessionActivity, MaterialRequestWrite(MaterialRequestWriteScope.Item)]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> RemoveItem(Guid itemId, CancellationToken ct)
    {
        if (await Request.Body.ReadAsync(new byte[1], ct) != 0) return MaterialRequestHttp.Problem(HttpContext, 400, MaterialRequestCodes.InvalidRequest);
        return Versioned(await requests.RemoveItemAsync(MaterialRequestHttp.Actor(User), itemId, Revision, ct));
    }

    [HttpPost("api/v1/material-requests/{requestId}/submit"), SessionActivity, MaterialRequestWrite(MaterialRequestWriteScope.Request)]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> Submit(Guid requestId, CancellationToken ct)
    {
        if (await Request.Body.ReadAsync(new byte[1], ct) != 0) return MaterialRequestHttp.Problem(HttpContext, 400, MaterialRequestCodes.InvalidRequest);
        return Versioned(await requests.SubmitAsync(MaterialRequestHttp.Actor(User), requestId, Revision, ct));
    }

    [HttpPost("api/v1/material-requests/{requestId}/approve"), SessionActivity, MaterialRequestDecisionBody]
    [MaterialRequestWrite(MaterialRequestWriteScope.Decision), Authorize(Policy = MaterialRequestAuthorization.Decide)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<ActionResult<MaterialRequestResponse>> Approve(Guid requestId, [FromBody] MaterialRequestDecisionRequest request, CancellationToken ct) =>
        Decide(requestId, MaterialRequestDecisionKind.Approved, request, ct);

    [HttpPost("api/v1/material-requests/{requestId}/reject"), SessionActivity, MaterialRequestDecisionBody]
    [MaterialRequestWrite(MaterialRequestWriteScope.Decision), Authorize(Policy = MaterialRequestAuthorization.Decide)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<ActionResult<MaterialRequestResponse>> Reject(Guid requestId, [FromBody] MaterialRequestDecisionRequest request, CancellationToken ct) =>
        Decide(requestId, MaterialRequestDecisionKind.Rejected, request, ct);

    [HttpPost("api/v1/material-requests/{requestId}/request-modification"), SessionActivity, MaterialRequestDecisionBody]
    [MaterialRequestWrite(MaterialRequestWriteScope.Decision), Authorize(Policy = MaterialRequestAuthorization.Decide)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<ActionResult<MaterialRequestResponse>> RequestModification(Guid requestId, [FromBody] MaterialRequestDecisionRequest request, CancellationToken ct) =>
        Decide(requestId, MaterialRequestDecisionKind.ModificationRequested, request, ct);

    [HttpGet("api/v1/material-requests/{requestId}/decisions"), SessionActivity]
    [ProducesResponseType<MaterialRequestDecisionPageResponse>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<MaterialRequestDecisionPageResponse>> History(Guid requestId, [FromQuery] int page = 1,
        [FromQuery] int pageSize = MaterialRequestService.DefaultPageSize, CancellationToken ct = default)
    {
        var result = await requests.HistoryAsync(MaterialRequestHttp.Actor(User), requestId, page, pageSize, ct);
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        return MaterialRequestDecisionPageResponse.From(result.Value!);
    }

    private async Task<ActionResult<MaterialRequestResponse>> Decide(Guid requestId, MaterialRequestDecisionKind kind,
        MaterialRequestDecisionRequest request, CancellationToken ct) =>
        Versioned(await requests.DecideAsync(MaterialRequestHttp.Actor(User), requestId, Revision, kind, request.Comments, ct));

    // Verified by MaterialRequestWriteAttribute after scope checks and before any body handling.
    private string Revision => MaterialRequestWriteAttribute.Revision(HttpContext);

    private ActionResult<MaterialRequestResponse> Versioned(MaterialRequestOutcome<VersionedMaterialRequest> result)
    {
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        MaterialRequestHttp.ETag(Response, result.Value!.Revision);
        return MaterialRequestResponse.From(result.Value.Value);
    }
}
