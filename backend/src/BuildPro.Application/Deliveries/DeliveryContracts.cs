using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Deliveries;
using BuildPro.Domain.MaterialRequests;

namespace BuildPro.Application.Deliveries;

public sealed record ShipmentLineInput(Guid PurchaseOrderItemId, string? ShippedQuantity);
public sealed record ShipmentInput(DateOnly? ExpectedDeliveryDate, ShipmentLineInput?[]? Items);
public sealed record DiscrepancyInput(string? Type, string? AffectedQuantity, string? Description);
public sealed record ReceiptInput(string? ReceivedQuantity, string? AcceptedQuantity, DiscrepancyInput?[]? Discrepancies);
public enum LogisticsAction { ExpectedDate, Dispatch, Arrival }

public sealed record DeliveryOrder(Guid PurchaseOrderId, string PoNumber, string RfqTitle, string SupplierName);
public sealed record FulfillmentLine(Guid PurchaseOrderItemId, string MaterialName, string Unit, string? Specification,
    string OrderedQuantity, string ShippedQuantity, string ReceivedQuantity, string AcceptedQuantity,
    string RemainingQuantity, string AvailableToShip);
public sealed record ShipmentSummary(Guid DeliveryId, DeliveryOrder Order, string Status, DateOnly? ExpectedDeliveryDate,
    DateTime? DispatchedAt, DateTime? DeliveredAt, int ItemCount, int ConfirmedCount);
public sealed record ShipmentDiscrepancy(string Type, string AffectedQuantity, string? Description);
public sealed record ShipmentLine(Guid DeliveryItemId, Guid PurchaseOrderItemId, string MaterialName, string Unit, string? Specification,
    string ShippedQuantity, string? ReceivedQuantity, string? AcceptedQuantity, Guid? ReceivedByUserId, string? ReceiverName,
    DateTime? ReceivedAt, IReadOnlyList<ShipmentDiscrepancy> Discrepancies);
public sealed record ShipmentDetail(ShipmentSummary Shipment, IReadOnlyList<ShipmentLine> Items, IReadOnlyList<FulfillmentLine> Fulfillment,
    bool CanSetExpectedDate, bool CanDispatch, bool CanMarkDelivered, bool CanReceive);
public sealed record FulfillmentView(DeliveryOrder Order, IReadOnlyList<FulfillmentLine> Lines, IReadOnlyList<ShipmentSummary> Shipments, bool CanCreate);
public sealed record VersionedDelivery<T>(T Detail, string Revision);

public interface IDeliveryStore
{
    Task<RfqPage<ShipmentSummary>> ListAsync(RfqActor actor, bool supplier, int page, int pageSize, CancellationToken ct);
    Task<VersionedDelivery<FulfillmentView>> FulfillmentAsync(RfqActor actor, bool supplier, Guid orderId, CancellationToken ct);
    Task<VersionedDelivery<ShipmentDetail>> DetailAsync(RfqActor actor, bool supplier, Guid deliveryId, CancellationToken ct);
    Task<VersionedDelivery<ShipmentDetail>> CreateAsync(RfqActor actor, Guid orderId, string? version, ShipmentInput input, CancellationToken ct);
    Task<VersionedDelivery<ShipmentDetail>> UpdateAsync(RfqActor actor, Guid deliveryId, string? version, LogisticsAction action,
        DateOnly? date, CancellationToken ct);
    Task<VersionedDelivery<ShipmentDetail>> ReceiveAsync(RfqActor actor, Guid deliveryId, Guid lineId, string? version,
        ReceiptInput input, CancellationToken ct);
}

public sealed class DeliveryError(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;
    public static DeliveryError Denied() => new(403, "ACCESS_DENIED");
    public static DeliveryError Missing() => new(404, "RESOURCE_NOT_FOUND");
    public static DeliveryError Invalid(string field) => new(422, "DELIVERY_VALIDATION_FAILED", field);
    public static DeliveryError Conflict(string code) => new(409, code);
}

public static class DeliveryRevision
{
    private const string Prefix = "delivery-v1.";
    public static VersionedDelivery<T> From<T>(T detail) =>
        new(detail, Prefix + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(detail))));

    public static void Require(string? supplied, string expected)
    {
        if (supplied is null) throw new DeliveryError(428, "DELIVERY_PRECONDITION_REQUIRED");
        var prefix = "\"" + Prefix;
        if (supplied.Length != prefix.Length + 65 || !supplied.StartsWith(prefix, StringComparison.Ordinal) ||
            supplied[^1] != '"' || supplied.AsSpan(prefix.Length, 64).IndexOfAnyExcept("0123456789abcdef") >= 0)
            throw new DeliveryError(400, "DELIVERY_INVALID_PRECONDITION");
        if (!supplied.AsSpan(1, supplied.Length - 2).SequenceEqual(expected))
            throw new DeliveryError(412, "DELIVERY_VERSION_CONFLICT");
    }
}

public sealed record DiscrepancyTerms(string Type, decimal Amount, string? Description);

public sealed record ReceivingTerms(decimal Received, decimal Accepted, IReadOnlyList<DiscrepancyTerms> Discrepancies)
{
    public static ReceivingTerms Parse(ReceiptInput input, decimal shipped, decimal remaining)
    {
        var received = Nonnegative(input.ReceivedQuantity, "receivedQuantity");
        var accepted = Nonnegative(input.AcceptedQuantity, "acceptedQuantity");
        if (accepted > Math.Min(received, Math.Min(shipped, remaining)))
            throw DeliveryError.Invalid("acceptedQuantity");

        var entries = input.Discrepancies ?? [];
        if (entries.Length > 4) throw DeliveryError.Invalid("discrepancies");
        var discrepancies = new List<DiscrepancyTerms>(entries.Length + 1);
        var types = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry?.Type is not { } type || !DeliveryDiscrepancy.IsManual(type) || !types.Add(type) ||
                !RequestedQuantity.TryParse(entry.AffectedQuantity, out var quantity) || entry.Description is { Length: > 2000 } ||
                entry.Description?.Contains('\0') == true)
                throw DeliveryError.Invalid("discrepancies");

            var description = entry.Description?.Trim();
            discrepancies.Add(new(type, quantity.Value, string.IsNullOrEmpty(description) ? null : description));
        }

        if (discrepancies.Sum(x => x.Amount) != Math.Min(received, shipped) - accepted)
            throw new DeliveryError(422, "DELIVERY_UNRECONCILED", "discrepancies");
        if (received < shipped) discrepancies.Add(new(DeliveryDiscrepancy.Shortage, shipped - received, null));
        if (received > shipped) discrepancies.Add(new(DeliveryDiscrepancy.Excess, received - shipped, null));
        return new(received, accepted, discrepancies);
    }

    private static decimal Nonnegative(string? value, string field)
    {
        if (RequestedQuantity.TryParse(value, out var positive)) return positive.Value;
        if (value is "0" or "0.0" or "0.00" or "0.000") return decimal.Parse(value, CultureInfo.InvariantCulture);
        throw DeliveryError.Invalid(field);
    }
}
