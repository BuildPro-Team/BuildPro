using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Rfqs;

namespace BuildPro.Application.Rfqs;

public readonly record struct RfqActor(Guid UserId, Guid? OrganizationId);
public sealed record RfqSourceInput(Guid MaterialRequestItemId, string? AllocatedQuantity);
public sealed record RfqSourceSelection(Guid MaterialRequestItemId, RequestedQuantity Quantity);
public sealed record RfqDraft(RfqDraftTerms Terms, RfqSourceSelection[] Sources, Guid[] SupplierIds);
public sealed record RfqPageQuery(int Page = 1, int PageSize = 25)
{
    public int Offset
    {
        get
        {
            if (Page is < 1 or > 10000 || PageSize is < 1 or > 100)
                throw new RfqError(400, "RFQ_INVALID_PAGE");
            return (Page - 1) * PageSize;
        }
    }
}
public sealed record RfqPageInfo(int Number, int Size, long TotalItems, long TotalPages);
public sealed record RfqPage<T>(IReadOnlyList<T> Data, RfqPageInfo Page);
public sealed record RfqBuyerPage(IReadOnlyList<RfqSummary> Data, RfqPageInfo Page, bool CanCreate);
public sealed record RfqSummary(Guid RfqId, string Title, string CurrencyCode, string Status, DateTime SubmissionDeadline);
public sealed record RfqLine(Guid RfqItemId, Guid MaterialId, string MaterialName, string RequestedQuantity, string Unit,
    DateOnly? RequiredDeliveryDate, string? Specification);
public sealed record RfqSource(Guid RfqItemId, Guid MaterialRequestId, Guid MaterialRequestItemId, string AllocatedQuantity);
public sealed record RfqSupplier(Guid SupplierId, string CompanyName, DateTime InvitedAt, string Status);
public sealed record RfqDemand(Guid MaterialRequestId, Guid MaterialRequestItemId, Guid MaterialId, string MaterialName,
    string ApprovedQuantity, string AvailableQuantity, string Unit, DateOnly? RequiredDeliveryDate, string? Specification);
public sealed record RfqBuyerDetail(Guid RfqId, Guid ProjectId, string Title, string CurrencyCode, string Status,
    DateTime SubmissionDeadline, DateTime CreatedAt, IReadOnlyList<RfqLine> Items, IReadOnlyList<RfqSource> Sources,
    IReadOnlyList<RfqSupplier> Suppliers, bool CanEdit, bool CanIssue, bool CanCancel);
public sealed record RfqSupplierDetail(Guid RfqId, string Title, string CurrencyCode, string Status, DateTime SubmissionDeadline,
    IReadOnlyList<RfqLine> Items);
public sealed record VersionedRfq(RfqBuyerDetail Detail, string Revision);

public sealed class RfqError(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;

    public static RfqError Denied() => new(403, "ACCESS_DENIED");
    public static RfqError Missing() => new(404, "RESOURCE_NOT_FOUND");
    public static RfqError Invalid(string field) => new(422, "RFQ_VALIDATION_FAILED", field);
    public static RfqError Conflict(string code) => new(409, code);
    public static RfqError Unavailable() => new(503, "RFQ_UNAVAILABLE");
}

public static class RfqDraftValidation
{
    public const int MaxSources = 200;
    public const int MaxSuppliers = 100;

