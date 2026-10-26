using BuildPro.Domain.Materials;

namespace BuildPro.Application.Materials;

public static class MaterialCatalogErrorCodes
{
    public const string InvalidRequest = "CATALOG_INVALID_REQUEST";
    public const string ValidationFailed = "CATALOG_VALIDATION_FAILED";
    public const string AccessDenied = "ACCESS_DENIED";
    public const string ResourceNotFound = "CATALOG_RESOURCE_NOT_FOUND";
    public const string CategoryInvalid = "CATALOG_CATEGORY_INVALID";
    public const string CategoryNameConflict = "MATERIAL_CATEGORY_NAME_CONFLICT";
    public const string MaterialNameConflict = "MATERIAL_NAME_CONFLICT";
    public const string Unavailable = "CATALOG_UNAVAILABLE";
}

public enum MaterialCatalogErrorKind
{
    InvalidRequest,
    Validation,
    Forbidden,
    NotFound,
    Conflict,
    Unavailable
}

public sealed record MaterialCatalogError(
    MaterialCatalogErrorKind Kind,
    string Code,
    string? Field = null,
    string? Message = null);

public sealed class MaterialCatalogResult<T>
{
    private MaterialCatalogResult(T? value, MaterialCatalogError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }
    public MaterialCatalogError? Error { get; }
    public bool IsSuccess => Error is null;

    public static MaterialCatalogResult<T> Success(T value) => new(value, null);
    public static MaterialCatalogResult<T> Failure(MaterialCatalogError error) => new(default, error);
}

public sealed record MaterialCatalogActor(Guid UserId, Guid? OrganizationId);

public sealed record MaterialCategoryView(Guid MaterialCategoryId, string Name);

public sealed record MaterialView(
    Guid MaterialId,
    Guid MaterialCategoryId,
    string MaterialCategoryName,
    string Name,
    string DefaultUnit,
    string? Specification);

public sealed record PageMetadata(int Number, int Size, long TotalItems, long TotalPages);

public sealed record PagedResult<T>(IReadOnlyList<T> Data, PageMetadata Page);

public enum MaterialSortField
{
    Name,
    CategoryName
}

public sealed record MaterialCategoryQuery(string? Search, int Page, int PageSize, bool Descending);

public sealed record MaterialQuery(
    string? Search,
    Guid? MaterialCategoryId,
    int Page,
    int PageSize,
    MaterialSortField Sort,
    bool Descending);

public interface IMaterialCatalogStore
{
    Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(
        MaterialCategoryQuery query,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(
        MaterialQuery query,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<MaterialView>> GetMaterialAsync(
        Guid materialId,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<MaterialCategoryView>> CreateCategoryAsync(
        MaterialCatalogActor actor,
        MaterialCategory category,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<MaterialView>> CreateMaterialAsync(
        MaterialCatalogActor actor,
        Material material,
        CancellationToken cancellationToken);
}
