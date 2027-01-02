using BuildPro.Application.Images;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Suppliers;

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers", table =>
        {
            table.HasCheckConstraint("ck_suppliers_id", SupplierSql.Id("supplier_id"));
            table.HasCheckConstraint("ck_suppliers_company_name", SupplierSql.CompanyNameCheck);
            table.HasCheckConstraint("ck_suppliers_status", "status IN ('ACTIVE', 'INACTIVE')");
        });
        builder.HasKey(x => x.Id).HasName("pk_suppliers");
        builder.Property(x => x.Id).HasColumnName("supplier_id").ValueGeneratedNever();
        builder.Property(x => x.OrganizationId).HasColumnName("organization_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.CompanyName).HasColumnName("company_name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).IsRequired()
            .HasConversion(x => x.ToString().ToUpperInvariant(), x => Enum.Parse<SupplierStatus>(x, true));
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_suppliers_organizations");
        builder.HasIndex(x => x.OrganizationId).IsUnique().HasDatabaseName("ux_suppliers_organization_id");
    }
}

internal sealed class SupplierMaterialConfiguration : IEntityTypeConfiguration<SupplierMaterial>
{
    public void Configure(EntityTypeBuilder<SupplierMaterial> builder)
    {
        builder.Property<string>(ImageLimits.KeyProperty).HasColumnName("image_key").HasMaxLength(ImageLimits.KeyLength);
        builder.ToTable("supplier_materials", table =>
        {
            table.HasCheckConstraint("ck_supplier_materials_id", SupplierSql.Id("supplier_material_id"));
            table.HasCheckConstraint("ck_supplier_materials_sku", SupplierSql.SkuCheck);
            table.HasCheckConstraint("ck_supplier_materials_description", SupplierSql.DescriptionCheck);
            table.HasCheckConstraint("ck_supplier_materials_availability",
                "availability_status IN ('AVAILABLE', 'UNAVAILABLE')");
        });
        builder.HasKey(x => x.Id).HasName("pk_supplier_materials");
        builder.Property(x => x.Id).HasColumnName("supplier_material_id").ValueGeneratedNever();
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.MaterialId).HasColumnName("material_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.SupplierProductCode).HasColumnName("supplier_product_code")
            .HasMaxLength(64).IsRequired(false);
        builder.Property(x => x.AvailabilityStatus).HasColumnName("availability_status")
            .HasMaxLength(32).IsRequired(false)
            .HasConversion(x => x.HasValue ? x.Value.ToString().ToUpperInvariant() : null,
                x => x == null ? null : Enum.Parse<SupplierAvailabilityStatus>(x, true));
        builder.Property(x => x.ProductDescription).HasColumnName("product_description")
            .HasColumnType("text").HasMaxLength(2000).IsRequired(false);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_supplier_materials_suppliers");
        builder.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_supplier_materials_materials");
        builder.HasIndex(x => new { x.SupplierId, x.MaterialId }).IsUnique()
            .HasDatabaseName("ux_supplier_materials_supplier_material");
        builder.HasIndex(x => x.MaterialId).HasDatabaseName("ix_supplier_materials_material_id");
        // The PostgreSQL expression index on supplier_id + lower(SKU COLLATE
        // pg_unicode_fast) is created as SQL in AddSupplierCatalog.
    }
}

internal static class SupplierSql
{
    private const string Trim = "U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000'";
    private const string ForbiddenControl = "U&'[\\0001-\\001F\\007F-\\009F]'";
    private const string ForbiddenDescriptionControl = "U&'[\\0001-\\0008\\000B-\\001F\\007F-\\009F]'";

    public static string Id(string column) => column + " <> '00000000-0000-0000-0000-000000000000'::uuid";

    public const string CompanyNameCheck =
        "company_name = btrim(company_name, " + Trim + ") AND company_name <> '' " +
        "AND char_length(company_name) <= 200 AND company_name !~ " + ForbiddenControl;

    public const string SkuCheck =
        "supplier_product_code IS NULL OR (supplier_product_code = btrim(supplier_product_code, " +
        Trim + ") AND supplier_product_code <> '' AND char_length(supplier_product_code) <= 64 " +
        "AND supplier_product_code !~ " + ForbiddenControl + ")";

    public const string DescriptionCheck =
        "product_description IS NULL OR (product_description = btrim(product_description, " +
        Trim + ") AND product_description <> '' AND char_length(product_description) <= 2000 " +
        "AND product_description !~ " + ForbiddenDescriptionControl + ")";
}
