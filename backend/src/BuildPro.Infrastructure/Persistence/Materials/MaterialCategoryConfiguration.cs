using BuildPro.Domain.Materials;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Materials;

internal sealed class MaterialCategoryConfiguration : IEntityTypeConfiguration<MaterialCategory>
{
    public void Configure(EntityTypeBuilder<MaterialCategory> builder)
    {
        builder.ToTable("material_categories", table =>
        {
            table.HasCheckConstraint("ck_material_categories_id",
                "material_category_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_material_categories_name", MaterialCatalogSql.CategoryNameCheck);
        });

        builder.HasKey(x => x.Id).HasName("pk_material_categories");
        builder.Property(x => x.Id).HasColumnName("material_category_id").ValueGeneratedNever();
        builder.Property(x => x.Name).HasColumnName("name")
            .HasMaxLength(MaterialCategory.MaxNameLength).IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        // Npgsql does not model arbitrary expression indexes. AddMaterialCatalog creates the
        // approved ux_material_categories_name_normalized index with explicit PostgreSQL SQL.
    }
}

internal static class MaterialCatalogSql
{
    public const string TrimCharacters =
        "U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000'";

    public const string CategoryNameCheck =
        "name = btrim(name, " + TrimCharacters + ") AND name <> '' AND char_length(name) <= 100";

    public const string MaterialNameCheck =
        "name = btrim(name, " + TrimCharacters + ") AND name <> '' AND char_length(name) <= 200";

    public const string DefaultUnitCheck =
        "default_unit = btrim(default_unit, " + TrimCharacters + ") AND default_unit <> '' " +
        "AND char_length(default_unit) <= 32 AND default_unit !~ U&'[\\0001-\\001F\\007F-\\009F]'";

    public const string SpecificationCheck =
        "specification IS NULL OR (specification = btrim(specification, " + TrimCharacters + ") " +
        "AND specification <> '' AND char_length(specification) <= 2000)";
}
