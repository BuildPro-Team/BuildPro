using System.Globalization;
using BuildPro.Domain.MaterialRequests;

namespace BuildPro.Application.MaterialRequests;

/// <summary>
/// Input validation happens here, before any store call; stores own locking, authorization,
/// revision comparison and state rules inside one transaction.
/// </summary>
public sealed class MaterialRequestService(IMaterialRequestStore commands, IMaterialRequestQueries queries)
{
    public const int DefaultPageSize = 25;
    public const int MaximumPageSize = 100;

    public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>> ListAsync(
        MaterialRequestActor actor, Guid projectId, MaterialRequestQuery query, CancellationToken ct)
    {
        string? field = query.Page < 1 || (long)(query.Page - 1) * query.PageSize > int.MaxValue ? "page"
            : query.PageSize is < 1 or > MaximumPageSize ? "pageSize"
            : query.Status is not null && !MaterialRequestStatusCodes.All.Contains(query.Status, StringComparer.Ordinal) ? "status"
            : null;
        return field is null
            ? queries.ListAsync(actor, projectId, query, ct)
            : Fail<MaterialRequestPage<MaterialRequestSummaryView>>(MaterialRequestErrorKind.InvalidRequest, field);
    }

    public Task<MaterialRequestError?> AuthorizeWriteAsync(MaterialRequestActor actor, MaterialRequestWriteTarget target, CancellationToken ct) =>
        commands.AuthorizeWriteAsync(actor, target, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DetailAsync(MaterialRequestActor actor, Guid requestId, CancellationToken ct) =>
        queries.DetailAsync(actor, requestId, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> CreateAsync(MaterialRequestActor actor, Guid projectId,
        string? requiredDate, string? taskId, CancellationToken ct)
    {
        if (!TryTask(taskId, out var task)) return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "taskId");
        if (!TryDate(requiredDate, out var date)) return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "requiredDate");
        return commands.CreateAsync(actor, projectId, new(date, task, task is not null), ct);
    }

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> UpdateHeaderAsync(MaterialRequestActor actor, Guid requestId,
        string revision, string? requiredDate, CancellationToken ct) =>
        UpdateHeaderAsync(actor, requestId, revision, requiredDate, true, null, false, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> UpdateHeaderAsync(MaterialRequestActor actor, Guid requestId,
        string revision, string? requiredDate, bool changeDate, string? taskId, bool changeTask, CancellationToken ct)
    {
        if (!TryTask(taskId, out var task)) return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "taskId");
        if (!TryDate(requiredDate, out var date)) return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "requiredDate");
        return commands.UpdateHeaderAsync(actor, requestId, revision, new(date, task, changeTask, changeDate), ct);
    }

    private static bool TryTask(string? input, out Guid? task)
    {
        task = null;
        if (input is null) return true;
        if (!Guid.TryParseExact(input, "D", out var id) || id == Guid.Empty) return false;
        task = id;
        return true;
    }

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> AddItemAsync(MaterialRequestActor actor, Guid requestId,
        string revision, string? materialId, string? requestedQuantity, string? specification, CancellationToken ct)
    {
        if (!Guid.TryParseExact(materialId, "D", out var material) || material == Guid.Empty)
            return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "materialId");
        if (!RequestedQuantity.TryParse(requestedQuantity, out var quantity))
            return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "requestedQuantity");
        if (!TrySpecification(specification, out var normalized))
            return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "specification");
        return commands.AddItemAsync(actor, requestId, revision, new(material, quantity, normalized), ct);
    }

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> ChangeItemAsync(MaterialRequestActor actor, Guid itemId, string revision,
        bool quantitySupplied, string? requestedQuantity, bool specificationSupplied, string? specification, CancellationToken ct)
    {
        RequestedQuantity? quantity = null;
        if (quantitySupplied)
        {
            if (!RequestedQuantity.TryParse(requestedQuantity, out var parsed))
                return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "requestedQuantity");
            quantity = parsed;
        }
        string? normalized = null;
        if (specificationSupplied && !TrySpecification(specification, out normalized))
            return Fail<VersionedMaterialRequest>(MaterialRequestErrorKind.Validation, "specification");
        return commands.ChangeItemAsync(actor, itemId, revision, new(quantity, specificationSupplied, normalized), ct);
    }

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> RemoveItemAsync(MaterialRequestActor actor, Guid itemId, string revision, CancellationToken ct) =>
        commands.RemoveItemAsync(actor, itemId, revision, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DecideAsync(MaterialRequestActor actor, Guid requestId,
        string revision, MaterialRequestDecisionKind kind, string? comments, CancellationToken ct) =>
        commands.DecideAsync(actor, requestId, revision, kind, comments, ct);

    public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>> HistoryAsync(
        MaterialRequestActor actor, Guid requestId, int page, int pageSize, CancellationToken ct) =>
        queries.HistoryAsync(actor, requestId, page, pageSize, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> SubmitAsync(MaterialRequestActor actor, Guid requestId, string revision, CancellationToken ct) =>
        commands.SubmitAsync(actor, requestId, revision, ct);

    /// <summary>Strict date-only "YYYY-MM-DD"; null clears. Past dates are valid (same as the Task due-date rule).</summary>
    public static bool TryDate(string? text, out DateOnly? date)
    {
        date = null;
        if (text is null) return true;
        if (text.Length != 10 || !DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return false;
        date = parsed;
        return true;
    }

    private static bool TrySpecification(string? text, out string? normalized)
    {
        try { normalized = MaterialRequestItem.NormalizeSpecification(text); return true; }
        catch (ArgumentException) { normalized = null; return false; }
    }

    private static Task<MaterialRequestOutcome<T>> Fail<T>(MaterialRequestErrorKind kind, string? field) =>
        Task.FromResult(MaterialRequestOutcome<T>.Fail(kind, field));
}
