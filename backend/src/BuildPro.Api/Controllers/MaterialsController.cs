using BuildPro.Api.Authentication;
using BuildPro.Api.Materials;
using BuildPro.Application.Materials;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController]
[MaterialCatalogApi]
[Authorize(Policy = MaterialCatalogAuthorization.ReadPolicy)]
[Route("api/v1/materials")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
public sealed class MaterialsController(MaterialCatalogService catalog) : ControllerBase
{
    [HttpGet]
    [SessionActivity]
    [ProducesResponseType<PageEnvelope<MaterialResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PageEnvelope<MaterialResponse>>> Get(
        [FromQuery] string? search = null,
        [FromQuery] Guid? materialCategoryId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = MaterialCatalogService.DefaultPageSize,
        [FromQuery] string? sort = "name",
        [FromQuery] string? direction = "asc",
        CancellationToken cancellationToken = default)
    {
        var result = await catalog.GetMaterialsAsync(search, materialCategoryId, page, pageSize, sort, direction,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MaterialCatalogHttp.Result(this,
                MaterialCatalogResult<PageEnvelope<MaterialResponse>>.Failure(result.Error!));
        }

        var value = result.Value!;
        return new PageEnvelope<MaterialResponse>(
            value.Data.Select(MaterialResponse.From).ToArray(),
            PageResponse.From(value.Page));
    }

    [HttpGet("{materialId}")]
    [SessionActivity]
    [ProducesResponseType<MaterialResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MaterialResponse>> GetById(
        Guid materialId,
        CancellationToken cancellationToken)
    {
        var result = await catalog.GetMaterialAsync(materialId, cancellationToken);
        if (!result.IsSuccess)
        {
            return MaterialCatalogHttp.Result(this,
                MaterialCatalogResult<MaterialResponse>.Failure(result.Error!));
        }

        return MaterialResponse.From(result.Value!);
    }

    [HttpPost]
    [Authorize(Policy = MaterialCatalogAuthorization.ManagePolicy)]
    [SessionActivity]
    [Consumes("application/json")]
    [MaterialCatalogBodyLimit(16 * 1024)]
    [ProducesResponseType<MaterialResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MaterialResponse>> Create(
        [FromBody] CreateMaterialRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await catalog.CreateMaterialAsync(
            MaterialCatalogHttp.Actor(User),
            request?.MaterialCategoryId,
            request?.Name,
            request?.DefaultUnit,
            request?.Specification,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MaterialCatalogHttp.Result(this,
                MaterialCatalogResult<MaterialResponse>.Failure(result.Error!));
        }

        var response = MaterialResponse.From(result.Value!);
        return Created($"/api/v1/materials/{response.MaterialId}", response);
    }
}
