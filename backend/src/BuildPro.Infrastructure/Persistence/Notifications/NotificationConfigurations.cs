using BuildPro.Domain.Identity;
using BuildPro.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.Notifications;

internal sealed record NotificationLink(Guid NotificationId, Guid RecipientUserId, string EventKey,
    string ResourceType, Guid ResourceId, bool Supplier);

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", table => table.HasCheckConstraint("ck_notifications_type",
            "notification_type IN ('MaterialRequestSubmitted', 'MaterialRequestApproved', 'MaterialRequestRejected', " +
            "'MaterialRequestModificationRequested', 'RfqInvitation', 'QuotationSubmitted', 'PurchaseOrderIssued', " +
            "'DeliveryDispatched', 'DeliveryArrived', 'DeliveryReceiptConfirmed', 'NewMessage')"));
        builder.HasKey(x => x.Id).HasName("pk_notifications");
        builder.HasAlternateKey(x => new { x.Id, x.RecipientUserId }).HasName("ak_notifications_id_recipient");
        builder.Property(x => x.Id).HasColumnName("notification_id").ValueGeneratedNever();
        builder.Property(x => x.RecipientUserId).HasColumnName("recipient_user_id");
        builder.Property(x => x.Type).HasColumnName("notification_type").HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.Content).HasColumnName("content").IsRequired();
        builder.Property(x => x.IsRead).HasColumnName("is_read").HasDefaultValue(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.RecipientUserId, x.IsRead, x.CreatedAt, x.Id }).IsDescending(false, false, true, true);
        builder.HasIndex(x => new { x.RecipientUserId, x.CreatedAt, x.Id }).IsDescending(false, true, true);
    }
}

internal sealed class NotificationLinkConfiguration : IEntityTypeConfiguration<NotificationLink>
{
    public void Configure(EntityTypeBuilder<NotificationLink> builder)
    {
        builder.ToTable("notification_links", table => table.HasCheckConstraint("ck_notification_links_resource",
            "(resource_type = 'RFQ' AND supplier) OR (resource_type IN ('MATERIAL_REQUEST', 'QUOTATION', 'CONVERSATION') AND NOT supplier) " +
            "OR resource_type IN ('PURCHASE_ORDER', 'DELIVERY')"));
        builder.HasKey(x => x.NotificationId).HasName("pk_notification_links");
        builder.Property(x => x.NotificationId).HasColumnName("notification_id").ValueGeneratedNever();
        builder.Property(x => x.RecipientUserId).HasColumnName("recipient_user_id");
        builder.Property(x => x.EventKey).HasColumnName("event_key").HasMaxLength(150).IsRequired();
        builder.Property(x => x.ResourceType).HasColumnName("resource_type").HasMaxLength(20).IsRequired();
        builder.Property(x => x.ResourceId).HasColumnName("resource_id");
        builder.Property(x => x.Supplier).HasColumnName("supplier");
        builder.HasOne<Notification>().WithOne().HasForeignKey<NotificationLink>(x => new { x.NotificationId, x.RecipientUserId })
            .HasPrincipalKey<Notification>(x => new { x.Id, x.RecipientUserId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.RecipientUserId, x.EventKey }).IsUnique();
    }
}
