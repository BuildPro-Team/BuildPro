using BuildPro.Domain.Materials;

namespace BuildPro.UnitTests.Materials;

public sealed class MaterialCatalogTests
{
    [Fact]
    public void Material_category_creation_stores_required_name()
    {
        var category = MaterialCategory.Create("  Cement  ");

        Assert.Equal("Cement", category.Name);
    }

    [Fact]
    public void Material_creation_stores_approved_catalog_fields()
    {
        var category = MaterialCategory.Create("Cement");

        var material = Material.Create(category.Id, "  Portland Cement  ", "  bag  ", "Type I");

        Assert.Equal(category.Id, material.MaterialCategoryId);
        Assert.Equal("Portland Cement", material.Name);
        Assert.Equal("bag", material.DefaultUnit);
        Assert.Equal("Type I", material.Specification);
    }

    [Fact]
    public void Catalog_identifiers_are_distinct_uuid7_values()
    {
        var firstCategory = MaterialCategory.Create("Cement");
        var secondCategory = MaterialCategory.Create("Steel");
        var firstMaterial = Material.Create(firstCategory.Id, "Portland Cement", "bag", null);
        var secondMaterial = Material.Create(secondCategory.Id, "Rebar", "ton", null);

        Assert.Equal(7, firstCategory.Id.Version);
        Assert.Equal(7, secondCategory.Id.Version);
        Assert.Equal(7, firstMaterial.Id.Version);
        Assert.Equal(7, secondMaterial.Id.Version);
        Assert.NotEqual(firstCategory.Id, secondCategory.Id);
        Assert.NotEqual(firstMaterial.Id, secondMaterial.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Material_category_requires_a_name(string? name)
        => Assert.ThrowsAny<ArgumentException>(() => MaterialCategory.Create(name!));

    [Fact]
    public void Material_requires_a_category_identifier()
        => Assert.Throws<ArgumentException>(() => Material.Create(Guid.Empty, "Cement", "bag", null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Material_requires_a_name(string? name)
        => Assert.ThrowsAny<ArgumentException>(() => Material.Create(Guid.CreateVersion7(), name!, "bag", null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Material_requires_a_default_unit(string? defaultUnit)
        => Assert.ThrowsAny<ArgumentException>(() => Material.Create(Guid.CreateVersion7(), "Cement", defaultUnit!, null));

    [Fact]
    public void Material_allows_an_omitted_specification()
    {
        var material = Material.Create(Guid.CreateVersion7(), "Cement", "bag", null);

        Assert.Null(material.Specification);
    }
}
