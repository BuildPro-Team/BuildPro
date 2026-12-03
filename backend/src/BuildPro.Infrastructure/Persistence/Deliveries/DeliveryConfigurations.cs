using BuildPro.Domain.Deliveries;
using BuildPro.Domain.Identity;
using BuildPro.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Deliveries;

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> b)
    {
        b.ToTable("deliveries", t =>
        {
            t.HasCheckConstraint("ck_deliveries_id", "uuid_extract_version(delivery_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_deliveries_status_dates", """
                (status = 'PREPARING' AND dispatched_at IS NULL AND delivered_at IS NULL) OR
                (status = 'DISPATCHED' AND dispatched_at IS NOT NULL AND delivered_at IS NULL) OR
                (status = 'DELIVERED' AND dispatched_at IS NOT NULL AND delivered_at IS NOT NULL AND delivered_at >= dispatched_at)
                """);
        });
        b.HasKey(x => x.Id).HasName("pk_deliveries");
        b.Property(x => x.Id).HasColumnName("delivery_id").ValueGeneratedNever();
        b.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
        b.Property(x => x.Status).HasColumnName("status").HasMaxLength(10);
        b.Property(x => x.ExpectedDeliveryDate).HasColumnName("expected_delivery_date");
        b.Property(x => x.DispatchedAt).HasColumnName("dispatched_at");
        b.Property(x => x.DeliveredAt).HasColumnName("delivered_at");
        b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_deliveries_purchase_orders");
        b.HasIndex(x => new { x.PurchaseOrderId, x.Id }).HasDatabaseName("ix_deliveries_purchase_order");
    }
}

internal sealed class DeliveryItemConfiguration : IEntityTypeConfiguration<DeliveryItem>
{
    public void Configure(EntityTypeBuilder<DeliveryItem> b)
    {
        b.ToTable("delivery_items", t =>
        {
            t.HasCheckConstraint("ck_delivery_items_id", "uuid_extract_version(delivery_item_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_delivery_items_shipped", "shipped_quantity > 0 AND shipped_quantity < 1000000000000000 AND scale(shipped_quantity) <= 3");
            t.HasCheckConstraint("ck_delivery_items_receipt", """
                (received_at IS NULL AND received_by_user_id IS NULL AND received_quantity IS NULL AND accepted_quantity IS NULL) OR
                (received_at IS NOT NULL AND received_by_user_id IS NOT NULL AND received_quantity IS NOT NULL
                 AND accepted_quantity IS NOT NULL AND received_quantity >= 0 AND received_quantity < 1000000000000000
                 AND accepted_quantity >= 0 AND accepted_quantity <= least(received_quantity, shipped_quantity)
                 AND scale(received_quantity) <= 3 AND scale(accepted_quantity) <= 3)
                """);
        });
        b.HasKey(x => x.Id).HasName("pk_delivery_items");
        b.Property(x => x.Id).HasColumnName("delivery_item_id").ValueGeneratedNever();
        b.Property(x => x.DeliveryId).HasColumnName("delivery_id");
        b.Property(x => x.PurchaseOrderItemId).HasColumnName("purchase_order_item_id");
        b.Property(x => x.ShippedQuantity).HasColumnName("shipped_quantity").HasColumnType("numeric");
        b.Property(x => x.ReceivedQuantity).HasColumnName("received_quantity").HasColumnType("numeric");
        b.Property(x => x.AcceptedQuantity).HasColumnName("accepted_quantity").HasColumnType("numeric");
        b.Property(x => x.ReceivedByUserId).HasColumnName("received_by_user_id");
        b.Property(x => x.ReceivedAt).HasColumnName("received_at");
        b.HasOne<Delivery>().WithMany().HasForeignKey(x => x.DeliveryId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_items_deliveries");
        b.HasOne<PurchaseOrderItem>().WithMany().HasForeignKey(x => x.PurchaseOrderItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_items_purchase_order_items");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ReceivedByUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_items_received_by");
        b.HasIndex(x => new { x.DeliveryId, x.PurchaseOrderItemId }).IsUnique().HasDatabaseName("ux_delivery_items_delivery_order_item");
    }
}

internal sealed class DeliveryDiscrepancyConfiguration : IEntityTypeConfiguration<DeliveryDiscrepancy>
{
    public void Configure(EntityTypeBuilder<DeliveryDiscrepancy> b)
    {
        b.ToTable("delivery_discrepancies", t =>
        {
            t.HasCheckConstraint("ck_delivery_discrepancies_id", "uuid_extract_version(discrepancy_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_delivery_discrepancies_type", "discrepancy_type IN ('SHORTAGE', 'EXCESS', 'DAMAGED', 'INCORRECT', 'QUALITY', 'REJECTED')");
            t.HasCheckConstraint("ck_delivery_discrepancies_quantity", "affected_quantity > 0 AND affected_quantity < 1000000000000000 AND scale(affected_quantity) <= 3");
        });
        b.HasKey(x => x.Id).HasName("pk_delivery_discrepancies");
        b.Property(x => x.Id).HasColumnName("discrepancy_id").ValueGeneratedNever();
        b.Property(x => x.DeliveryItemId).HasColumnName("delivery_item_id");
        b.Property(x => x.ReportedByUserId).HasColumnName("reported_by_user_id");
        b.Property(x => x.DiscrepancyType).HasColumnName("discrepancy_type").HasMaxLength(9);
        b.Property(x => x.AffectedQuantity).HasColumnName("affected_quantity").HasColumnType("numeric");
        b.Property(x => x.Description).HasColumnName("description").HasMaxLength(2000);
        b.Property(x => x.AttachmentUrl).HasColumnName("attachment_url").HasMaxLength(2048);
        b.Property(x => x.ReportedAt).HasColumnName("reported_at");
        b.HasOne<DeliveryItem>().WithMany().HasForeignKey(x => x.DeliveryItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_discrepancies_delivery_items");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ReportedByUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_discrepancies_users");
        b.HasIndex(x => new { x.DeliveryItemId, x.DiscrepancyType }).IsUnique().HasDatabaseName("ux_delivery_discrepancies_item_type");
    }
}
