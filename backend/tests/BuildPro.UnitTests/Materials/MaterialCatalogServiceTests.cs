using BuildPro.Application.Materials;
using BuildPro.Domain.Materials;

namespace BuildPro.UnitTests.Materials;

public sealed class MaterialCatalogServiceTests
{
    private readonly StoreStub _store = new();

    [Fact]
    public async Task Category_query_uses_defaults_trims_search_and_allowlists_sorting()
    {
        var service = new MaterialCatalogService(_store);

        var result = await service.GetCategoriesAsync("\u00A0cement\u3000", 1, 25, null, null, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(new MaterialCategoryQuery("cement", 1, 25, false), _store.CategoryQuery);

        result = await service.GetCategoriesAsync(null, 0, 25, "unsupported", "sideways", default);
        Assert.False(result.IsSuccess);
        Assert.Equal(MaterialCatalogErrorKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("page", result.Error.Field);
        Assert.Equal(1, _store.CategoryReads);
    }

    [Theory]
    [InlineData(1, 0, "name", "asc", "pageSize")]
    [InlineData(1, 101, "name", "asc", "pageSize")]
    [InlineData(1, 25, "unit", "asc", "sort")]
    [InlineData(1, 25, "name", "up", "direction")]
    public async Task Invalid_material_query_is_rejected_before_storage(
        int page,
        int pageSize,
        string sort,
        string direction,
        string expectedField)
    {
        var service = new MaterialCatalogService(_store);

        var result = await service.GetMaterialsAsync(null, null, page, pageSize, sort, direction, default);

        Assert.False(result.IsSuccess);
        Assert.Equal(MaterialCatalogErrorCodes.InvalidRequest, result.Error!.Code);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Equal(0, _store.MaterialReads);
    }

    [Fact]
    public async Task Material_query_accepts_category_sort_filter_and_descending_direction()
    {
        var categoryId = Guid.CreateVersion7();
        var service = new MaterialCatalogService(_store);

        var result = await service.GetMaterialsAsync("steel", categoryId, 2, 10,
            "categoryName", "desc", default);

        Assert.True(result.IsSuccess);
        Assert.Equal(new MaterialQuery("steel", categoryId, 2, 10,
            MaterialSortField.CategoryName, true), _store.MaterialQuery);
    }

    [Fact]
    public async Task Create_category_applies_domain_validation_before_storage()
    {
        var service = new MaterialCatalogService(_store);

        var invalid = await service.CreateCategoryAsync(Actor(), " ", default);
        var valid = await service.CreateCategoryAsync(Actor(), "Concrete", default);

        Assert.False(invalid.IsSuccess);
        Assert.Equal(MaterialCatalogErrorKind.Validation, invalid.Error!.Kind);
        Assert.Equal("name", invalid.Error.Field);
        Assert.True(valid.IsSuccess);
        Assert.Equal("Concrete", _store.Category!.Name);
        Assert.Equal(7, _store.Category.Id.Version);
        Assert.Equal(1, _store.CategoryWrites);
    }

    [Fact]
    public async Task Create_material_preserves_optional_specification_and_domain_validation()
    {
        var service = new MaterialCatalogService(_store);
        var categoryId = Guid.CreateVersion7();

        var invalid = await service.CreateMaterialAsync(Actor(), categoryId, "Rebar", "unit\n", null, default);
        var valid = await service.CreateMaterialAsync(Actor(), categoryId, "Rebar", "ton", null, default);

        Assert.False(invalid.IsSuccess);
        Assert.Equal("defaultUnit", invalid.Error!.Field);
        Assert.True(valid.IsSuccess);
        Assert.Equal(categoryId, _store.Material!.MaterialCategoryId);
        Assert.Null(_store.Material.Specification);
        Assert.Equal(7, _store.Material.Id.Version);
        Assert.Equal(1, _store.MaterialWrites);
    }

    private static MaterialCatalogActor Actor() => new(Guid.CreateVersion7(), Guid.CreateVersion7());

    private sealed class StoreStub : IMaterialCatalogStore
    {
        public int CategoryReads { get; private set; }
        public int MaterialReads { get; private set; }
        public int CategoryWrites { get; private set; }
        public int MaterialWrites { get; private set; }
        public MaterialCategoryQuery? CategoryQuery { get; private set; }
        public MaterialQuery? MaterialQuery { get; private set; }
        public MaterialCategory? Category { get; private set; }
        public Material? Material { get; private set; }

        public Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(
            MaterialCategoryQuery query,
            CancellationToken cancellationToken)
        {
            CategoryReads++;
            CategoryQuery = query;
            return Task.FromResult(MaterialCatalogResult<PagedResult<MaterialCategoryView>>.Success(
                new PagedResult<MaterialCategoryView>([], new PageMetadata(query.Page, query.PageSize, 0, 0))));
        }

        public Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(
            MaterialQuery query,
            CancellationToken cancellationToken)
        {
            MaterialReads++;
            MaterialQuery = query;
            return Task.FromResult(MaterialCatalogResult<PagedResult<MaterialView>>.Success(
                new PagedResult<MaterialView>([], new PageMetadata(query.Page, query.PageSize, 0, 0))));
        }

        public Task<MaterialCatalogResult<MaterialView>> GetMaterialAsync(
            Guid materialId,
            CancellationToken cancellationToken)
            => Task.FromResult(MaterialCatalogResult<MaterialView>.Failure(new MaterialCatalogError(
                MaterialCatalogErrorKind.NotFound,
                MaterialCatalogErrorCodes.ResourceNotFound)));

        public Task<MaterialCatalogResult<MaterialCategoryView>> CreateCategoryAsync(
            MaterialCatalogActor actor,
            MaterialCategory category,
            CancellationToken cancellationToken)
        {
            CategoryWrites++;
            Category = category;
            return Task.FromResult(MaterialCatalogResult<MaterialCategoryView>.Success(
                new MaterialCategoryView(category.Id, category.Name)));
        }

        public Task<MaterialCatalogResult<MaterialView>> CreateMaterialAsync(
            MaterialCatalogActor actor,
            Material material,
            CancellationToken cancellationToken)
        {
            MaterialWrites++;
            Material = material;
            return Task.FromResult(MaterialCatalogResult<MaterialView>.Success(new MaterialView(
                material.Id,
                material.MaterialCategoryId,
                "Category",
                material.Name,
                material.DefaultUnit,
                material.Specification)));
        }
    }
}
