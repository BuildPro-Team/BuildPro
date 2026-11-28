using BuildPro.Application.PurchaseOrders;

namespace BuildPro.UnitTests.PurchaseOrders;

public sealed class PurchaseOrderAmountsTests
{
    [Fact]
    public void Largest_supported_terms_and_exact_fraction_sum_without_rounding()
    {
        const decimal maxQuantity = 999999999999999.999m;
        const decimal maxPrice = 999999999999999.9999m;
        Assert.Equal("999999999999999998900000000000.0000001",
            PurchaseOrderAmounts.Format(PurchaseOrderAmounts.Product(maxQuantity, maxPrice)));
        Assert.Equal("0.0336634", PurchaseOrderAmounts.Format(
            PurchaseOrderAmounts.Product(3.333m, 0.0101m) + PurchaseOrderAmounts.Product(0.001m, 0.0001m)));
        Assert.Equal("0", PurchaseOrderAmounts.Format(PurchaseOrderAmounts.Product(maxQuantity, 0m)));
    }
}
