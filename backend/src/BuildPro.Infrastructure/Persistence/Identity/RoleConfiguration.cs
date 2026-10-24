using BuildPro.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Identity;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles", table =>
        {
            table.HasCheckConstraint("ck_roles_id", "role_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_roles_code", "code IN ('MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER', 'SYSTEM_ADMINISTRATOR')");
            table.HasCheckConstraint("ck_roles_name", "btrim(name) <> ''");
        });
        builder.HasKey(x => x.Id).HasName("pk_roles");
        builder.Property(x => x.Id).HasColumnName("role_id").ValueGeneratedNever();
        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ux_roles_code");
    }
}
