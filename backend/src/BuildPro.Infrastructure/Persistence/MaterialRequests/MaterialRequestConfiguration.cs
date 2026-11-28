using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Tasks;
using BuildPro.Infrastructure.Persistence.Materials;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.MaterialRequests;

// MR-D05 permits a nullable Task reference scoped by the owning Project.
internal sealed class MaterialRequestConfiguration : IEntityTypeConfiguration<MaterialRequest>
{
    public void Configure(EntityTypeBuilder<MaterialRequest> builder)
    {
        builder.ToTable("material_requests", table =>
        {
            table.HasCheckConstraint("ck_material_requests_id", "material_request_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_material_requests_status",
                "status IN ('DRAFT', 'PENDING_APPROVAL', 'MODIFICATION_REQUESTED', 'APPROVED', 'REJECTED')");
        });
        builder.HasKey(x => x.Id).HasName("pk_material_requests");
        builder.Property(x => x.Id).HasColumnName("material_request_id").ValueGeneratedNever();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.TaskId).HasColumnName("task_id");
        builder.Property(x => x.RequestedByUserId).HasColumnName("requested_by_user_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).IsRequired()
            .HasConversion(x => MaterialRequestStatusCodes.ToCode(x), x => MaterialRequestStatusCodes.FromCode(x));
        builder.Property(x => x.RequiredDate).HasColumnName("required_date").HasColumnType("date");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone")
            .IsRequired().Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_requests_projects");
        builder.HasOne<ProjectTask>().WithMany().HasForeignKey(x => new { x.TaskId, x.ProjectId })
            .HasPrincipalKey(x => new { x.Id, x.ProjectId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_requests_tasks_same_project");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedByUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_requests_users");
        builder.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.MaterialRequestId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_request_items_material_requests");
        builder.Navigation(x => x.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(x => new { x.ProjectId, x.CreatedAt, x.Id }).HasDatabaseName("ix_material_requests_project_created_id");
        builder.HasIndex(x => new { x.TaskId, x.ProjectId }).HasDatabaseName("ix_material_requests_task_project");
        builder.HasIndex(x => x.RequestedByUserId).HasDatabaseName("ix_material_requests_requested_by_user_id");
    }
}

internal sealed class MaterialRequestItemConfiguration : IEntityTypeConfiguration<MaterialRequestItem>
{
    // Unconstrained numeric: PostgreSQL applies no typmod coercion, so the stored display scale is
    // exactly the written one ('1.0000' keeps scale 4). The scale is therefore checked directly;
    // "= round(q, 3)" compares numerically (1.0000 = 1.000) and would accept a forbidden scale.
    // NaN/Infinity fail "< 1e15" (scale() of them is NULL, but the AND is then FALSE, not NULL).
    public const string QuantityCheck =
        "requested_quantity > 0 AND requested_quantity < 1000000000000000 AND scale(requested_quantity) <= 3";

    public const string UnitCheck = "unit = btrim(unit, " + MaterialCatalogSql.TrimCharacters + ") AND unit <> '' " +
        "AND char_length(unit) <= 32 AND unit !~ U&'[\\0001-\\001F\\007F-\\009F]'";

    public void Configure(EntityTypeBuilder<MaterialRequestItem> builder)
    {
        builder.ToTable("material_request_items", table =>
        {
            table.HasCheckConstraint("ck_material_request_items_id", "material_request_item_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_material_request_items_quantity", QuantityCheck);
            table.HasCheckConstraint("ck_material_request_items_unit", UnitCheck);
            table.HasCheckConstraint("ck_material_request_items_specification", MaterialCatalogSql.SpecificationCheck);
        });
        builder.HasKey(x => x.Id).HasName("pk_material_request_items");
        builder.Property(x => x.Id).HasColumnName("material_request_item_id").ValueGeneratedNever();
        builder.Property(x => x.MaterialRequestId).HasColumnName("material_request_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.MaterialId).HasColumnName("material_id").IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.RequestedQuantity).HasColumnName("requested_quantity").HasColumnType("numeric").IsRequired();
        builder.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(Material.MaxDefaultUnitLength).IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.Specification).HasColumnName("specification").HasMaxLength(Material.MaxSpecificationLength);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_request_items_materials");
        builder.HasIndex(x => new { x.MaterialRequestId, x.MaterialId }).IsUnique()
            .HasDatabaseName("ux_material_request_items_request_material");
        builder.HasIndex(x => x.MaterialId).HasDatabaseName("ix_material_request_items_material_id");
    }
}
