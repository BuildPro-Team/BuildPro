using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using BuildPro.Application.Rfqs;

namespace BuildPro.Application.PurchaseOrders;

public sealed record OrderLineInput(Guid QuotationItemId, string? OrderedQuantity);
public sealed record IssueOrderInput(Guid QuotationId, OrderLineInput?[]? Items);
public sealed record ComparisonLine(Guid QuotationItemId, Guid RfqItemId, string MaterialName, string Unit,
    string OfferedQuantity, string UnitPrice, int? EstimatedDeliveryDays);
public sealed record ComparisonOffer(Guid QuotationId, string SupplierName, string? PaymentTerms, IReadOnlyList<ComparisonLine> Items);
public sealed record ComparisonDemand(Guid RfqItemId, string MaterialName, string Unit, string RequestedQuantity, string RemainingQuantity, DateOnly? RequiredDeliveryDate, string? Specification);
public sealed record OrderComparison(Guid RfqId, string Title, string RfqStatus, string CurrencyCode, DateTime SubmissionDeadline, bool CanIssue,
    IReadOnlyList<ComparisonDemand> Demand, IReadOnlyList<ComparisonOffer> Offers);
public sealed record VersionedComparison(OrderComparison Detail, string Revision);
public sealed record OrderSummary(Guid PurchaseOrderId, string PoNumber, string RfqTitle, string SupplierName, string CurrencyCode,
    string Status, DateTime OrderedAt);
public sealed record OrderLine(Guid PurchaseOrderItemId, string MaterialName, string Unit, string OrderedQuantity, string UnitPrice, string LineTotal, int? EstimatedDeliveryDays, string? Specification);
public sealed record OrderDetail(OrderSummary Order, IReadOnlyList<OrderLine> Items, string Total, string? PaymentTerms);

public interface IPurchaseOrderStore
{
    Task<VersionedComparison> CompareAsync(RfqActor actor, Guid rfqId, CancellationToken ct);
    Task<OrderDetail> IssueAsync(RfqActor actor, Guid rfqId, string? ifMatch, IssueOrderInput input, CancellationToken ct);
    Task<RfqPage<OrderSummary>> ListAsync(RfqActor actor, bool supplier, int page, int pageSize, CancellationToken ct);
    Task<OrderDetail> DetailAsync(RfqActor actor, bool supplier, Guid orderId, CancellationToken ct);
}

public sealed class PurchaseOrderError(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;
    public static PurchaseOrderError Denied() => new(403, "ACCESS_DENIED");
    public static PurchaseOrderError Missing() => new(404, "RESOURCE_NOT_FOUND");
    public static PurchaseOrderError Invalid(string field) => new(422, "PO_VALIDATION_FAILED", field);
    public static PurchaseOrderError Conflict(string code) => new(409, code);
}

public static class PurchaseOrderRevision
{
    private const string Prefix = "po-selection-v1.";
    public static VersionedComparison From(OrderComparison detail) =>
        new(detail, Prefix + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(detail))));
    public static void Require(string? supplied, string current)
    {
        if (supplied is null) throw new PurchaseOrderError(428, "PO_PRECONDITION_REQUIRED");
        var prefix = "\"" + Prefix;
        if (supplied.Length != prefix.Length + 65 || !supplied.StartsWith(prefix, StringComparison.Ordinal)
            || supplied[^1] != '"' || supplied.AsSpan(prefix.Length, 64).IndexOfAnyExcept("0123456789abcdef") >= 0)
            throw new PurchaseOrderError(400, "PO_INVALID_PRECONDITION");
        if (!supplied.AsSpan(1, supplied.Length - 2).SequenceEqual(current))
            throw new PurchaseOrderError(412, "PO_VERSION_CONFLICT");
    }
}

public static class PurchaseOrderAmounts
{
    public static BigInteger Product(decimal quantity, decimal price) =>
        new BigInteger(quantity * 1000m) * new BigInteger(price * 10000m);

    public static string Format(BigInteger scaled)
    {
        var whole = BigInteger.DivRem(scaled, 10000000, out var remainder).ToString(CultureInfo.InvariantCulture);
        if (remainder.IsZero) return whole;
        return whole + "." + remainder.ToString("D7", CultureInfo.InvariantCulture).TrimEnd('0');
    }
}
