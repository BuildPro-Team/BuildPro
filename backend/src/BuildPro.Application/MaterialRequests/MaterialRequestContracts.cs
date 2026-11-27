using BuildPro.Domain.MaterialRequests;

namespace BuildPro.Application.MaterialRequests;

// Internal-layer contracts; authorization is always re-established by the stores.
public sealed record MaterialRequestActor(Guid UserId, Guid? OrganizationId);

public sealed record MaterialRequestItemView(Guid MaterialRequestItemId, Guid MaterialId, string MaterialName,
    string RequestedQuantity, string Unit, string? Specification);

public sealed record MaterialRequestView(Guid MaterialRequestId, Guid ProjectId, Guid RequestedByUserId, string RequestedByName,
    string Status, DateOnly? RequiredDate, DateTime CreatedAt, IReadOnlyList<MaterialRequestItemView> Items);

public sealed record MaterialRequestSummaryView(Guid MaterialRequestId, Guid ProjectId, Guid RequestedByUserId, string RequestedByName,
    string Status, DateOnly? RequiredDate, DateTime CreatedAt, int ItemCount);

public sealed record VersionedMaterialRequest(MaterialRequestView Value, string Revision);

public sealed record MaterialRequestPageMetadata(int Number, int Size, long TotalItems, long TotalPages);
public sealed record MaterialRequestPage<T>(IReadOnlyList<T> Data, MaterialRequestPageMetadata Page);
public sealed record MaterialRequestQuery(int Page, int PageSize, string? Status)
{
    public int Offset => (Page - 1) * PageSize;
}

public enum MaterialRequestErrorKind
{
    InvalidRequest, Validation, Empty, Forbidden, NotFound, InvalidTransition, ItemExists, StaleRevision, Unavailable
}

public sealed record MaterialRequestError(MaterialRequestErrorKind Kind, string? Field = null);

public sealed record MaterialRequestOutcome<T>(T? Value, MaterialRequestError? Error)
{
    public bool IsSuccess => Error is null;
    public static MaterialRequestOutcome<T> Success(T value) => new(value, null);
    public static MaterialRequestOutcome<T> Fail(MaterialRequestErrorKind kind, string? field = null) => new(default, new(kind, field));
}

/// <summary>Header fields a create or header PATCH may set. Priority and Task linkage are deferred (see contract §11).</summary>
public sealed record MaterialRequestHeader(DateOnly? RequiredDate);

public sealed record NewMaterialRequestItem(Guid MaterialId, RequestedQuantity Quantity, string? Specification);

/// <summary>Line PATCH: an absent property is unchanged; Specification present-with-null clears it.</summary>
public sealed record MaterialRequestItemChange(RequestedQuantity? Quantity, bool ChangeSpecification, string? Specification);

/// <summary>The resource a write addresses: exactly one of Project (create), Request or Item.</summary>
public sealed record MaterialRequestWriteTarget(Guid? ProjectId, Guid? RequestId, Guid? ItemId, bool ManagerDecision = false);

public interface IMaterialRequestStore
{
    /// <summary>
    /// Early resource authorization for error precedence (contract §11): returns NotFound (concealed),
    /// Forbidden (in-scope reader / non-originator) or Unavailable, else null. Advisory only: it uses
    /// the same access rule the command re-establishes under locks, so the command stays authoritative.
    /// </summary>
    Task<MaterialRequestError?> AuthorizeWriteAsync(MaterialRequestActor actor, MaterialRequestWriteTarget target, CancellationToken ct);

    Task<MaterialRequestOutcome<VersionedMaterialRequest>> CreateAsync(MaterialRequestActor actor, Guid projectId, MaterialRequestHeader header, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> UpdateHeaderAsync(MaterialRequestActor actor, Guid requestId, string expectedRevision, MaterialRequestHeader header, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> AddItemAsync(MaterialRequestActor actor, Guid requestId, string expectedRevision, NewMaterialRequestItem item, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> ChangeItemAsync(MaterialRequestActor actor, Guid itemId, string expectedRevision, MaterialRequestItemChange change, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> RemoveItemAsync(MaterialRequestActor actor, Guid itemId, string expectedRevision, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> DecideAsync(MaterialRequestActor actor, Guid requestId,
        string expectedRevision, MaterialRequestDecisionKind kind, string? comments, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> SubmitAsync(MaterialRequestActor actor, Guid requestId, string expectedRevision, CancellationToken ct);
}

public interface IMaterialRequestQueries
{
    Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>> HistoryAsync(
        MaterialRequestActor actor, Guid requestId, int page, int pageSize, CancellationToken ct);
    Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>> ListAsync(MaterialRequestActor actor, Guid projectId, MaterialRequestQuery query, CancellationToken ct);
    Task<MaterialRequestOutcome<VersionedMaterialRequest>> DetailAsync(MaterialRequestActor actor, Guid requestId, CancellationToken ct);
}
