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

    public Task<MaterialCatalogResult<MaterialView>> GetMaterialAsync(
        Guid materialId,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<MaterialView>());

    public Task<MaterialCatalogResult<MaterialCategoryView>> CreateCategoryAsync(
        MaterialCatalogActor actor,
        MaterialCategory category,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<MaterialCategoryView>());

    public Task<MaterialCatalogResult<MaterialView>> CreateMaterialAsync(
        MaterialCatalogActor actor,
        Material material,
        CancellationToken cancellationToken)
        => Task.FromResult(Unavailable<MaterialView>());

    private static MaterialCatalogResult<T> Unavailable<T>()
        => MaterialCatalogResult<T>.Failure(new MaterialCatalogError(
            MaterialCatalogErrorKind.Unavailable,
            MaterialCatalogErrorCodes.Unavailable));
}
