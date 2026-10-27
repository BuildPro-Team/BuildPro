using System.Text;
using BuildPro.Domain.Materials;

namespace BuildPro.Application.Materials;

public sealed class MaterialCatalogService(IMaterialCatalogStore store)
{
    public const int DefaultPageSize = 25;
    public const int MaximumPageSize = 100;

    public Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(
        string? search,
        int page,
        int pageSize,
        string? sort,
        string? direction,
        CancellationToken cancellationToken)
    {
        var query = BuildCategoryQuery(search, page, pageSize, sort, direction);
        return query.IsSuccess
            ? store.GetCategoriesAsync(query.Value!, cancellationToken)
            : Task.FromResult(MaterialCatalogResult<PagedResult<MaterialCategoryView>>.Failure(query.Error!));
    }

    public Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(
        string? search,
        Guid? materialCategoryId,
        int page,
        int pageSize,
        string? sort,
        string? direction,
        CancellationToken cancellationToken)
    {
        var query = BuildMaterialQuery(search, materialCategoryId, page, pageSize, sort, direction);
        return query.IsSuccess
            ? store.GetMaterialsAsync(query.Value!, cancellationToken)
            : Task.FromResult(MaterialCatalogResult<PagedResult<MaterialView>>.Failure(query.Error!));
    }

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> GetCategoryAsync(
        Guid categoryId, CancellationToken cancellationToken)
        => categoryId == Guid.Empty
            ? Task.FromResult(Invalid<VersionedCatalogResource<MaterialCategoryView>>("categoryId", "A non-empty category identifier is required."))
            : store.GetCategoryAsync(categoryId, cancellationToken);

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> GetMaterialAsync(
        Guid materialId,
        CancellationToken cancellationToken)
        => materialId == Guid.Empty
            ? Task.FromResult(Invalid<VersionedCatalogResource<MaterialView>>("materialId", "A non-empty material identifier is required."))
            : store.GetMaterialAsync(materialId, cancellationToken);

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> CreateCategoryAsync(
        MaterialCatalogActor actor,
        string? name,
        CancellationToken cancellationToken)
    {
        try
        {
            return store.CreateCategoryAsync(actor, MaterialCategory.Create(name!), cancellationToken);
        }
        catch (ArgumentException exception)
        {
            return Task.FromResult(Validation<VersionedCatalogResource<MaterialCategoryView>>(Field(exception, "name"), exception.Message));
        }
    }

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> CreateMaterialAsync(
        MaterialCatalogActor actor,
        Guid? materialCategoryId,
        string? name,
        string? defaultUnit,
        string? specification,
        CancellationToken cancellationToken)
    {
        try
        {
            var material = Material.Create(materialCategoryId ?? Guid.Empty, name!, defaultUnit!, specification);
            return store.CreateMaterialAsync(actor, material, cancellationToken);
        }
        catch (ArgumentException exception)
        {
            return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>(Field(exception, "materialCategoryId"), exception.Message));
        }
    }

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> UpdateCategoryAsync(
        MaterialCatalogActor actor, Guid categoryId, string expectedRevision, MaterialCategoryPatch patch,
        CancellationToken cancellationToken)
    {
        if (categoryId == Guid.Empty) return Task.FromResult(Invalid<VersionedCatalogResource<MaterialCategoryView>>("categoryId", "A non-empty category identifier is required."));
        if (!patch.HasName) return Task.FromResult(Validation<VersionedCatalogResource<MaterialCategoryView>>("name", "At least one field is required."));
        if (patch.Name is null) return Task.FromResult(Validation<VersionedCatalogResource<MaterialCategoryView>>("name", "Name cannot be null."));
        if (ContainsNullCharacter(patch.Name)) return Task.FromResult(Validation<VersionedCatalogResource<MaterialCategoryView>>("name", "The null character is not allowed."));
        return store.UpdateCategoryAsync(actor, categoryId, expectedRevision,
            new MaterialCategoryUpdateCommand(patch.Name), cancellationToken);
    }

    public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> UpdateMaterialAsync(
        MaterialCatalogActor actor, Guid materialId, string expectedRevision, MaterialPatch patch,
        CancellationToken cancellationToken)
    {
        if (materialId == Guid.Empty) return Task.FromResult(Invalid<VersionedCatalogResource<MaterialView>>("materialId", "A non-empty material identifier is required."));
        if (!patch.HasMaterialCategoryId && !patch.HasName && !patch.HasDefaultUnit && !patch.HasSpecification)
            return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("request", "At least one field is required."));
        if (patch.HasMaterialCategoryId && patch.MaterialCategoryId is null) return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("materialCategoryId", "Material category cannot be null."));
        if (patch.HasName && patch.Name is null) return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("name", "Name cannot be null."));
        if (patch.HasDefaultUnit && patch.DefaultUnit is null) return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("defaultUnit", "Default unit cannot be null."));
        if (patch.HasName && ContainsNullCharacter(patch.Name!)) return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("name", "The null character is not allowed."));
        if (patch.HasDefaultUnit && ContainsNullCharacter(patch.DefaultUnit!)) return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("defaultUnit", "The null character is not allowed."));
        if (patch.HasSpecification && patch.Specification is not null && ContainsNullCharacter(patch.Specification)) return Task.FromResult(Validation<VersionedCatalogResource<MaterialView>>("specification", "The null character is not allowed."));
        return store.UpdateMaterialAsync(actor, materialId, expectedRevision,
            new MaterialUpdateCommand(patch), cancellationToken);
    }

    private static MaterialCatalogResult<MaterialCategoryQuery> BuildCategoryQuery(
        string? search,
        int page,
        int pageSize,
        string? sort,
        string? direction)
    {
        var common = ValidateCommon(search, MaterialCategory.MaxNameLength, page, pageSize, sort, direction, ["name"]);
        if (!common.IsSuccess)
        {
            return MaterialCatalogResult<MaterialCategoryQuery>.Failure(common.Error!);
        }

        return MaterialCatalogResult<MaterialCategoryQuery>.Success(
            new MaterialCategoryQuery(common.Value!.Search, page, pageSize, common.Value.Descending));
    }

    private static MaterialCatalogResult<MaterialQuery> BuildMaterialQuery(
        string? search,
        Guid? materialCategoryId,
        int page,
        int pageSize,
        string? sort,
        string? direction)
    {
        if (materialCategoryId == Guid.Empty)
        {
            return Invalid<MaterialQuery>("materialCategoryId", "A non-empty category identifier is required.");
        }

        var common = ValidateCommon(search, Material.MaxNameLength, page, pageSize, sort, direction,
            ["name", "categoryName"]);
        if (!common.IsSuccess)
        {
            return MaterialCatalogResult<MaterialQuery>.Failure(common.Error!);
        }

        var field = string.Equals(common.Value!.Sort, "categoryName", StringComparison.OrdinalIgnoreCase)
            ? MaterialSortField.CategoryName
            : MaterialSortField.Name;
        return MaterialCatalogResult<MaterialQuery>.Success(
            new MaterialQuery(common.Value.Search, materialCategoryId, page, pageSize, field, common.Value.Descending));
    }

    private static MaterialCatalogResult<ValidatedQuery> ValidateCommon(
        string? search,
        int maximumSearchLength,
        int page,
        int pageSize,
        string? sort,
        string? direction,
        string[] allowedSorts)
    {
        if (page < 1)
        {
            return Invalid<ValidatedQuery>("page", "Page must be at least 1.");
        }

        if (pageSize is < 1 or > MaximumPageSize)
        {
            return Invalid<ValidatedQuery>("pageSize", $"Page size must be between 1 and {MaximumPageSize}.");
        }

        if ((long)(page - 1) * pageSize > int.MaxValue)
        {
            return Invalid<ValidatedQuery>("page", "The requested page is too large.");
        }

        var normalizedSearch = NormalizeSearch(search);
        if (normalizedSearch?.Contains('\0', StringComparison.Ordinal) == true)
        {
            return Invalid<ValidatedQuery>("search", "The null character is not allowed.");
        }

        if (normalizedSearch is not null && normalizedSearch.EnumerateRunes().Count() > maximumSearchLength)
        {
            return Invalid<ValidatedQuery>("search", $"Search must not exceed {maximumSearchLength} Unicode characters.");
        }

        var normalizedSort = string.IsNullOrWhiteSpace(sort) ? "name" : sort;
        if (!allowedSorts.Contains(normalizedSort, StringComparer.OrdinalIgnoreCase))
        {
            return Invalid<ValidatedQuery>("sort", "The requested sort field is not supported.");
        }

        var normalizedDirection = string.IsNullOrWhiteSpace(direction) ? "asc" : direction;
        if (!string.Equals(normalizedDirection, "asc", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(normalizedDirection, "desc", StringComparison.OrdinalIgnoreCase))
        {
            return Invalid<ValidatedQuery>("direction", "Sort direction must be 'asc' or 'desc'.");
        }

        return MaterialCatalogResult<ValidatedQuery>.Success(new ValidatedQuery(
            normalizedSearch,
            normalizedSort,
            string.Equals(normalizedDirection, "desc", StringComparison.OrdinalIgnoreCase)));
    }

    private static string? NormalizeSearch(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var start = 0;
        while (start < value.Length && IsCatalogWhitespace(value[start]))
        {
            start++;
        }

        var end = value.Length - 1;
        while (end >= start && IsCatalogWhitespace(value[end]))
        {
            end--;
        }

        return end < start ? null : value[start..(end + 1)];
    }

    private static bool ContainsNullCharacter(string value)
        => value.Contains('\0', StringComparison.Ordinal);

    private static bool IsCatalogWhitespace(char value) => value is
        (>= '\u0009' and <= '\u000D') or
        '\u0020' or
        '\u0085' or
        '\u00A0' or
        '\u1680' or
        (>= '\u2000' and <= '\u200A') or
        '\u2028' or
        '\u2029' or
        '\u202F' or
        '\u205F' or
        '\u3000';

    private static string Field(ArgumentException exception, string fallback) => exception.ParamName switch
    {
        "materialCategoryId" => "materialCategoryId",
        "defaultUnit" => "defaultUnit",
        "specification" => "specification",
        "name" => "name",
        _ => fallback
    };

    private static MaterialCatalogResult<T> Invalid<T>(string field, string message)
        => MaterialCatalogResult<T>.Failure(new MaterialCatalogError(
            MaterialCatalogErrorKind.InvalidRequest,
            MaterialCatalogErrorCodes.InvalidRequest,
            field,
            message));

    private static MaterialCatalogResult<T> Validation<T>(string field, string message)
        => MaterialCatalogResult<T>.Failure(new MaterialCatalogError(
            MaterialCatalogErrorKind.Validation,
            MaterialCatalogErrorCodes.ValidationFailed,
            field,
            message));

    private sealed record ValidatedQuery(string? Search, string Sort, bool Descending);
}
