using System.Globalization;
using System.Text.Json;
using BuildPro.Api.Controllers;
using BuildPro.Api.Materials;
using BuildPro.Application.Materials;
using BuildPro.Domain.Materials;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.UnitTests.Materials;

public sealed class MaterialCatalogApiContractTests
{
    [Fact]
    public void Revisions_are_deterministic_resource_bound_and_culture_invariant()
    {
        var category = new MaterialCategoryView(Guid.Parse("019a2a10-0000-7000-8000-000000000001"), "Cement");
        var material = new MaterialView(Guid.Parse("019a2a10-0000-7000-8000-000000000002"),
            category.MaterialCategoryId, category.Name, "Portland", "bag", null);
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            var expected = MaterialCatalogRevision.ForCategory(category, 1234);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-PS");
            Assert.Equal(expected, MaterialCatalogRevision.ForCategory(category, 1234));
            Assert.NotEqual(expected, MaterialCatalogRevision.ForCategory(category with { Name = "Concrete" }, 1234));
            Assert.NotEqual(MaterialCatalogRevision.ForMaterial(material, 1, 2),
                MaterialCatalogRevision.ForMaterial(material with { MaterialCategoryName = "Concrete" }, 1, 2));
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
    }

    [Theory]
    [InlineData(null, MaterialCatalogErrorKind.PreconditionRequired)]
    [InlineData("*", MaterialCatalogErrorKind.InvalidRequest)]
    [InlineData("W/\"mc-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"", MaterialCatalogErrorKind.InvalidRequest)]
    [InlineData("\"invalid\"", MaterialCatalogErrorKind.InvalidRequest)]
    [InlineData("\"mc-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\", \"mc-v1.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB\"", MaterialCatalogErrorKind.InvalidRequest)]
    public void If_match_rejects_invalid_forms(string? header, MaterialCatalogErrorKind expected)
    {
        var context = new DefaultHttpContext();
        if (header is not null) context.Request.Headers.IfMatch = header;
        var result = MaterialCatalogHttp.IfMatch(context.Request, "mc-v1");
        Assert.False(result.IsSuccess);
        Assert.Equal(expected, result.Error!.Kind);
    }

    [Fact]
    public void If_match_accepts_one_strong_resource_specific_revision()
    {
        var revision = MaterialCatalogRevision.ForCategory(new(Guid.CreateVersion7(), "Cement"), 10);
        var context = new DefaultHttpContext();
        context.Request.Headers.IfMatch = $"\"{revision}\"";
        Assert.Equal(revision, MaterialCatalogHttp.IfMatch(context.Request, "mc-v1").Value);
        Assert.False(MaterialCatalogHttp.IfMatch(context.Request, "m-v1").IsSuccess);
    }

    [Fact]
    public void Patch_json_distinguishes_omitted_and_explicit_null()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var omitted = JsonSerializer.Deserialize<PatchMaterialRequest>("{}", options);
        var explicitNull = JsonSerializer.Deserialize<PatchMaterialRequest>("{\"specification\":null}", options);
        Assert.False(omitted!.HasSpecification);
        Assert.True(explicitNull!.HasSpecification);
        Assert.Null(explicitNull.Specification);
    }

    [Theory]
    [InlineData("{\"unknown\":1}")]
    [InlineData("{\"name\":\"A\",\"name\":\"B\"}")]
    public void Patch_json_rejects_unknown_and_duplicate_properties(string json)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PatchMaterialRequest>(json, options));
    }

    [Fact]
    public async Task Patch_maps_missing_and_stale_preconditions_and_validation()
    {
        var store = new ApiStoreStub();
        var controller = Controller(new MaterialsController(new MaterialCatalogService(store)));
        var missing = await controller.Patch(Guid.CreateVersion7(), new PatchMaterialRequest { Name = "Steel" }, default);
        Assert.Equal(StatusCodes.Status428PreconditionRequired, Assert.IsType<ObjectResult>(missing.Result).StatusCode);

        SetIfMatch(controller, MaterialCatalogRevision.ForMaterial(store.Material.Value, 1, 1));
        store.UpdateError = new(MaterialCatalogErrorKind.PreconditionFailed, MaterialCatalogErrorCodes.PreconditionFailed);
        var stale = await controller.Patch(store.Material.Value.MaterialId, new PatchMaterialRequest { Name = "Steel" }, default);
        Assert.Equal(StatusCodes.Status412PreconditionFailed, Assert.IsType<ObjectResult>(stale.Result).StatusCode);

        store.UpdateError = null;
        var invalid = await controller.Patch(store.Material.Value.MaterialId, new PatchMaterialRequest { Name = null }, default);
        Assert.Equal(StatusCodes.Status422UnprocessableEntity, Assert.IsType<ObjectResult>(invalid.Result).StatusCode);
    }

    [Fact]
    public async Task Detail_gets_emit_the_revision_etag_for_the_returned_representation()
    {
        var store = new ApiStoreStub();
        var materials = Controller(new MaterialsController(new MaterialCatalogService(store)));
        var categories = Controller(new MaterialCategoriesController(new MaterialCatalogService(store)));

        var material = await materials.GetById(store.Material.Value.MaterialId, default);
        Assert.NotNull(material.Value);
        Assert.Equal($"\"{store.Material.Revision}\"", materials.Response.Headers.ETag);
        var category = await categories.GetById(store.Category.Value.MaterialCategoryId, default);
        Assert.NotNull(category.Value);
        Assert.Equal($"\"{store.Category.Revision}\"", categories.Response.Headers.ETag);
    }

    private static T Controller<T>(T controller) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }

    private static void SetIfMatch(ControllerBase controller, string revision)
        => controller.Request.Headers.IfMatch = $"\"{revision}\"";

    private sealed class ApiStoreStub : IMaterialCatalogStore
    {
        public VersionedCatalogResource<MaterialCategoryView> Category { get; }
        public VersionedCatalogResource<MaterialView> Material { get; }
        public MaterialCatalogError? UpdateError { get; set; }

        public ApiStoreStub()
        {
            var category = new MaterialCategoryView(Guid.CreateVersion7(), "Metals");
            Category = new(category, MaterialCatalogRevision.ForCategory(category, 1));
            var material = new MaterialView(Guid.CreateVersion7(), category.MaterialCategoryId, category.Name,
                "Rebar", "ton", null);
            Material = new(material, MaterialCatalogRevision.ForMaterial(material, 1, 1));
        }

        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> GetCategoryAsync(Guid id, CancellationToken token) => Success(Category);
        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> GetMaterialAsync(Guid id, CancellationToken token) => Success(Material);
        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> UpdateCategoryAsync(MaterialCatalogActor actor, Guid id, string revision, MaterialCategoryUpdateCommand command, CancellationToken token) => Success(Category);
        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> UpdateMaterialAsync(MaterialCatalogActor actor, Guid id, string revision, MaterialUpdateCommand command, CancellationToken token)
            => UpdateError is null ? Success(Material) : Task.FromResult(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Failure(UpdateError));
        public Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(MaterialCategoryQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(MaterialQuery query, CancellationToken token) => throw new NotSupportedException();
        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> CreateCategoryAsync(MaterialCatalogActor actor, MaterialCategory category, CancellationToken token) => throw new NotSupportedException();
        public Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> CreateMaterialAsync(MaterialCatalogActor actor, Material material, CancellationToken token) => throw new NotSupportedException();
        private static Task<MaterialCatalogResult<T>> Success<T>(T value) => Task.FromResult(MaterialCatalogResult<T>.Success(value));
    }
}
