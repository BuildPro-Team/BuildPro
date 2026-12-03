namespace BuildPro.Domain.Quotations;

/// <summary>The numeric terms for one offered line, subject to QUO-05.</summary>
public sealed class QuotationItemTerms
{
    public decimal OfferedQuantity { get; }
    public decimal UnitPrice { get; }
    public int? EstimatedDeliveryDays { get; }

    public QuotationItemTerms(decimal offeredQuantity, decimal unitPrice, int? estimatedDeliveryDays = null)
    {
        if (offeredQuantity <= 0m)
            throw new ArgumentOutOfRangeException(nameof(offeredQuantity), "Offered quantity must be positive.");

        if (unitPrice < 0m)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Unit price must be nonnegative.");

        if (estimatedDeliveryDays is < 0)
            throw new ArgumentOutOfRangeException(nameof(estimatedDeliveryDays), "Estimated delivery days must be nonnegative.");

        OfferedQuantity = offeredQuantity;
        UnitPrice = unitPrice;
        EstimatedDeliveryDays = estimatedDeliveryDays;
    }
}