    public static RfqDraft Parse(string? title, string? currencyCode, string? deadline,
        RfqSourceInput?[]? sources, Guid[]? suppliers)
    {
        if (title is null) throw RfqError.Invalid("title");
        if (currencyCode is null || !RfqCurrencies.Contains(currencyCode))
            throw RfqError.Invalid("currencyCode");
        if (deadline is null || deadline.Length is < 20 or > 33
            || (!deadline.EndsWith('Z') && deadline[^6] is not ('+' or '-'))
            || !DateTimeOffset.TryParseExact(deadline,
                ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp))
            throw RfqError.Invalid("submissionDeadline");
        if (sources is null || sources.Length > MaxSources) throw RfqError.Invalid("sources");
        if (suppliers is null || suppliers.Length > MaxSuppliers || suppliers.Contains(Guid.Empty)
            || suppliers.Distinct().Count() != suppliers.Length)
            throw RfqError.Invalid("supplierIds");

        var selections = new List<RfqSourceSelection>(sources.Length);
        var selected = new HashSet<Guid>();
        foreach (var source in sources)
        {
            if (source is null || source.MaterialRequestItemId == Guid.Empty || !selected.Add(source.MaterialRequestItemId)
                || !RequestedQuantity.TryParse(source.AllocatedQuantity, out var quantity))
                throw RfqError.Invalid("sources");
            selections.Add(new(source.MaterialRequestItemId, quantity));
        }

        // PostgreSQL timestamps carry microseconds. Normalize before deadline comparisons and responses.
        var utc = timestamp.UtcDateTime;
        utc = utc.AddTicks(-(utc.Ticks % 10));
        try { return new(new(title, currencyCode, utc), selections.ToArray(), suppliers); }
        catch (ArgumentException error) when (error.ParamName == "title") { throw RfqError.Invalid("title"); }
    }
}

public static class RfqRevision
{
    private const string Prefix = "rfq-v1.";

    public static string Create(RfqBuyerDetail detail, uint xmin)
    {
        var representation = JsonSerializer.SerializeToUtf8Bytes(new { detail, xmin });
        return Prefix + Convert.ToHexStringLower(SHA256.HashData(representation));
    }

    public static void Require(string? ifMatch, string current)
    {
        if (ifMatch is null) throw new RfqError(428, "RFQ_PRECONDITION_REQUIRED");
        var prefix = "\"" + Prefix;
        if (ifMatch.Length != prefix.Length + 65 || !ifMatch.StartsWith(prefix, StringComparison.Ordinal)
            || ifMatch[^1] != '"' || ifMatch.AsSpan(prefix.Length, 64).IndexOfAnyExcept("0123456789abcdef") >= 0)
            throw new RfqError(400, "RFQ_INVALID_PRECONDITION");
        if (!ifMatch.AsSpan(1, ifMatch.Length - 2).SequenceEqual(current))
            throw new RfqError(412, "RFQ_VERSION_CONFLICT");
    }
}

public interface IRfqStore
{
    Task<RfqBuyerPage> ListBuyerAsync(RfqActor actor, Guid projectId, RfqPageQuery page, CancellationToken ct);
    Task<RfqPage<RfqDemand>> ListDemandAsync(RfqActor actor, Guid projectId, RfqPageQuery page, CancellationToken ct);
    Task<VersionedRfq> BuyerDetailAsync(RfqActor actor, Guid rfqId, CancellationToken ct);
    Task<RfqPage<RfqSummary>> ListInvitedAsync(RfqActor actor, RfqPageQuery page, CancellationToken ct);
    Task<RfqSupplierDetail> InvitedDetailAsync(RfqActor actor, Guid rfqId, CancellationToken ct);
    Task<VersionedRfq> CreateAsync(RfqActor actor, Guid projectId, RfqDraft draft, CancellationToken ct);
    Task<VersionedRfq> ReplaceAsync(RfqActor actor, Guid rfqId, string? ifMatch, RfqDraft draft, CancellationToken ct);
    Task<VersionedRfq> IssueAsync(RfqActor actor, Guid rfqId, string? ifMatch, CancellationToken ct);
    Task<VersionedRfq> CancelAsync(RfqActor actor, Guid rfqId, string? ifMatch, CancellationToken ct);
}

public static class RfqCodes
{
    public static string Status(RfqStatus status) => status switch
    {
        RfqStatus.Draft => "DRAFT", RfqStatus.Issued => "ISSUED", RfqStatus.Cancelled => "CANCELLED",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    public static string Invitation(RfqInvitationStatus status) => status switch
    {
        RfqInvitationStatus.Pending => "PENDING", RfqInvitationStatus.Invited => "INVITED", RfqInvitationStatus.Revoked => "REVOKED",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    public static string Quantity(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
