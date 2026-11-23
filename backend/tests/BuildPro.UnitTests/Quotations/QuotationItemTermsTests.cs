using BuildPro.Domain.Quotations;

namespace BuildPro.UnitTests.Quotations;

public sealed class QuotationItemTermsTests
{
    [Fact]
    public void Retains_supplied_decimals_without_rounding()
    {
        const decimal quantity = 12.005125m;
        const decimal price = 0.01234567m;

        var terms = new QuotationItemTerms(quantity, price, 7);

        Assert.Equal(quantity, terms.OfferedQuantity);
        Assert.Equal(price, terms.UnitPrice);
        Assert.Equal(7, terms.EstimatedDeliveryDays);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Accepts_zero_price_and_optional_or_zero_delivery_days(int? days)
    {
        var terms = new QuotationItemTerms(0.125m, 0m, days);

        Assert.Equal(0m, terms.UnitPrice);
        Assert.Equal(days, terms.EstimatedDeliveryDays);
    }

    [Fact]
    public void Delivery_estimate_can_be_omitted()
    {
        Assert.Null(new QuotationItemTerms(1m, 10m).EstimatedDeliveryDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_nonpositive_quantity(int quantity)
    {
        Assert.Throws<ArgumentOutOfRangeException>("offeredQuantity", () =>
            new QuotationItemTerms(quantity, 12.50m));
    }

    [Fact]
    public void Rejects_negative_price_even_below_a_minor_currency_unit()
    {
        Assert.Throws<ArgumentOutOfRangeException>("unitPrice", () =>
            new QuotationItemTerms(1m, -0.00001m));
    }

    [Fact]
    public void Rejects_negative_delivery_days()
    {
        Assert.Throws<ArgumentOutOfRangeException>("estimatedDeliveryDays", () =>
            new QuotationItemTerms(1m, 0m, -1));
    }
}
