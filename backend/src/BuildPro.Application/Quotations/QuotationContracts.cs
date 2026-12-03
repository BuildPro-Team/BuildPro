using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Quotations;

namespace BuildPro.Application.Quotations;

public sealed record QuotationLineInput(Guid RfqItemId, string? OfferedQuantity, string? UnitPrice, int? EstimatedDeliveryDays);
public sealed record QuotationDraftInput(string? CurrencyCode, string? PaymentTerms, QuotationLineInput?[]? Items);
public sealed record QuotationLine(Guid QuotationItemId, Guid RfqItemId, string MaterialName, string Unit,
    string OfferedQuantity, string UnitPrice, int? EstimatedDeliveryDays);
public sealed record SupplierQuotation(Guid QuotationId, Guid RfqId, string Status, string CurrencyCode,
    string? PaymentTerms, DateTime CreatedAt, DateTime? SubmittedAt, IReadOnlyList<QuotationLine> Items,
    bool CanEdit, bool CanSubmit);
public sealed record VersionedQuotation(SupplierQuotation Detail, string Revision);
public sealed record SupplierQuotationWorkspace(Guid RfqId, string Title, string CurrencyCode,
    DateTime SubmissionDeadline, IReadOnlyList<RfqLine> Items, Guid? QuotationId, bool CanCreate);

public sealed record BuyerQuotationSummary(Guid QuotationId, string SupplierName, DateTime SubmittedAt, int ItemCount);
public sealed record BuyerQuotationPage(Guid RfqId, string Title, string RfqStatus, string CurrencyCode,
    IReadOnlyList<BuyerQuotationSummary> Data, RfqPageInfo Page);
public sealed record BuyerQuotation(Guid QuotationId, Guid RfqId, string Title, string RfqStatus, string SupplierName,
    string CurrencyCode, string? PaymentTerms, DateTime SubmittedAt, IReadOnlyList<QuotationLine> Items);

public interface IQuotationStore
{
    Task<SupplierQuotationWorkspace> SupplierWorkspaceAsync(RfqActor actor, Guid rfqId, CancellationToken ct);
    Task<VersionedQuotation> SupplierDetailAsync(RfqActor actor, Guid quotationId, CancellationToken ct);
    Task<VersionedQuotation> CreateAsync(RfqActor actor, Guid rfqId, QuotationDraftInput draft, CancellationToken ct);
    Task<VersionedQuotation> ReplaceAsync(RfqActor actor, Guid quotationId, string? ifMatch, QuotationDraftInput draft, CancellationToken ct);
    Task<VersionedQuotation> SubmitAsync(RfqActor actor, Guid quotationId, string? ifMatch, CancellationToken ct);
    Task<BuyerQuotationPage> BuyerListAsync(RfqActor actor, Guid rfqId, int page, int pageSize, CancellationToken ct);
    Task<BuyerQuotation> BuyerDetailAsync(RfqActor actor, Guid quotationId, CancellationToken ct);
}

public sealed class QuotationError(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;

    public static QuotationError Denied() => new(403, "ACCESS_DENIED");
    public static QuotationError Missing() => new(404, "RESOURCE_NOT_FOUND");
    public static QuotationError Invalid(string field) => new(422, "QUOTATION_VALIDATION_FAILED", field);
    public static QuotationError Conflict(string code) => new(409, code);
    public static QuotationError Unavailable() => new(503, "QUOTATION_UNAVAILABLE");
}

public sealed partial record QuotationDraft(string? PaymentTerms, IReadOnlyDictionary<Guid, QuotationItemTerms> Lines)
{
    public const int MaxLines = RfqDraftValidation.MaxSources;

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,4})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PriceGrammar();

    public static QuotationDraft Parse(QuotationDraftInput input, string currencyCode, IReadOnlyDictionary<Guid, decimal> requested)
    {
        if (!string.Equals(input.CurrencyCode, currencyCode, StringComparison.Ordinal))
            throw new QuotationError(422, "QUOTATION_CURRENCY_MISMATCH", "currencyCode");
        if (input.Items is null || input.Items.Length > MaxLines)
            throw QuotationError.Invalid("items");

        string? paymentTerms;
        try { paymentTerms = Quotation.NormalizePaymentTerms(input.PaymentTerms); }
        catch (ArgumentException) { throw QuotationError.Invalid("paymentTerms"); }

        var lines = new Dictionary<Guid, QuotationItemTerms>(input.Items.Length);
        foreach (var item in input.Items)
        {
            if (item is null || !requested.TryGetValue(item.RfqItemId, out var max)
                || !RequestedQuantity.TryParse(item.OfferedQuantity, out var quantity) || quantity.Value > max
                || item.UnitPrice is not { Length: <= 20 } price || !PriceGrammar().IsMatch(price)
                || item.EstimatedDeliveryDays is < 0)
                throw QuotationError.Invalid("items");

            var terms = new QuotationItemTerms(quantity.Value,
                decimal.Parse(price, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture),
                item.EstimatedDeliveryDays);
            if (!lines.TryAdd(item.RfqItemId, terms)) throw QuotationError.Invalid("items");
        }
        return new(paymentTerms, lines);
    }
}

public static class QuotationRevision
{
    private const string Prefix = "quote-v1.";

    public static string Create(SupplierQuotation detail, uint xmin) =>
        Prefix + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { detail, xmin })));

    public static void Require(string? ifMatch, string current)
    {
        if (ifMatch is null) throw new QuotationError(428, "QUOTATION_PRECONDITION_REQUIRED");
        var prefix = "\"" + Prefix;
        if (ifMatch.Length != prefix.Length + 65 || !ifMatch.StartsWith(prefix, StringComparison.Ordinal)
            || ifMatch[^1] != '"' || ifMatch.AsSpan(prefix.Length, 64).IndexOfAnyExcept("0123456789abcdef") >= 0)
            throw new QuotationError(400, "QUOTATION_INVALID_PRECONDITION");
        if (!ifMatch.AsSpan(1, ifMatch.Length - 2).SequenceEqual(current))
            throw new QuotationError(412, "QUOTATION_VERSION_CONFLICT");
    }
}
