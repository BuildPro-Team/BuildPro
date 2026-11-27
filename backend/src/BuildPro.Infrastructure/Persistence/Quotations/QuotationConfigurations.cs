using BuildPro.Domain.Quotations;
using BuildPro.Domain.Rfqs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Quotations;

internal sealed class QuotationConfiguration : IEntityTypeConfiguration<Quotation>
{
    public void Configure(EntityTypeBuilder<Quotation> builder)
    {
        builder.ToTable("quotations", table =>
        {
            table.HasCheckConstraint("ck_quotations_id", "uuid_extract_version(quotation_id) IS NOT DISTINCT FROM 7");
            table.HasCheckConstraint("ck_quotations_lifecycle",
                "(status = 'DRAFT' AND submitted_at IS NULL) OR (status = 'SUBMITTED' AND submitted_at IS NOT NULL AND submitted_at >= created_at)");
        });
        builder.HasKey(x => x.Id).HasName("pk_quotations");
        builder.Property(x => x.Id).HasColumnName("quotation_id").ValueGeneratedNever();
        builder.Property(x => x.RfqId).HasColumnName("rfq_id");
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id");
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(9)
            .HasConversion(x => x == QuotationStatus.Draft ? "DRAFT" : "SUBMITTED", x => Enum.Parse<QuotationStatus>(x, true));
        builder.Property(x => x.PaymentTerms).HasColumnName("payment_terms").HasMaxLength(Quotation.MaxPaymentTermsLength);
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<RfqInvitation>().WithMany().HasForeignKey(x => new { x.RfqId, x.SupplierId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quotations_rfq_suppliers");
        builder.HasIndex(x => new { x.RfqId, x.SupplierId }).IsUnique().HasDatabaseName("ux_quotations_rfq_supplier");
        builder.HasIndex(x => new { x.RfqId, x.Status, x.SubmittedAt, x.Id }).HasDatabaseName("ix_quotations_buyer_listing");
    }
}

internal sealed class QuotationItemConfiguration : IEntityTypeConfiguration<QuotationItem>
{
    public void Configure(EntityTypeBuilder<QuotationItem> builder)
    {
        builder.ToTable("quotation_items", table =>
        {
            table.HasCheckConstraint("ck_quotation_items_id", "uuid_extract_version(quotation_item_id) IS NOT DISTINCT FROM 7");
            table.HasCheckConstraint("ck_quotation_items_quantity",
                "offered_quantity > 0 AND offered_quantity < 1000000000000000 AND scale(offered_quantity) <= 3");
            table.HasCheckConstraint("ck_quotation_items_price",
                "unit_price >= 0 AND unit_price < 1000000000000000 AND scale(unit_price) <= 4");
            table.HasCheckConstraint("ck_quotation_items_days", "estimated_delivery_days >= 0");
        });
        builder.HasKey(x => x.Id).HasName("pk_quotation_items");
        builder.Property(x => x.Id).HasColumnName("quotation_item_id").ValueGeneratedNever();
        builder.Property(x => x.QuotationId).HasColumnName("quotation_id");
        builder.Property(x => x.RfqItemId).HasColumnName("rfq_item_id");
        builder.Property(x => x.OfferedQuantity).HasColumnName("offered_quantity").HasColumnType("numeric");
        builder.Property(x => x.UnitPrice).HasColumnName("unit_price").HasColumnType("numeric");
        builder.Property(x => x.EstimatedDeliveryDays).HasColumnName("estimated_delivery_days");
        builder.HasOne<Quotation>().WithMany().HasForeignKey(x => x.QuotationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quotation_items_quotations");
        builder.HasOne<RfqItem>().WithMany().HasForeignKey(x => x.RfqItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quotation_items_rfq_items");
        builder.HasIndex(x => new { x.QuotationId, x.RfqItemId }).IsUnique().HasDatabaseName("ux_quotation_items_quotation_rfq_item");
    }
}
