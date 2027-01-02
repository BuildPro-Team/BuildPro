using BuildPro.Application.Images;
using BuildPro.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Identity;

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.Property<string>(ImageLimits.KeyProperty).HasColumnName("image_key").HasMaxLength(ImageLimits.KeyLength);
        builder.ToTable("organizations", table =>
        {
            table.HasCheckConstraint("ck_organizations_id", "organization_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_organizations_name", "btrim(name) <> ''");
            table.HasCheckConstraint("ck_organizations_type", "organization_type IN ('CONSTRUCTION_COMPANY', 'SUPPLIER')");
            table.HasCheckConstraint("ck_organizations_status", "status IN ('ACTIVE', 'INACTIVE')");
        });
        builder.HasKey(x => x.Id).HasName("pk_organizations");
        builder.Property(x => x.Id).HasColumnName("organization_id").ValueGeneratedNever();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Type).HasColumnName("organization_type").HasMaxLength(32).IsRequired()
            .HasConversion(x => ToCode(x), x => FromCode(x));
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).IsRequired()
            .HasConversion(x => x.ToString().ToUpperInvariant(), x => Enum.Parse<OrganizationStatus>(x, true));
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
    }

    private static string ToCode(OrganizationType type) => type switch
    {
        OrganizationType.ConstructionCompany => "CONSTRUCTION_COMPANY",
        OrganizationType.Supplier => "SUPPLIER",
        _ => throw new InvalidOperationException("Unsupported organization type.")
    };

    private static OrganizationType FromCode(string code) => code switch
    {
        "CONSTRUCTION_COMPANY" => OrganizationType.ConstructionCompany,
        "SUPPLIER" => OrganizationType.Supplier,
        _ => throw new InvalidOperationException("Unsupported organization type code.")
    };
}
