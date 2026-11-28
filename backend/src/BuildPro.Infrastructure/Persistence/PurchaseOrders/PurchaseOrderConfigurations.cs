using BuildPro.Domain.Identity;
using BuildPro.Domain.PurchaseOrders;
using BuildPro.Domain.Quotations;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.PurchaseOrders;

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.ToTable("purchase_orders", t =>
        {
            t.HasCheckConstraint("ck_purchase_orders_id", "uuid_extract_version(purchase_order_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_purchase_orders_status", "status = 'ISSUED'");
            t.HasCheckConstraint("ck_purchase_orders_number", "po_number ~ '^PO-[0-9A-F]{32}$'");
        });
        b.HasKey(x => x.Id).HasName("pk_purchase_orders");
        b.Property(x => x.Id).HasColumnName("purchase_order_id").ValueGeneratedNever();
        b.Property(x => x.RfqId).HasColumnName("rfq_id");
        b.Property(x => x.QuotationId).HasColumnName("quotation_id");
        b.Property(x => x.SupplierId).HasColumnName("supplier_id");
        b.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
        b.Property(x => x.PoNumber).HasColumnName("po_number").IsRequired().HasMaxLength(35);
        b.Property(x => x.Status).HasColumnName("status").IsRequired().HasMaxLength(6);
        b.Property(x => x.OrderedAt).HasColumnName("ordered_at");
        b.HasOne<Rfq>().WithMany().HasForeignKey(x => x.RfqId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_orders_rfqs");
        b.HasOne<Quotation>().WithMany().HasForeignKey(x => x.QuotationId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_orders_quotations");
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_orders_suppliers");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_orders_users");
        b.HasIndex(x => x.PoNumber).IsUnique().HasDatabaseName("ux_purchase_orders_number");
        b.HasIndex(x => x.QuotationId).IsUnique().HasDatabaseName("ux_purchase_orders_quotation");
        b.HasIndex(x => new { x.SupplierId, x.OrderedAt, x.Id }).HasDatabaseName("ix_purchase_orders_supplier_ordered");
    }
}

internal sealed class PurchaseOrderItemConfiguration : IEntityTypeConfiguration<PurchaseOrderItem>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderItem> b)
    {
        b.ToTable("purchase_order_items", t =>
        {
            t.HasCheckConstraint("ck_purchase_order_items_id", "uuid_extract_version(purchase_order_item_id) IS NOT DISTINCT FROM 7");
            t.HasCheckConstraint("ck_purchase_order_items_quantity", "ordered_quantity > 0 AND ordered_quantity < 1000000000000000 AND scale(ordered_quantity) <= 3");
            t.HasCheckConstraint("ck_purchase_order_items_price", "unit_price >= 0 AND unit_price < 1000000000000000 AND scale(unit_price) <= 4");
        });
        b.HasKey(x => x.Id).HasName("pk_purchase_order_items");
        b.Property(x => x.Id).HasColumnName("purchase_order_item_id").ValueGeneratedNever();
        b.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
        b.Property(x => x.QuotationItemId).HasColumnName("quotation_item_id");
        b.Property(x => x.OrderedQuantity).HasColumnName("ordered_quantity").HasColumnType("numeric");
        b.Property(x => x.UnitPrice).HasColumnName("unit_price").HasColumnType("numeric");
        b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_order_items_orders");
        b.HasOne<QuotationItem>().WithMany().HasForeignKey(x => x.QuotationItemId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_order_items_quotation_items");
        b.HasIndex(x => new { x.PurchaseOrderId, x.QuotationItemId }).IsUnique().HasDatabaseName("ux_purchase_order_items_order_quotation_item");
    }
}
