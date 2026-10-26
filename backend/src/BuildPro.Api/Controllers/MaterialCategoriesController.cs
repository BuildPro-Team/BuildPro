using BuildPro.Api.Authentication;
using BuildPro.Api.Materials;
using BuildPro.Application.Materials;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController]
[MaterialCatalogApi]
[Authorize(Policy = MaterialCatalogAuthorization.ReadPolicy)]
[Route("api/v1/material-categories")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
public sealed class MaterialCategoriesController(MaterialCatalogService catalog) : ControllerBase
{
    [HttpGet("{categoryId}")]
    [SessionActivity]
    [ProducesResponseType<MaterialCategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MaterialCategoryResponse>> GetById(Guid categoryId, CancellationToken cancellationToken)
    {
        var result = await catalog.GetCategoryAsync(categoryId, cancellationToken);
        if (!result.IsSuccess) return MaterialCatalogHttp.Result(this, MaterialCatalogResult<MaterialCategoryResponse>.Failure(result.Error!));
        MaterialCatalogHttp.ETag(Response, result.Value!.Revision);
        return MaterialCategoryResponse.From(result.Value.Value);
    }

    [HttpGet]
    [SessionActivity]
    [ProducesResponseType<PageEnvelope<MaterialCategoryResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PageEnvelope<MaterialCategoryResponse>>> Get(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = MaterialCatalogService.DefaultPageSize,
        [FromQuery] string? sort = "name",
        [FromQuery] string? direction = "asc",
        CancellationToken cancellationToken = default)
    {
        var result = await catalog.GetCategoriesAsync(search, page, pageSize, sort, direction, cancellationToken);
        if (!result.IsSuccess)
        {
            return MaterialCatalogHttp.Result(this,
                MaterialCatalogResult<PageEnvelope<MaterialCategoryResponse>>.Failure(result.Error!));
        }

        var value = result.Value!;
        return new PageEnvelope<MaterialCategoryResponse>(
            value.Data.Select(MaterialCategoryResponse.From).ToArray(),
            PageResponse.From(value.Page));
    }

    [HttpPost]
    [Authorize(Policy = MaterialCatalogAuthorization.ManagePolicy)]
    [SessionActivity]
    [Consumes("application/json")]
    [MaterialCatalogBodyLimit(16 * 1024)]
    [ProducesResponseType<MaterialCategoryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MaterialCategoryResponse>> Create(
        [FromBody] CreateMaterialCategoryRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await catalog.CreateCategoryAsync(
            MaterialCatalogHttp.Actor(User),
            request?.Name,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MaterialCatalogHttp.Result(this,
                MaterialCatalogResult<MaterialCategoryResponse>.Failure(result.Error!));
        }

        var response = MaterialCategoryResponse.From(result.Value!.Value);
        MaterialCatalogHttp.ETag(Response, result.Value.Revision);
        return Created($"/api/v1/material-categories/{response.MaterialCategoryId}", response);
    }

    [HttpPatch("{categoryId}")]
    [Authorize(Policy = MaterialCatalogAuthorization.ManagePolicy)]
    [SessionActivity, Consumes("application/json"), MaterialCatalogBodyLimit(16 * 1024)]
    [ProducesResponseType<MaterialCategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult<MaterialCategoryResponse>> Patch(Guid categoryId, [FromBody] PatchMaterialCategoryRequest? request, CancellationToken cancellationToken)
    {
        var condition = MaterialCatalogHttp.IfMatch(Request, "mc-v1");
        if (!condition.IsSuccess) return MaterialCatalogHttp.Result(this, MaterialCatalogResult<MaterialCategoryResponse>.Failure(condition.Error!));
        var result = await catalog.UpdateCategoryAsync(MaterialCatalogHttp.Actor(User), categoryId, condition.Value!, new(request?.HasName == true, request?.Name), cancellationToken);
        if (!result.IsSuccess) return MaterialCatalogHttp.Result(this, MaterialCatalogResult<MaterialCategoryResponse>.Failure(result.Error!));
        MaterialCatalogHttp.ETag(Response, result.Value!.Revision);
        return MaterialCategoryResponse.From(result.Value.Value);
    }
}
