using System.Data.Common;
using System.Security.Claims;
using BuildPro.Api.Authentication;
using BuildPro.Application.Images;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Api.Controllers;

[ApiController, Authorize, Route("api/v1/images/{kind}/{id:guid}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ImagesController(RecordImages images) : ControllerBase
{
    [HttpGet("status"), SessionActivity, ProducesResponseType<ImageStatus>(200)]
    public Task<IActionResult> Status(string kind, Guid id, CancellationToken ct) => Execute(async () =>
        Ok(await images.StatusAsync(Actor(), Target(kind, id), ct)));

    [HttpGet]
    public Task<IActionResult> Get(string kind, Guid id, CancellationToken ct) =>
        Execute(() => ReadImage(Target(kind, id), ct));

    [HttpGet("/api/v1/images/supplier-products/{supplierId:guid}/materials/{materialId:guid}/status"), SessionActivity]
    public Task<IActionResult> BuyerStatus(Guid supplierId, Guid materialId, CancellationToken ct) => Execute(async () =>
        Ok(await images.StatusAsync(Actor(), new(ImageOwner.SupplierProduct, materialId, supplierId), ct)));

    [HttpGet("/api/v1/images/supplier-products/{supplierId:guid}/materials/{materialId:guid}")]
    public Task<IActionResult> BuyerImage(Guid supplierId, Guid materialId, CancellationToken ct) =>
        Execute(() => ReadImage(new(ImageOwner.SupplierProduct, materialId, supplierId), ct));

    private async Task<IActionResult> ReadImage(ImageTarget target, CancellationToken ct)
    {
        var image = await images.OpenAsync(Actor(), target, ct);
        Response.Headers.ETag = image.Revision;
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Content, image.ContentType);
    }

    [HttpPut, SessionActivity, RequestSizeLimit(ImageLimits.MaxBytes), ProducesResponseType<ImageStatus>(200)]
    public Task<IActionResult> Upload(string kind, Guid id, CancellationToken ct) => Execute(async () =>
    {
        if (Request.ContentLength > ImageLimits.MaxBytes) throw ImageFailure.TooLarge();
        var contentType = Request.ContentType;
        if (contentType is not ("image/jpeg" or "image/png")) throw new ImageFailure(415, "IMAGE_TYPE_UNSUPPORTED");
        return Ok(await images.ReplaceAsync(Actor(), Target(kind, id), Revision(), Request.Body, contentType, ct));
    });

    [HttpDelete, SessionActivity, ProducesResponseType<ImageStatus>(200)]
    public Task<IActionResult> Remove(string kind, Guid id, CancellationToken ct) => Execute(async () =>
        Ok(await images.RemoveAsync(Actor(), Target(kind, id), Revision(), ct)));

    private string Revision()
    {
        if (!Request.Headers.TryGetValue("If-Match", out var values)) throw new ImageFailure(428, "IMAGE_REVISION_REQUIRED");
        var revision = values.Count == 1 ? values[0] : null;
        if (ImageLimits.ValidRevision(revision)) return revision!;
        throw new ImageFailure(400, "IMAGE_REVISION_INVALID");
    }

    private ImageActor Actor() => new(Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(User.FindFirstValue("organization_id"), out var organization) ? organization : null);

    private static ImageTarget Target(string kind, Guid id) => new(kind switch
    {
        "projects" => ImageOwner.Project,
        "materials" => ImageOwner.Material,
        "supplier-products" => ImageOwner.SupplierProduct,
        "organizations" => ImageOwner.Organization,
        "avatars" => ImageOwner.Avatar,
        _ => throw ImageFailure.Missing()
    }, id);

    private async Task<IActionResult> Execute(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (ImageFailure failure) { return Failure(failure.Status, failure.Code); }
        catch (BadHttpRequestException failure) when (failure.StatusCode == 413) { return Failure(413, "IMAGE_TOO_LARGE"); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or DbException or DbUpdateException or TimeoutException)
        { return Failure(503, "IMAGE_STORAGE_UNAVAILABLE"); }
    }

    private IActionResult Failure(int status, string code) => Problem(statusCode: status, title: "Image operation failed.",
        extensions: new Dictionary<string, object?> { ["code"] = code, ["requestId"] = HttpContext.TraceIdentifier });
}

/// <summary>Keep the proposed SEC-11 routes out of the published API until approval is recorded.</summary>
public sealed class RecordImagePublicationGate : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        var controller = feature.Controllers.SingleOrDefault(type => type.AsType() == typeof(ImagesController));
        if (controller is not null) feature.Controllers.Remove(controller);
    }
}
