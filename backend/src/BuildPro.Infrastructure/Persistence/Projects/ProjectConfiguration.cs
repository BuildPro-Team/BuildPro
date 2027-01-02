using BuildPro.Application.Images;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Projects;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.Property<string>(ImageLimits.KeyProperty).HasColumnName("image_key").HasMaxLength(ImageLimits.KeyLength);
        builder.ToTable("projects", table =>
        {
            table.HasCheckConstraint("ck_projects_id", "project_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_projects_name", ProjectSql.NameCheck);
            table.HasCheckConstraint("ck_projects_status", "status IN ('ACTIVE', 'COMPLETED')");
        });
        builder.HasKey(x => x.Id).HasName("pk_projects");
        builder.Property(x => x.Id).HasColumnName("project_id").ValueGeneratedNever();
        builder.Property(x => x.OrganizationId).HasColumnName("organization_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(ProjectName.MaxLength).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).IsRequired()
            .HasConversion(x => x.ToString().ToUpperInvariant(), x => Enum.Parse<ProjectStatus>(x, true));
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone")
            .IsRequired().Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_projects_organizations");
        builder.HasMany(x => x.Members).WithOne().HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_project_members_projects");
        builder.Navigation(x => x.Members).HasField("_members").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(x => new { x.OrganizationId, x.Name, x.Id }).HasDatabaseName("ix_projects_organization_name_id");
    }
}

internal static class ProjectSql
{
    private const string TrimCharacters =
        "U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000'";

    public const string NameCheck = "name = btrim(name, " + TrimCharacters + ") AND name <> '' " +
        "AND char_length(name) <= 200 AND name !~ U&'[\\0001-\\001F\\007F-\\009F]'";
}
