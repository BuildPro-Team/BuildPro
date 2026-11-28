using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Tasks;
using BuildPro.Infrastructure.Persistence.MaterialRequests;
using BuildPro.Infrastructure.Persistence.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Tasks;

internal sealed class ProjectTaskConfiguration : IEntityTypeConfiguration<ProjectTask>
{
    public void Configure(EntityTypeBuilder<ProjectTask> builder)
    {
        builder.ToTable("tasks", table =>
        {
            table.HasCheckConstraint("ck_tasks_id", "task_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_tasks_title", ProjectSql.NameCheck.Replace("name", "title", StringComparison.Ordinal));
            table.HasCheckConstraint("ck_tasks_status", "status IN ('NOT_STARTED', 'IN_PROGRESS', 'COMPLETED')");
            table.HasCheckConstraint("ck_tasks_assignee", "status = 'NOT_STARTED' OR assigned_to_user_id IS NOT NULL");
        });
        builder.HasKey(x => x.Id).HasName("pk_tasks");
        builder.HasAlternateKey(x => new { x.Id, x.ProjectId }).HasName("ak_tasks_id_project");
        builder.Property(x => x.Id).HasColumnName("task_id").ValueGeneratedNever();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.AssignedToUserId).HasColumnName("assigned_to_user_id");
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(ProjectName.MaxLength).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32)
            .HasConversion(x => TaskStatuses.Code(x), x => TaskStatuses.Parse(x)!.Value);
        builder.Property(x => x.DueDate).HasColumnName("due_date").HasColumnType("date");
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_tasks_projects");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedToUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_tasks_users");
        builder.HasIndex(x => new { x.ProjectId, x.Status, x.Id }).HasDatabaseName("ix_tasks_project_status_id");
        builder.HasIndex(x => new { x.AssignedToUserId, x.ProjectId }).HasDatabaseName("ix_tasks_assignee_project");
    }
}

internal sealed class TaskMaterialRequirementConfiguration : IEntityTypeConfiguration<TaskMaterialRequirement>
{
    public void Configure(EntityTypeBuilder<TaskMaterialRequirement> builder)
    {
        builder.ToTable("task_material_requirements", table =>
        {
            table.HasCheckConstraint("ck_task_material_requirements_id",
                "task_material_requirement_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_task_material_requirements_quantity",
                MaterialRequestItemConfiguration.QuantityCheck.Replace("requested_quantity", "required_quantity", StringComparison.Ordinal));
            table.HasCheckConstraint("ck_task_material_requirements_unit", MaterialRequestItemConfiguration.UnitCheck);
        });
        builder.HasKey(x => x.Id).HasName("pk_task_material_requirements");
        builder.Property(x => x.Id).HasColumnName("task_material_requirement_id").ValueGeneratedNever();
        builder.Property(x => x.TaskId).HasColumnName("task_id").Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.MaterialId).HasColumnName("material_id").Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.RequiredQuantity).HasColumnName("required_quantity").HasColumnType("numeric");
        builder.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(Material.MaxDefaultUnitLength).IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<ProjectTask>().WithMany().HasForeignKey(x => x.TaskId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_task_material_requirements_tasks");
        builder.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_task_material_requirements_materials");
        builder.HasIndex(x => new { x.TaskId, x.MaterialId }).IsUnique().HasDatabaseName("ux_task_material_requirements_task_material");
        builder.HasIndex(x => x.MaterialId).HasDatabaseName("ix_task_material_requirements_material");
    }
}
