using BuildPro.Api.Authentication;
using BuildPro.Api.Suppliers;
using BuildPro.Application.Suppliers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, Authorize]
[Route("api/v1/suppliers")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class SuppliersController(ISupplierCatalogStore catalog) : ControllerBase
{
    private const string OwnProfilePath = "/api/v1/suppliers/me";
    private static readonly string[] ProfileFields = ["companyName"];
    private static readonly string[] LifecycleFields = ["expectedSupplierRevision"];
    private static readonly string[] CreateListingFields =
        ["materialId", "supplierProductCode", "availabilityStatus", "productDescription"];
    private static readonly string[] EditListingFields = ["supplierProductCode", "availabilityStatus", "productDescription"];

    [HttpGet("me"), SessionActivity]
    [ProducesResponseType<OwnSupplier>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> OwnProfile(CancellationToken ct) => Owner(async actor =>
    {
        SupplierHttp.CheckNoQuery(Request);
        return Versioned(await catalog.OwnProfileAsync(actor, ct));
    }, ct);

    [HttpPost("me"), SessionActivity]
    [ProducesResponseType<OwnSupplier>(201), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> CreateProfile(CancellationToken ct) => ProfileWrite(SupplierProfileOperation.Create, ct);

    [HttpPatch("me"), SessionActivity]
    [ProducesResponseType<OwnSupplier>(200), ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> RenameProfile(CancellationToken ct) => ProfileWrite(SupplierProfileOperation.Rename, ct);

    [HttpPost("me/activate"), SessionActivity]
    [ProducesResponseType<OwnSupplier>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Activate(CancellationToken ct) => Lifecycle(SupplierProfileOperation.Activate, ct);

    [HttpPost("me/deactivate"), SessionActivity]
    [ProducesResponseType<OwnSupplier>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Deactivate(CancellationToken ct) => Lifecycle(SupplierProfileOperation.Deactivate, ct);

    [HttpGet("me/materials"), SessionActivity]
    [ProducesResponseType<SupplierPage<OwnListing>>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> OwnListings(CancellationToken ct) => Owner(async actor =>
        Read(await catalog.OwnListingsAsync(actor, SupplierHttp.Query(Request), ct)), ct);

    [HttpGet("me/materials/{id}"), SessionActivity]
    [ProducesResponseType<OwnListing>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> OwnListing([FromRoute] string id, CancellationToken ct) => Owner(async actor =>
    {
        SupplierHttp.CheckNoQuery(Request);
        return Versioned(await catalog.OwnListingAsync(actor, SupplierHttp.PathId(id), ct));
    }, ct);

    [HttpPost("me/materials"), SessionActivity]
    [ProducesResponseType<OwnListing>(201), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> CreateListing(CancellationToken ct) => ListingWrite(null, ct);

    [HttpPatch("me/materials/{id}"), SessionActivity]
    [ProducesResponseType<OwnListing>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> EditListing([FromRoute] string id, CancellationToken ct) => ListingWrite(id, ct);

    [HttpGet, SessionActivity]
    [ProducesResponseType<SupplierPage<BuyerSupplier>>(200)]
    public Task<IActionResult> Directory(CancellationToken ct) => Buyer(async actor =>
        Read(await catalog.DirectoryAsync(actor, SupplierHttp.Query(Request), ct)), ct);

    [HttpGet("{id}"), SessionActivity]
    [ProducesResponseType<BuyerSupplier>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> BuyerProfile([FromRoute] string id, CancellationToken ct) => Buyer(async actor =>
    {
        SupplierHttp.CheckNoQuery(Request);
        return Read(await catalog.BuyerProfileAsync(actor, SupplierHttp.PathId(id), ct));
    }, ct);

    [HttpGet("{id}/materials"), SessionActivity]
    [ProducesResponseType<SupplierPage<BuyerListing>>(200), ProducesResponseType<ProblemDetails>(404)]
    public Task<IActionResult> BuyerListings([FromRoute] string id, CancellationToken ct) => Buyer(async actor =>
        Read(await catalog.BuyerListingsAsync(actor, SupplierHttp.PathId(id), SupplierHttp.Query(Request), ct)), ct);

    private Task<IActionResult> ProfileWrite(SupplierProfileOperation operation, CancellationToken ct) => Owner(async actor =>
    {
        SupplierHttp.CheckNoQuery(Request);
        var creating = operation == SupplierProfileOperation.Create;
        using var body = await SupplierHttp.ReadBodyAsync(Request, ProfileFields, requireField: !creating, ct);
        var name = SupplierHttp.StringField(body.RootElement, "companyName").Value;
        var condition = creating ? default : SupplierHttp.PatchCondition(Request);
        var result = await catalog.WriteProfileAsync(actor, new(operation, name, condition), ct);
        return Versioned(result, creating ? OwnProfilePath : null);
    }, ct);

    private Task<IActionResult> Lifecycle(SupplierProfileOperation operation, CancellationToken ct) => Owner(async actor =>
    {
        SupplierHttp.CheckNoQuery(Request);
        using var body = await SupplierHttp.ReadBodyAsync(Request, LifecycleFields, requireField: false, ct);
        var condition = SupplierHttp.LifecycleCondition(Request, body.RootElement);
        var result = await catalog.WriteProfileAsync(actor, new(operation, null, condition), ct);
        if (result.Error is null) Response.Headers.ContentLocation = OwnProfilePath;
        return Versioned(result);
    }, ct);

    private Task<IActionResult> ListingWrite(string? id, CancellationToken ct) => Owner(async actor =>
    {
        SupplierHttp.CheckNoQuery(Request);
        var creating = id is null;
        var listingId = id is null ? (Guid?)null : SupplierHttp.PathId(id);
        using var body = await SupplierHttp.ReadBodyAsync(Request, creating ? CreateListingFields : EditListingFields,
            requireField: !creating, ct);
        var root = body.RootElement;
        var materialId = creating ? SupplierHttp.ParseId(SupplierHttp.StringField(root, "materialId").Value) : null;
        var result = await catalog.WriteListingAsync(actor, new(listingId, materialId,
            SupplierHttp.StringField(root, "supplierProductCode", nullable: true),
            SupplierHttp.StringField(root, "availabilityStatus", nullable: true),
            SupplierHttp.StringField(root, "productDescription", nullable: true),
            creating ? default : SupplierHttp.PatchCondition(Request)), ct);
        var location = creating && result.Value is { } version
            ? $"{OwnProfilePath}/materials/{version.Value.SupplierMaterialId:D}" : null;
        return Versioned(result, location);
    }, ct);

    private Task<IActionResult> Owner(Func<SupplierActor, Task<IActionResult>> action, CancellationToken ct) =>
        Execute(SupplierAudience.Owner, action, ct);

    private Task<IActionResult> Buyer(Func<SupplierActor, Task<IActionResult>> action, CancellationToken ct) =>
        Execute(SupplierAudience.Buyer, action, ct);

    private async Task<IActionResult> Execute(SupplierAudience audience, Func<SupplierActor, Task<IActionResult>> action,
        CancellationToken ct)
    {
        var actor = SupplierHttp.Actor(User);
        var access = await catalog.CheckAccessAsync(actor, audience, ct);
        if (access.Error is { } error) return SupplierHttp.Problem(HttpContext, error);
        try
        {
            return await action(actor);
        }
        catch (SupplierRequestException exception)
        {
            return SupplierHttp.Problem(HttpContext, exception.Status, exception.Code, exception.Field);
        }
    }

    private IActionResult Read<T>(SupplierResult<T> result) =>
        result.Error is { } error ? SupplierHttp.Problem(HttpContext, error) : Ok(result.Value);

    private IActionResult Versioned<T>(SupplierResult<SupplierVersion<T>> result, string? location = null)
    {
        if (result.Error is { } error) return SupplierHttp.Problem(HttpContext, error);
        var version = result.Value!;
        SupplierHttp.SetETag(Response, version.Revision);
        return location is null ? Ok(version.Value) : Created(location, version.Value);
    }
}
