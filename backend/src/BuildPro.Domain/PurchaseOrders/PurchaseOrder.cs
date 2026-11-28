using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Quotations;
using BuildPro.Domain.Rfqs;

namespace BuildPro.Domain.PurchaseOrders;

public sealed class PurchaseOrder
{
    public const string Issued = "ISSUED";
    public Guid Id { get; private set; }
    public Guid RfqId { get; private set; }
    public Guid QuotationId { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string PoNumber { get; private set; } = null!;
    public string Status { get; private set; } = null!;
    public DateTime OrderedAt { get; private set; }

    private PurchaseOrder() { }

    public static (PurchaseOrder Order, PurchaseOrderItem[] Items) Issue(Rfq rfq, Quotation quotation,
        Guid buyerId, DateTime now, IReadOnlyList<(QuotationItem Item, RequestedQuantity Quantity)> selection)
    {
        if (rfq.Status != RfqStatus.Issued || quotation.Status != QuotationStatus.Submitted ||
            quotation.RfqId != rfq.Id || buyerId == Guid.Empty || now.Kind != DateTimeKind.Utc ||
            selection.Count == 0 || selection.Select(x => x.Item.Id).Distinct().Count() != selection.Count ||
            selection.Any(x => x.Item.QuotationId != quotation.Id || x.Quantity.Value <= 0 || x.Quantity.Value > x.Item.OfferedQuantity))
            throw new ArgumentException("A purchase order requires an eligible quotation and valid selected quantities.");

        var id = Guid.CreateVersion7();
        var order = new PurchaseOrder
        {
            Id = id, RfqId = rfq.Id, QuotationId = quotation.Id, SupplierId = quotation.SupplierId,
            CreatedByUserId = buyerId, PoNumber = "PO-" + id.ToString("N").ToUpperInvariant(), Status = Issued,
            OrderedAt = now
        };
        return (order, selection.Select(x => new PurchaseOrderItem(id, x.Item.Id, x.Quantity.Value, x.Item.UnitPrice)).ToArray());
    }
}

public sealed class PurchaseOrderItem
{
    public Guid Id { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid QuotationItemId { get; private set; }
    public decimal OrderedQuantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    private PurchaseOrderItem() { }

    internal PurchaseOrderItem(Guid orderId, Guid quoteItemId, decimal quantity, decimal price)
    {
        Id = Guid.CreateVersion7();
        PurchaseOrderId = orderId;
        QuotationItemId = quoteItemId;
        OrderedQuantity = quantity;
        UnitPrice = price;
    }
}
