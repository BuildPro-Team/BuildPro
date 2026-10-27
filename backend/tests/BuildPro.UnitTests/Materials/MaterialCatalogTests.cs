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
    public void Catalog_text_uses_the_approved_unicode_boundary_whitespace()
    {
        var category = MaterialCategory.Create("\u00A0Cement\u3000");
        var material = Material.Create(category.Id, "\u1680Portland Cement\u202F", "\u2003m³\u205F", "\u2009Type I\u2028");

        Assert.Equal("Cement", category.Name);
        Assert.Equal("Portland Cement", material.Name);
        Assert.Equal("m³", material.DefaultUnit);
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
    public void Material_category_accepts_the_exact_maximum_name_length()
        => Assert.Equal(MaterialCategory.MaxNameLength,
            MaterialCategory.Create(new string('c', MaterialCategory.MaxNameLength)).Name.Length);

    [Fact]
    public void Material_category_rejects_a_name_above_the_maximum_length()
        => Assert.Throws<ArgumentException>(() =>
            MaterialCategory.Create(new string('c', MaterialCategory.MaxNameLength + 1)));

    [Fact]
    public void Catalog_lengths_count_unicode_scalars_like_postgresql_char_length()
    {
        var name = new string('c', MaterialCategory.MaxNameLength - 1) + "😀";

        Assert.Equal(name, MaterialCategory.Create(name).Name);
    }

    [Fact]
    public void Catalog_rejects_invalid_unicode_text()
        => Assert.Throws<ArgumentException>(() => MaterialCategory.Create("Invalid \uD800"));

    [Fact]
    public void Catalog_creation_rejects_embedded_null_characters()
    {
        var categoryId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(() => MaterialCategory.Create("Ce\0ment"));
        Assert.Throws<ArgumentException>(() => Material.Create(categoryId, "Re\0bar", "ton", null));
        Assert.Throws<ArgumentException>(() => Material.Create(categoryId, "Rebar", "ton", "Grade\0 60"));
    }

    [Fact]
    public void Material_requires_a_category_identifier()
        => Assert.Throws<ArgumentException>(() => Material.Create(Guid.Empty, "Cement", "bag", null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Material_requires_a_name(string? name)
        => Assert.ThrowsAny<ArgumentException>(() => Material.Create(Guid.CreateVersion7(), name!, "bag", null));

    [Fact]
    public void Material_name_accepts_the_exact_maximum_and_rejects_above_it()
    {
        var categoryId = Guid.CreateVersion7();
        var exact = new string('m', Material.MaxNameLength);

        Assert.Equal(exact, Material.Create(categoryId, exact, "bag", null).Name);
        Assert.Throws<ArgumentException>(() =>
            Material.Create(categoryId, exact + "m", "bag", null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Material_requires_a_default_unit(string? defaultUnit)
        => Assert.ThrowsAny<ArgumentException>(() => Material.Create(Guid.CreateVersion7(), "Cement", defaultUnit!, null));

    [Theory]
    [InlineData("m²")]
    [InlineData("m³")]
    [InlineData("كيس")]
    public void Material_accepts_case_preserving_unicode_default_units(string defaultUnit)
    {
        var material = Material.Create(Guid.CreateVersion7(), "Material", defaultUnit, null);

        Assert.Equal(defaultUnit, material.DefaultUnit);
    }

    [Fact]
    public void Material_default_unit_accepts_the_exact_maximum_and_rejects_above_it()
    {
        var exact = new string('u', Material.MaxDefaultUnitLength);

        Assert.Equal(exact, Material.Create(Guid.CreateVersion7(), "Material", exact, null).DefaultUnit);
        Assert.Throws<ArgumentException>(() =>
            Material.Create(Guid.CreateVersion7(), "Material", exact + "u", null));
    }

    [Theory]
    [InlineData("kg\t")]
    [InlineData("m\n³")]
    [InlineData("\u0085bag")]
    [InlineData("piece\u007F")]
    public void Material_rejects_control_characters_in_default_unit(string defaultUnit)
        => Assert.Throws<ArgumentException>(() =>
            Material.Create(Guid.CreateVersion7(), "Material", defaultUnit, null));

    [Fact]
    public void Material_allows_an_omitted_specification()
    {
        var material = Material.Create(Guid.CreateVersion7(), "Cement", "bag", null);

        Assert.Null(material.Specification);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u00A0\u3000")]
    public void Material_normalizes_empty_or_whitespace_specification_to_null(string specification)
    {
        var material = Material.Create(Guid.CreateVersion7(), "Cement", "bag", specification);

        Assert.Null(material.Specification);
    }

    [Fact]
    public void Material_specification_accepts_the_exact_maximum_and_rejects_above_it()
    {
        var exact = new string('s', Material.MaxSpecificationLength);

        Assert.Equal(exact, Material.Create(Guid.CreateVersion7(), "Material", "unit", exact).Specification);
        Assert.Throws<ArgumentException>(() =>
            Material.Create(Guid.CreateVersion7(), "Material", "unit", exact + "s"));
    }

    [Fact]
    public void Category_rename_is_controlled_atomic_and_detects_normalized_no_op()
    {
        var category = MaterialCategory.Create("Cement");

        Assert.False(category.Rename("  Cement  "));
        Assert.True(category.Rename("Concrete"));
        Assert.Equal("Concrete", category.Name);
        Assert.Throws<ArgumentException>(() => category.Rename(" "));
        Assert.Equal("Concrete", category.Name);
    }

    [Fact]
    public void Material_update_is_controlled_atomic_and_supports_clearing_specification()
    {
        var categoryId = Guid.CreateVersion7();
        var material = Material.Create(categoryId, "Cement", "bag", "Type I");

        Assert.False(material.Update(categoryId, " Cement ", " bag ", " Type I "));
        Assert.True(material.Update(categoryId, "Cement", "kg", null));
        Assert.Equal("kg", material.DefaultUnit);
        Assert.Null(material.Specification);
        Assert.Throws<ArgumentException>(() => material.Update(Guid.Empty, "Changed", "unit", null));
        Assert.Equal("Cement", material.Name);
        Assert.Equal("kg", material.DefaultUnit);
    }

    [Fact]
    public void Catalog_updates_reject_embedded_null_characters_atomically()
    {
        var category = MaterialCategory.Create("Cement");
        var material = Material.Create(category.Id, "Portland", "bag", "Type I");

        Assert.Throws<ArgumentException>(() => category.Rename("Ce\0ment"));
        Assert.Equal("Cement", category.Name);

        Assert.Throws<ArgumentException>(() => material.Update(category.Id, "Port\0land", "kg", "Changed"));
        Assert.Equal("Portland", material.Name);
        Assert.Equal("bag", material.DefaultUnit);
        Assert.Equal("Type I", material.Specification);

        Assert.Throws<ArgumentException>(() => material.Update(category.Id, "Portland", "kg", "Type\0 II"));
        Assert.Equal("Portland", material.Name);
        Assert.Equal("bag", material.DefaultUnit);
        Assert.Equal("Type I", material.Specification);
    }
}
