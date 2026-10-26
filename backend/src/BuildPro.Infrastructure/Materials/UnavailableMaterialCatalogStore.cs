using BuildPro.Application.Materials;
using BuildPro.Domain.Materials;

namespace BuildPro.Infrastructure.Materials;

public sealed class UnavailableMaterialCatalogStore : IMaterialCatalogStore
{
    public Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(
        MaterialCategoryQuery query,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<PagedResult<MaterialCategoryView>>());

    public Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(
        MaterialQuery query,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<PagedResult<MaterialView>>());

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<VersionedCatalogResource<MaterialCategoryView>>());

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> GetMaterialAsync(
        Guid materialId,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<VersionedCatalogResource<MaterialView>>());

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> CreateCategoryAsync(
        MaterialCatalogActor actor,
        MaterialCategory category,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<VersionedCatalogResource<MaterialCategoryView>>());

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> CreateMaterialAsync(
        MaterialCatalogActor actor,
        Material material,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<VersionedCatalogResource<MaterialView>>());

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> UpdateCategoryAsync(MaterialCatalogActor actor, Guid categoryId, string expectedRevision, MaterialCategoryUpdateCommand command, CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<VersionedCatalogResource<MaterialCategoryView>>());

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> UpdateMaterialAsync(MaterialCatalogActor actor, Guid materialId, string expectedRevision, MaterialUpdateCommand command, CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<VersionedCatalogResource<MaterialView>>());

    private static MaterialCatalogResult<T> Unavailable<T>()
        => MaterialCatalogResult<T>.Failure(new MaterialCatalogError(
            MaterialCatalogErrorKind.Unavailable,
            MaterialCatalogErrorCodes.Unavailable));
}
