using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence.MaterialRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Rfqs;

internal sealed class RfqConfiguration : IEntityTypeConfiguration<Rfq>
{
    public void Configure(EntityTypeBuilder<Rfq> builder)
    {
        builder.ToTable("rfqs", table =>
        {
            table.HasCheckConstraint("ck_rfqs_id", "uuid_extract_version(rfq_id) IS NOT DISTINCT FROM 7");
            table.HasCheckConstraint("ck_rfqs_status", "status IN ('DRAFT', 'ISSUED', 'CANCELLED')");
            table.HasCheckConstraint("ck_rfqs_currency", "currency_code ~ '^[A-Z]{3}$'");
            table.HasCheckConstraint("ck_rfqs_deadline", "submission_deadline > created_at");
            table.HasCheckConstraint("ck_rfqs_title", "length(btrim(title)) > 0");
        });
        builder.HasKey(x => x.Id).HasName("pk_rfqs");
        builder.Property(x => x.Id).HasColumnName("rfq_id").ValueGeneratedNever();
        builder.Property(x => x.ProjectId).HasColumnName("project_id")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(Rfq.MaxTitleLength).IsRequired();
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(9)
            .HasConversion(x => RfqCodes.Status(x), x => Enum.Parse<RfqStatus>(x, true));
        builder.Property(x => x.SubmissionDeadline).HasColumnName("submission_deadline");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfqs_projects");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfqs_users");
        builder.HasIndex(x => new { x.ProjectId, x.Status, x.SubmissionDeadline })
            .HasDatabaseName("ix_rfqs_project_status_deadline");
        builder.HasIndex(x => new { x.ProjectId, x.CreatedAt, x.Id }).HasDatabaseName("ix_rfqs_project_listing");
    }
}

internal sealed class RfqItemConfiguration : IEntityTypeConfiguration<RfqItem>
{
    public void Configure(EntityTypeBuilder<RfqItem> builder)
    {
        builder.ToTable("rfq_items", table =>
        {
            table.HasCheckConstraint("ck_rfq_items_id", "uuid_extract_version(rfq_item_id) IS NOT DISTINCT FROM 7");
            table.HasCheckConstraint("ck_rfq_items_quantity", MaterialRequestItemConfiguration.QuantityCheck);
            table.HasCheckConstraint("ck_rfq_items_unit", MaterialRequestItemConfiguration.UnitCheck);
        });
        builder.HasKey(x => x.Id).HasName("pk_rfq_items");
        builder.Property(x => x.Id).HasColumnName("rfq_item_id").ValueGeneratedNever();
        builder.Property(x => x.RfqId).HasColumnName("rfq_id");
        builder.Property(x => x.MaterialId).HasColumnName("material_id");
        builder.Property(x => x.RequestedQuantity).HasColumnName("requested_quantity").HasColumnType("numeric");
        builder.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(Material.MaxDefaultUnitLength).IsRequired();
        builder.Property(x => x.RequiredDeliveryDate).HasColumnName("required_delivery_date");
        builder.Property(x => x.Specification).HasColumnName("specification").HasMaxLength(Material.MaxSpecificationLength);
        builder.HasOne<Rfq>().WithMany().HasForeignKey(x => x.RfqId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfq_items_rfqs");
        builder.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfq_items_materials");
    }
}

internal sealed class RfqItemSourceConfiguration : IEntityTypeConfiguration<RfqItemSource>
{
    public void Configure(EntityTypeBuilder<RfqItemSource> builder)
    {
        builder.ToTable("rfq_item_sources", table => table.HasCheckConstraint("ck_rfq_item_sources_quantity",
            MaterialRequestItemConfiguration.QuantityCheck.Replace("requested_quantity", "allocated_quantity", StringComparison.Ordinal)));
        builder.HasKey(x => new { x.RfqItemId, x.MaterialRequestItemId }).HasName("pk_rfq_item_sources");
        builder.Property(x => x.RfqItemId).HasColumnName("rfq_item_id");
        builder.Property(x => x.MaterialRequestItemId).HasColumnName("material_request_item_id");
        builder.Property(x => x.AllocatedQuantity).HasColumnName("allocated_quantity").HasColumnType("numeric");
        builder.HasOne<RfqItem>().WithMany().HasForeignKey(x => x.RfqItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfq_item_sources_rfq_items");
        builder.HasOne<MaterialRequestItem>().WithMany().HasForeignKey(x => x.MaterialRequestItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfq_item_sources_material_request_items");
    }
}

internal sealed class RfqInvitationConfiguration : IEntityTypeConfiguration<RfqInvitation>
{
    public void Configure(EntityTypeBuilder<RfqInvitation> builder)
    {
        builder.ToTable("rfq_suppliers", table => table.HasCheckConstraint("ck_rfq_suppliers_status",
            "invitation_status IN ('PENDING', 'INVITED', 'REVOKED')"));
        builder.HasKey(x => new { x.RfqId, x.SupplierId }).HasName("pk_rfq_suppliers");
        builder.Property(x => x.RfqId).HasColumnName("rfq_id");
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id");
        builder.Property(x => x.InvitedAt).HasColumnName("invited_at");
        builder.Property(x => x.Status).HasColumnName("invitation_status").HasMaxLength(7)
            .HasConversion(x => RfqCodes.Invitation(x), x => Enum.Parse<RfqInvitationStatus>(x, true));
        builder.HasOne<Rfq>().WithMany().HasForeignKey(x => x.RfqId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfq_suppliers_rfqs");
        builder.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rfq_suppliers_suppliers");
        builder.HasIndex(x => new { x.SupplierId, x.Status, x.RfqId }).HasDatabaseName("ix_rfq_suppliers_visibility");
    }
}
