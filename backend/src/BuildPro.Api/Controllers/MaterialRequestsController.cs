using BuildPro.Api.Authentication;
using BuildPro.Api.MaterialRequests;
using BuildPro.Application.MaterialRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

// Issue #34: draft, lines, submit and read. Manager decisions (approve/reject/request-modification)
// belong to Issue #35 and are intentionally absent; there is no status PATCH.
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
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(201), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public async Task<ActionResult<MaterialRequestResponse>> Create(Guid projectId, [FromBody] CreateMaterialRequestRequest? request, CancellationToken ct)
    {
        var result = await requests.CreateAsync(MaterialRequestHttp.Actor(User), projectId, request?.RequiredDate, request?.TaskId is not null, ct);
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

    [HttpPatch("api/v1/material-requests/{requestId}"), SessionActivity, MaterialRequestBody("requiredDate", Required = ["requiredDate"])]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> UpdateHeader(Guid requestId, [FromBody] UpdateMaterialRequestRequest? request, CancellationToken ct)
    {
        var condition = MaterialRequestHttp.IfMatch(Request);
        if (condition.Error is not null) return condition.Error;
        return Versioned(await requests.UpdateHeaderAsync(MaterialRequestHttp.Actor(User), requestId, condition.Revision!, request?.RequiredDate, ct));
    }

    [HttpPost("api/v1/material-requests/{requestId}/items"), SessionActivity]
    [MaterialRequestBody("materialId", "requestedQuantity", "specification", Required = ["materialId", "requestedQuantity"])]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(201), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> AddItem(Guid requestId, [FromBody] AddMaterialRequestItemRequest? request, CancellationToken ct)
    {
        var condition = MaterialRequestHttp.IfMatch(Request);
        if (condition.Error is not null) return condition.Error;
        var result = await requests.AddItemAsync(MaterialRequestHttp.Actor(User), requestId, condition.Revision!,
            request?.MaterialId, request?.RequestedQuantity, request?.Specification, ct);
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        MaterialRequestHttp.ETag(Response, result.Value!.Revision);
        var materialId = Guid.Parse(request!.MaterialId!);
        var item = result.Value.Value.Items.Single(x => x.MaterialId == materialId);
        return Created($"/api/v1/material-request-items/{item.MaterialRequestItemId}", MaterialRequestResponse.From(result.Value.Value));
    }

    [HttpPatch("api/v1/material-request-items/{itemId}"), SessionActivity]
    [MaterialRequestBody("requestedQuantity", "specification", RequireAny = true)]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> ChangeItem(Guid itemId, [FromBody] ChangeMaterialRequestItemRequest? request, CancellationToken ct)
    {
        var condition = MaterialRequestHttp.IfMatch(Request);
        if (condition.Error is not null) return condition.Error;
        var present = MaterialRequestBodyAttribute.Present(HttpContext);
        return Versioned(await requests.ChangeItemAsync(MaterialRequestHttp.Actor(User), itemId, condition.Revision!,
            present.Contains("requestedQuantity"), request?.RequestedQuantity, present.Contains("specification"), request?.Specification, ct));
    }

    [HttpDelete("api/v1/material-request-items/{itemId}"), SessionActivity]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> RemoveItem(Guid itemId, CancellationToken ct)
    {
        if (await Request.Body.ReadAsync(new byte[1], ct) != 0) return MaterialRequestHttp.Problem(HttpContext, 400, MaterialRequestCodes.InvalidRequest);
        var condition = MaterialRequestHttp.IfMatch(Request);
        if (condition.Error is not null) return condition.Error;
        return Versioned(await requests.RemoveItemAsync(MaterialRequestHttp.Actor(User), itemId, condition.Revision!, ct));
    }

    [HttpPost("api/v1/material-requests/{requestId}/submit"), SessionActivity]
    [Authorize(Policy = MaterialRequestAuthorization.Write)]
    [ProducesResponseType<MaterialRequestResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<MaterialRequestResponse>> Submit(Guid requestId, CancellationToken ct)
    {
        if (await Request.Body.ReadAsync(new byte[1], ct) != 0) return MaterialRequestHttp.Problem(HttpContext, 400, MaterialRequestCodes.InvalidRequest);
        var condition = MaterialRequestHttp.IfMatch(Request);
        if (condition.Error is not null) return condition.Error;
        return Versioned(await requests.SubmitAsync(MaterialRequestHttp.Actor(User), requestId, condition.Revision!, ct));
    }

    private ActionResult<MaterialRequestResponse> Versioned(MaterialRequestOutcome<VersionedMaterialRequest> result)
    {
        if (!result.IsSuccess) return MaterialRequestHttp.Error(HttpContext, result.Error!);
        MaterialRequestHttp.ETag(Response, result.Value!.Revision);
        return MaterialRequestResponse.From(result.Value.Value);
    }
}
