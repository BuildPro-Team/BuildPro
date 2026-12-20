using BuildPro.Application.Images;
using BuildPro.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Identity;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property<string>(ImageLimits.KeyProperty).HasColumnName("image_key").HasMaxLength(ImageLimits.KeyLength);
        builder.ToTable("users", table =>
        {
            table.HasCheckConstraint("ck_users_id", "user_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_users_full_name", "btrim(full_name) <> ''");
            table.HasCheckConstraint("ck_users_email_canonical", EmailNormalization.CanonicalCheck);
            table.HasCheckConstraint("ck_users_email_not_empty", "email <> ''");
            table.HasCheckConstraint("ck_users_password_hash", "password_hash ~ '^AQ[A-Za-z0-9+/]{79,}={0,2}$'");
            table.HasCheckConstraint("ck_users_status", "status IN ('ACTIVE', 'INACTIVE', 'SUSPENDED')");
        });
        builder.HasKey(x => x.Id).HasName("pk_users");
        builder.Property(x => x.Id).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(x => x.OrganizationId).HasColumnName("organization_id").IsRequired(false);
        builder.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        builder.Property(x => x.PasswordHash).HasColumnName("password_hash").HasColumnType("text").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).IsRequired()
            .HasConversion(x => x.ToString().ToUpperInvariant(), x => Enum.Parse<UserStatus>(x, true));
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.HasIndex(x => x.Email).IsUnique().HasDatabaseName("ux_users_email");
        builder.HasIndex(x => x.OrganizationId).HasDatabaseName("ix_users_organization_id");
        builder.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_users_organizations");
        builder.Navigation(x => x.Roles).HasField("_roles").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
