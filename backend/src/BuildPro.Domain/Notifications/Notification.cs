namespace BuildPro.Domain.Notifications;

public enum NotificationType
{
    MaterialRequestSubmitted,
    MaterialRequestApproved,
    MaterialRequestRejected,
    MaterialRequestModificationRequested,
    RfqInvitation,
    QuotationSubmitted,
    PurchaseOrderIssued,
    DeliveryDispatched,
    DeliveryArrived,
    DeliveryReceiptConfirmed,
    NewMessage
}

public sealed class Notification
{
    public Guid Id { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public NotificationType Type { get; private set; }
    public string Content { get; private set; } = null!;
    public bool IsRead { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Notification() { }

    public static Notification Create(Guid recipient, NotificationType type, DateTime now)
    {
        if (recipient == Guid.Empty || now.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A notification requires a recipient and UTC creation time.");

        var content = type switch
        {
            NotificationType.MaterialRequestSubmitted => "A material request is awaiting approval.",
            NotificationType.MaterialRequestApproved => "Your material request was approved.",
            NotificationType.MaterialRequestRejected => "Your material request was rejected.",
            NotificationType.MaterialRequestModificationRequested => "Your material request was returned for modification.",
            NotificationType.RfqInvitation => "You received an RFQ invitation.",
            NotificationType.QuotationSubmitted => "A supplier submitted a quotation.",
            NotificationType.PurchaseOrderIssued => "A purchase order was issued to your organization.",
            NotificationType.DeliveryDispatched => "A shipment was dispatched.",
            NotificationType.DeliveryArrived => "A shipment arrived.",
            NotificationType.DeliveryReceiptConfirmed => "A shipment line receipt was confirmed.",
            NotificationType.NewMessage => "You received a new message.",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        return new() { Id = Guid.CreateVersion7(), RecipientUserId = recipient, Type = type, Content = content, CreatedAt = now };
    }

    public void MarkRead() => IsRead = true;
}
