namespace BuildPro.Domain.Deliveries;

public sealed class Delivery
{
    public const string Preparing = "PREPARING";
    public const string Dispatched = "DISPATCHED";
    public const string Delivered = "DELIVERED";

    public Guid Id { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public string Status { get; private set; } = null!;
    public DateOnly? ExpectedDeliveryDate { get; private set; }
    public DateTime? DispatchedAt { get; private set; }
    public DateTime? DeliveredAt { get; private set; }

    private Delivery() { }

    public Delivery(Guid purchaseOrderId, DateOnly? expectedDeliveryDate)
    {
        Id = Guid.CreateVersion7();
        PurchaseOrderId = purchaseOrderId;
        Status = Preparing;
        ExpectedDeliveryDate = expectedDeliveryDate;
    }

    public void SetExpectedDate(DateOnly? value)
    {
        Require(Preparing);
        ExpectedDeliveryDate = value;
    }

    public void Dispatch(DateTime now)
    {
        Require(Preparing);
        Status = Dispatched;
        DispatchedAt = now;
    }

    public void RecordArrival(DateTime now)
    {
        Require(Dispatched);
        if (now < DispatchedAt) throw new InvalidOperationException("Arrival precedes dispatch.");
        Status = Delivered;
        DeliveredAt = now;
    }

    private void Require(string status)
    {
        if (Status != status) throw new InvalidOperationException("Invalid shipment transition.");
    }
}

public sealed class DeliveryItem
{
    public Guid Id { get; private set; }
    public Guid DeliveryId { get; private set; }
    public Guid PurchaseOrderItemId { get; private set; }
    public decimal ShippedQuantity { get; private set; }
    public decimal? ReceivedQuantity { get; private set; }
    public decimal? AcceptedQuantity { get; private set; }
    public Guid? ReceivedByUserId { get; private set; }
    public DateTime? ReceivedAt { get; private set; }

    private DeliveryItem() { }

    public DeliveryItem(Delivery delivery, Guid purchaseOrderItemId, decimal shippedQuantity)
    {
        if (delivery.Status != Delivery.Preparing || shippedQuantity <= 0) throw new ArgumentException("Invalid shipment item.");
        Id = Guid.CreateVersion7();
        DeliveryId = delivery.Id;
        PurchaseOrderItemId = purchaseOrderItemId;
        ShippedQuantity = shippedQuantity;
    }

    public void Confirm(Delivery delivery, decimal received, decimal accepted, Guid receiver, DateTime now)
    {
        if (delivery.Id != DeliveryId || delivery.Status != Delivery.Delivered || now < delivery.DeliveredAt ||
            ReceivedAt is not null || receiver == Guid.Empty || received < 0 ||
            accepted < 0 || accepted > Math.Min(received, ShippedQuantity))
            throw new InvalidOperationException("Invalid or repeated receiving confirmation.");

        ReceivedQuantity = received;
        AcceptedQuantity = accepted;
        ReceivedByUserId = receiver;
        ReceivedAt = now;
    }
}

public sealed class DeliveryDiscrepancy
{
    public const string Shortage = "SHORTAGE";
    public const string Excess = "EXCESS";
    public const string Damaged = "DAMAGED";
    public const string Incorrect = "INCORRECT";
    public const string Quality = "QUALITY";
    public const string Rejected = "REJECTED";

    public static bool IsManual(string? type) => type is Damaged or Incorrect or Quality or Rejected;

    public Guid Id { get; private set; }
    public Guid DeliveryItemId { get; private set; }
    public Guid ReportedByUserId { get; private set; }
    public string DiscrepancyType { get; private set; } = null!;
    public decimal AffectedQuantity { get; private set; }
    public string? Description { get; private set; }
    public string? AttachmentUrl { get; private set; }
    public DateTime ReportedAt { get; private set; }

    private DeliveryDiscrepancy() { }

    public DeliveryDiscrepancy(DeliveryItem item, string type, decimal amount, string? description)
    {
        if (item.ReceivedAt is not { } reportedAt || item.ReceivedByUserId is not { } reporter ||
            amount <= 0 || !(IsManual(type) || type is Shortage or Excess))
            throw new ArgumentException("Discrepancy requires confirmed receiving, a type and positive quantity.");

        Id = Guid.CreateVersion7();
        DeliveryItemId = item.Id;
        ReportedByUserId = reporter;
        DiscrepancyType = type;
        AffectedQuantity = amount;
        Description = description;
        ReportedAt = reportedAt;
    }
}
