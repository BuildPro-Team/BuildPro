using BuildPro.Domain.Materials;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BuildPro.UnitTests.Materials;

public sealed class MaterialCatalogMappingTests
{
    [Fact]
    public void Material_catalog_model_matches_the_approved_relational_contract()
    {
        using var db = new BuildProDbContext(
            new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql().Options);
        var model = db.GetService<IDesignTimeModel>().Model;

        var category = model.FindEntityType(typeof(MaterialCategory))!;
        Assert.Equal("material_categories", category.GetTableName());
        AssertProperty(category, nameof(MaterialCategory.Id), "material_category_id", "uuid", false, null,
            ValueGenerated.Never);
        AssertProperty(category, nameof(MaterialCategory.Name), "name", "character varying(100)", false,
            MaterialCategory.MaxNameLength);
        Assert.Equal(["ck_material_categories_id", "ck_material_categories_name"],
            category.GetCheckConstraints().Select(x => x.Name!).Order().ToArray());

        var material = model.FindEntityType(typeof(Material))!;
        Assert.Equal("materials", material.GetTableName());
        AssertProperty(material, nameof(Material.Id), "material_id", "uuid", false, null,
            ValueGenerated.Never);
        AssertProperty(material, nameof(Material.MaterialCategoryId), "material_category_id", "uuid", false,
            null, ValueGenerated.Never);
        AssertProperty(material, nameof(Material.Name), "name", "character varying(200)", false,
            Material.MaxNameLength);
        AssertProperty(material, nameof(Material.DefaultUnit), "default_unit", "character varying(32)", false,
            Material.MaxDefaultUnitLength);
        AssertProperty(material, nameof(Material.Specification), "specification", "text", true,
            Material.MaxSpecificationLength);
        Assert.Equal(["ck_materials_default_unit", "ck_materials_id", "ck_materials_name", "ck_materials_specification"],
            material.GetCheckConstraints().Select(x => x.Name!).Order().ToArray());

        var foreignKey = Assert.Single(material.GetForeignKeys());
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal("fk_materials_material_categories", foreignKey.GetConstraintName());
        Assert.Equal("ix_materials_material_category_id",
            Assert.Single(material.GetIndexes()).GetDatabaseName());
        AssertXmin(category);
        AssertXmin(material);
    }

    private static void AssertProperty(IReadOnlyEntityType entity, string propertyName, string columnName,
        string columnType, bool nullable, int? maxLength, ValueGenerated? generated = null)
    {
        var property = entity.FindProperty(propertyName)!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        Assert.Equal(columnName, property.GetColumnName(table));
        Assert.Equal(columnType, property.GetColumnType());
        Assert.Equal(nullable, property.IsNullable);
        Assert.Equal(maxLength, property.GetMaxLength());
        if (generated is not null) Assert.Equal(generated, property.ValueGenerated);
    }

    private static void AssertXmin(IReadOnlyEntityType entity)
    {
        var xmin = entity.FindProperty("xmin")!;
        Assert.True(xmin.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, xmin.ValueGenerated);
    }
}
