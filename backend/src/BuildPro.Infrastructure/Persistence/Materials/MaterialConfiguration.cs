using BuildPro.Application.Images;
using BuildPro.Domain.Materials;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Materials;

internal sealed class MaterialConfiguration : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> builder)
    {
        builder.Property<string>(ImageLimits.KeyProperty).HasColumnName("image_key").HasMaxLength(ImageLimits.KeyLength);
        builder.ToTable("materials", table =>
        {
            table.HasCheckConstraint("ck_materials_id",
                "material_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_materials_name", MaterialCatalogSql.MaterialNameCheck);
            table.HasCheckConstraint("ck_materials_default_unit", MaterialCatalogSql.DefaultUnitCheck);
            table.HasCheckConstraint("ck_materials_specification", MaterialCatalogSql.SpecificationCheck);
        });

        builder.HasKey(x => x.Id).HasName("pk_materials");
        builder.Property(x => x.Id).HasColumnName("material_id").ValueGeneratedNever();
        builder.Property(x => x.MaterialCategoryId).HasColumnName("material_category_id")
            .ValueGeneratedNever().IsRequired();
        builder.Property(x => x.Name).HasColumnName("name")
            .HasMaxLength(Material.MaxNameLength).IsRequired();
        builder.Property(x => x.DefaultUnit).HasColumnName("default_unit")
            .HasMaxLength(Material.MaxDefaultUnitLength).IsRequired();
        builder.Property(x => x.Specification).HasColumnName("specification")
            .HasColumnType("text").HasMaxLength(Material.MaxSpecificationLength).IsRequired(false);
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<MaterialCategory>().WithMany().HasForeignKey(x => x.MaterialCategoryId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_materials_material_categories");
        builder.HasIndex(x => x.MaterialCategoryId).HasDatabaseName("ix_materials_material_category_id");

        // Npgsql does not model arbitrary expression indexes. AddMaterialCatalog creates the
        // approved ux_materials_category_name_normalized index with explicit PostgreSQL SQL.
    }
}
