using BuildPro.Application.Deliveries;
using BuildPro.Domain.Deliveries;

namespace BuildPro.UnitTests.Deliveries;

public sealed class ReceivingTests
{
    [Theory]
    [InlineData("0", "0", "SHORTAGE", 3)]
    [InlineData("2.125", "2.125", "SHORTAGE", 0.875)]
    [InlineData("4.050", "3.000", "EXCESS", 1.050)]
    public void Receipt_keeps_actual_and_calculates_automatic_discrepancy(string actual, string accepted, string type, double difference)
    {
        var terms = ReceivingTerms.Parse(new(actual, accepted, []), 3.000m, 5m);
        Assert.Equal(decimal.Parse(actual, System.Globalization.CultureInfo.InvariantCulture), terms.Received);
        var entry = Assert.Single(terms.Discrepancies);
        Assert.Equal(type, entry.Type);
        Assert.Equal((decimal)difference, entry.Amount);
    }

    [Fact]
    public void Confirmed_line_cannot_change_quantities_identity_or_time()
    {
        var shipment = new Delivery(Guid.NewGuid(), null);
        var line = new DeliveryItem(shipment, Guid.NewGuid(), 3m);
        var engineer = Guid.NewGuid();
        var now = DateTime.UtcNow;
        Assert.Throws<InvalidOperationException>(() => line.Confirm(shipment, 4m, 3m, engineer, now));
        shipment.Dispatch(now);
        shipment.RecordArrival(now);
        line.Confirm(shipment, 4m, 3m, engineer, now);
        Assert.Throws<InvalidOperationException>(() => line.Confirm(shipment, 2m, 2m, Guid.NewGuid(), now.AddHours(1)));
        Assert.Equal(4m, line.ReceivedQuantity);
        Assert.Equal(3m, line.AcceptedQuantity);
        Assert.Equal(engineer, line.ReceivedByUserId);
        Assert.Equal(now, line.ReceivedAt);
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("1.0000")]
    [InlineData("01")]
    [InlineData("-1")]
    [InlineData("1e2")]
    public void Receipt_requires_exact_nonnegative_quantity_strings(string value) =>
        Assert.Equal(422, Assert.Throws<DeliveryError>(() => ReceivingTerms.Parse(new(value, "0", []), 1m, 1m)).Status);
}
