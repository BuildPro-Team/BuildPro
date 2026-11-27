using BuildPro.Domain.Materials;

namespace BuildPro.Domain.Quotations;

public enum QuotationStatus { Draft, Submitted }

public sealed class Quotation
{
    public const int MaxPaymentTermsLength = 2000;

    public Guid Id { get; private set; }
    public Guid RfqId { get; private set; }
    public Guid SupplierId { get; private set; }
    public QuotationStatus Status { get; private set; }
    public string? PaymentTerms { get; private set; }
    public DateTime? SubmittedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Quotation() { }

    public static Quotation Create(Guid rfqId, Guid supplierId, DateTime now)
    {
        if (rfqId == Guid.Empty || supplierId == Guid.Empty || now.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A quotation requires an RFQ, Supplier and UTC creation time.");
        return new Quotation
        {
            Id = Guid.CreateVersion7(),
            RfqId = rfqId,
            SupplierId = supplierId,
            CreatedAt = now,
            Status = QuotationStatus.Draft
        };
    }

    public static string? NormalizePaymentTerms(string? paymentTerms)
    {
        if (paymentTerms?.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')) == true)
            throw new ArgumentException("Payment terms contain unsupported control characters.", nameof(paymentTerms));
        return MaterialCatalogText.Optional(paymentTerms, MaxPaymentTermsLength, nameof(paymentTerms));
    }

    public void SetPaymentTerms(string? paymentTerms)
    {
        RequireDraft();
        PaymentTerms = NormalizePaymentTerms(paymentTerms);
    }

    public QuotationItem SetItem(Guid rfqItemId, QuotationItemTerms terms, QuotationItem? existing)
    {
        RequireDraft();
        if (rfqItemId == Guid.Empty || existing is not null && (existing.QuotationId != Id || existing.RfqItemId != rfqItemId))
            throw new ArgumentException("The line must belong to this quotation and RFQ item.");
        var item = existing ?? new QuotationItem(Id, rfqItemId);
        item.Apply(terms);
        return item;
    }

    public void Submit(int lineCount, DateTime now)
    {
        RequireDraft();
        if (lineCount < 1 || now.Kind != DateTimeKind.Utc || now < CreatedAt)
            throw new InvalidOperationException("Submission requires an offered line and a valid UTC time.");
        Status = QuotationStatus.Submitted;
        SubmittedAt = now;
    }

    private void RequireDraft()
    {
        if (Status != QuotationStatus.Draft)
            throw new InvalidOperationException("Submitted quotations are immutable.");
    }
}

public sealed class QuotationItem
{
    public Guid Id { get; private set; }
    public Guid QuotationId { get; private set; }
    public Guid RfqItemId { get; private set; }
    public decimal OfferedQuantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int? EstimatedDeliveryDays { get; private set; }

    private QuotationItem() { }

    internal QuotationItem(Guid quotationId, Guid rfqItemId)
    {
        Id = Guid.CreateVersion7();
        QuotationId = quotationId;
        RfqItemId = rfqItemId;
    }

    internal void Apply(QuotationItemTerms terms)
    {
        OfferedQuantity = terms.OfferedQuantity;
        UnitPrice = terms.UnitPrice;
        EstimatedDeliveryDays = terms.EstimatedDeliveryDays;
    }
}
