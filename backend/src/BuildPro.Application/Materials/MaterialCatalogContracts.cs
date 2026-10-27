using BuildPro.Domain.Materials;

namespace BuildPro.Application.Materials;

public static class MaterialCatalogErrorCodes
{
    public const string InvalidRequest = "CATALOG_INVALID_REQUEST";
    public const string UnsupportedMediaType = "CATALOG_UNSUPPORTED_MEDIA_TYPE";
    public const string ValidationFailed = "CATALOG_VALIDATION_FAILED";
    public const string AccessDenied = "ACCESS_DENIED";
    public const string ResourceNotFound = "CATALOG_RESOURCE_NOT_FOUND";
    public const string CategoryInvalid = "CATALOG_CATEGORY_INVALID";
    public const string CategoryNameConflict = "MATERIAL_CATEGORY_NAME_CONFLICT";
    public const string MaterialNameConflict = "MATERIAL_NAME_CONFLICT";
    public const string Unavailable = "CATALOG_UNAVAILABLE";
    public const string PreconditionRequired = "CATALOG_PRECONDITION_REQUIRED";
    public const string PreconditionFailed = "CATALOG_PRECONDITION_FAILED";
    public const string MaterialReferenced = "MATERIAL_REFERENCED_IMMUTABLE";
    public const string CategoryReferenced = "MATERIAL_CATEGORY_REFERENCED_IMMUTABLE";
}

public enum MaterialCatalogErrorKind
{
    InvalidRequest,
    Validation,
    Forbidden,
    NotFound,
    Conflict,
    PreconditionRequired,
    PreconditionFailed,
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

public sealed record MaterialCategoryPatch(bool HasName, string? Name);
public sealed record MaterialPatch(bool HasMaterialCategoryId, Guid? MaterialCategoryId, bool HasName, string? Name,
    bool HasDefaultUnit, string? DefaultUnit, bool HasSpecification, string? Specification);

public sealed class MaterialCategoryUpdateCommand(string name)
{
    public MaterialCatalogResult<bool> Apply(MaterialCategory category)
    {
        try
        {
            return MaterialCatalogResult<bool>.Success(category.Rename(name));
        }
        catch (ArgumentException exception)
        {
            return Validation<bool>("name", exception.Message);
        }
    }

    public static MaterialCatalogResult<bool> EnforceReferencePolicy(bool changed, bool isReferenced)
        => changed && isReferenced
            ? MaterialCatalogResult<bool>.Failure(new MaterialCatalogError(
                MaterialCatalogErrorKind.Conflict,
                MaterialCatalogErrorCodes.CategoryReferenced))
            : MaterialCatalogResult<bool>.Success(changed);

    private static MaterialCatalogResult<T> Validation<T>(string field, string message)
        => MaterialCatalogResult<T>.Failure(new MaterialCatalogError(
            MaterialCatalogErrorKind.Validation,
            MaterialCatalogErrorCodes.ValidationFailed,
            field,
            message));
}

public sealed class MaterialUpdateCommand(MaterialPatch patch)
{
    public Guid ResolveMaterialCategoryId(Guid currentMaterialCategoryId)
        => patch.HasMaterialCategoryId ? patch.MaterialCategoryId!.Value : currentMaterialCategoryId;

    public MaterialCatalogResult<bool> Apply(Material material)
    {
        try
        {
            return MaterialCatalogResult<bool>.Success(material.Update(
                patch.HasMaterialCategoryId ? patch.MaterialCategoryId!.Value : material.MaterialCategoryId,
                patch.HasName ? patch.Name! : material.Name,
                patch.HasDefaultUnit ? patch.DefaultUnit! : material.DefaultUnit,
                patch.HasSpecification ? patch.Specification : material.Specification));
        }
        catch (ArgumentException exception)
        {
            return MaterialCatalogResult<bool>.Failure(new MaterialCatalogError(
                MaterialCatalogErrorKind.Validation,
                MaterialCatalogErrorCodes.ValidationFailed,
                exception.ParamName,
                exception.Message));
        }
    }

    public static MaterialCatalogResult<bool> EnforceReferencePolicy(bool changed, bool isReferenced)
        => changed && isReferenced
            ? MaterialCatalogResult<bool>.Failure(new MaterialCatalogError(
                MaterialCatalogErrorKind.Conflict,
                MaterialCatalogErrorCodes.MaterialReferenced))
            : MaterialCatalogResult<bool>.Success(changed);
}

public interface IMaterialCatalogStore
{
    Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(
        MaterialCategoryQuery query,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(
        MaterialQuery query,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> GetCategoryAsync(
        Guid categoryId, CancellationToken cancellationToken);

    Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> GetMaterialAsync(
        Guid materialId,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> CreateCategoryAsync(
        MaterialCatalogActor actor,
        MaterialCategory category,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> CreateMaterialAsync(
        MaterialCatalogActor actor,
        Material material,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> UpdateCategoryAsync(
        MaterialCatalogActor actor, Guid categoryId, string expectedRevision, MaterialCategoryUpdateCommand command,
        CancellationToken cancellationToken);

    Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> UpdateMaterialAsync(
        MaterialCatalogActor actor, Guid materialId, string expectedRevision, MaterialUpdateCommand command,
        CancellationToken cancellationToken);
}
