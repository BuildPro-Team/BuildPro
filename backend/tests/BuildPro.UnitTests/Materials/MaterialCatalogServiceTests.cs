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
    public async Task Embedded_null_search_is_rejected_before_storage()
    {
        var service = new MaterialCatalogService(_store);

        var categories = await service.GetCategoriesAsync("ce\0ment", 1, 25, "name", "asc", default);
        var materials = await service.GetMaterialsAsync("re\0bar", null, 1, 25, "name", "asc", default);

        Assert.Equal(MaterialCatalogErrorKind.InvalidRequest, categories.Error!.Kind);
        Assert.Equal("search", categories.Error.Field);
        Assert.Equal(MaterialCatalogErrorKind.InvalidRequest, materials.Error!.Kind);
        Assert.Equal("search", materials.Error.Field);
        Assert.Equal(0, _store.CategoryReads);
        Assert.Equal(0, _store.MaterialReads);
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

    [Fact]
    public async Task Patch_presence_rules_reject_empty_and_explicit_null_required_fields()
    {
        var service = new MaterialCatalogService(_store);
        var id = Guid.CreateVersion7();
        var emptyCategory = await service.UpdateCategoryAsync(Actor(), id, "revision", new(false, null), default);
        var nullCategory = await service.UpdateCategoryAsync(Actor(), id, "revision", new(true, null), default);
        var emptyMaterial = await service.UpdateMaterialAsync(Actor(), id, "revision",
            new(false, null, false, null, false, null, false, null), default);
        var nullCategoryId = await service.UpdateMaterialAsync(Actor(), id, "revision",
            new(true, null, false, null, false, null, false, null), default);

        Assert.Equal("name", emptyCategory.Error!.Field);
        Assert.Equal("name", nullCategory.Error!.Field);
        Assert.Equal("request", emptyMaterial.Error!.Field);
        Assert.Equal("materialCategoryId", nullCategoryId.Error!.Field);
        Assert.Equal(0, _store.UpdateWrites);
    }

    [Fact]
    public async Task Patch_allows_explicit_null_only_for_specification()
    {
        var service = new MaterialCatalogService(_store);
        var result = await service.UpdateMaterialAsync(Actor(), Guid.CreateVersion7(), "revision",
            new(false, null, false, null, false, null, true, null), default);
        Assert.True(result.IsSuccess);
        Assert.Null(_store.Material!.Specification);
    }

    [Fact]
    public async Task Patch_rejects_embedded_null_before_storage()
    {
        var service = new MaterialCatalogService(_store);
        var id = Guid.CreateVersion7();

        var category = await service.UpdateCategoryAsync(Actor(), id, "revision", new(true, "Ce\0ment"), default);
        var materialName = await service.UpdateMaterialAsync(Actor(), id, "revision",
            new(false, null, true, "Re\0bar", false, null, false, null), default);
        var materialSpecification = await service.UpdateMaterialAsync(Actor(), id, "revision",
            new(false, null, false, null, false, null, true, "Grade\0 60"), default);

        Assert.Equal("name", category.Error!.Field);
        Assert.Equal("name", materialName.Error!.Field);
        Assert.Equal("specification", materialSpecification.Error!.Field);
        Assert.Equal(0, _store.UpdateWrites);
    }

    [Fact]
    public void Update_commands_own_domain_mutation_validation_and_reference_policy()
    {
        var category = MaterialCategory.Create("Metals");
        var categoryCommand = new MaterialCategoryUpdateCommand(" Structural Metals ");
        var categoryMutation = categoryCommand.Apply(category);
        Assert.True(categoryMutation.IsSuccess);
        Assert.True(categoryMutation.Value);
        Assert.Equal("Structural Metals", category.Name);
        Assert.Equal(MaterialCatalogErrorCodes.CategoryReferenced,
            MaterialCategoryUpdateCommand.EnforceReferencePolicy(true, true).Error!.Code);

        var material = Material.Create(category.Id, "Rebar", "ton", "Grade 60");
        var materialCommand = new MaterialUpdateCommand(new MaterialPatch(
            false, null, false, null, true, "unit\n", false, null));
        var materialMutation = materialCommand.Apply(material);
        Assert.False(materialMutation.IsSuccess);
        Assert.Equal("ton", material.DefaultUnit);
        Assert.Equal("Grade 60", material.Specification);
        Assert.Equal(MaterialCatalogErrorCodes.MaterialReferenced,
            MaterialUpdateCommand.EnforceReferencePolicy(true, true).Error!.Code);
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
        public int UpdateWrites { get; private set; }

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

        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken)
            => Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Failure(new(MaterialCatalogErrorKind.NotFound, MaterialCatalogErrorCodes.ResourceNotFound)));

        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> GetMaterialAsync(
            Guid materialId,
            CancellationToken cancellationToken)
            => Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Failure(new MaterialCatalogError(
                MaterialCatalogErrorKind.NotFound,
                MaterialCatalogErrorCodes.ResourceNotFound)));

        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> CreateCategoryAsync(
            MaterialCatalogActor actor,
            MaterialCategory category,
            CancellationToken cancellationToken)
        {
            CategoryWrites++;
            Category = category;
            var view = new MaterialCategoryView(category.Id, category.Name);
            return Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Success(new(view, MaterialCatalogRevision.ForCategory(view, 1))));
        }

        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> CreateMaterialAsync(
            MaterialCatalogActor actor,
            Material material,
            CancellationToken cancellationToken)
        {
            MaterialWrites++;
            Material = material;
            var view = new MaterialView(
                material.Id,
                material.MaterialCategoryId,
                "Category",
                material.Name,
                material.DefaultUnit,
                material.Specification);
            return Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Success(new(view, MaterialCatalogRevision.ForMaterial(view, 1, 1))));
        }

        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> UpdateCategoryAsync(MaterialCatalogActor actor, Guid categoryId, string expectedRevision, MaterialCategoryUpdateCommand command, CancellationToken cancellationToken)
        {
            UpdateWrites++;
            Category = MaterialCategory.Create("Original");
            var mutation = command.Apply(Category);
            if (!mutation.IsSuccess)
                return Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Failure(mutation.Error!));
            var view = new MaterialCategoryView(categoryId, Category.Name);
            return Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Success(new(view, "revision")));
        }
        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> UpdateMaterialAsync(MaterialCatalogActor actor, Guid materialId, string expectedRevision, MaterialUpdateCommand command, CancellationToken cancellationToken)
        {
            UpdateWrites++;
            var categoryId = Guid.CreateVersion7();
            Material = Material.Create(categoryId, "Material", "unit", "Specification");
            var mutation = command.Apply(Material);
            if (!mutation.IsSuccess)
                return Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Failure(mutation.Error!));
            var view = new MaterialView(materialId, Material.MaterialCategoryId, "Category", Material.Name,
                Material.DefaultUnit, Material.Specification);
            return Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Success(new(view, "revision")));
        }
    }
}
