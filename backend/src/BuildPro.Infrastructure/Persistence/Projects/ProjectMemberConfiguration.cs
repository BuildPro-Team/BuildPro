using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Projects;

internal sealed class ProjectMemberConfiguration : IEntityTypeConfiguration<ProjectMember>
{
    public void Configure(EntityTypeBuilder<ProjectMember> builder)
    {
        builder.ToTable("project_members");
        builder.HasKey(x => new { x.ProjectId, x.UserId }).HasName("pk_project_members");
        builder.Property(x => x.ProjectId).HasColumnName("project_id").ValueGeneratedNever();
        builder.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(x => x.JoinedAt).HasColumnName("joined_at").HasColumnType("timestamp with time zone")
            .IsRequired().Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_project_members_users");
        builder.HasIndex(x => new { x.UserId, x.ProjectId }).HasDatabaseName("ix_project_members_user_project");
    }
}
