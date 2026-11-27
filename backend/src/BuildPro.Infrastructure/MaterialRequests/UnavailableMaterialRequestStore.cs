using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.MaterialRequests;

namespace BuildPro.Infrastructure.MaterialRequests;

public sealed class UnavailableMaterialRequestStore : IMaterialRequestStore, IMaterialRequestQueries
{
    public Task<MaterialRequestError?> AuthorizeWriteAsync(MaterialRequestActor actor, MaterialRequestWriteTarget target, CancellationToken ct) =>
        Task.FromResult<MaterialRequestError?>(new(MaterialRequestErrorKind.Unavailable));
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> CreateAsync(MaterialRequestActor actor, Guid projectId, MaterialRequestHeader header, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> UpdateHeaderAsync(MaterialRequestActor actor, Guid requestId, string expectedRevision, MaterialRequestHeader header, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> AddItemAsync(MaterialRequestActor actor, Guid requestId, string expectedRevision, NewMaterialRequestItem item, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> ChangeItemAsync(MaterialRequestActor actor, Guid itemId, string expectedRevision, MaterialRequestItemChange change, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> RemoveItemAsync(MaterialRequestActor actor, Guid itemId, string expectedRevision, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> SubmitAsync(MaterialRequestActor actor, Guid requestId, string expectedRevision, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestSummaryView>>> ListAsync(MaterialRequestActor actor, Guid projectId, MaterialRequestQuery query, CancellationToken ct) => Fail<MaterialRequestPage<MaterialRequestSummaryView>>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DetailAsync(MaterialRequestActor actor, Guid requestId, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DecideAsync(MaterialRequestActor actor, Guid requestId,
        string expectedRevision, MaterialRequestDecisionKind kind, string? comments, CancellationToken ct) => Fail<VersionedMaterialRequest>();
    public Task<MaterialRequestOutcome<MaterialRequestPage<MaterialRequestDecision>>> HistoryAsync(
        MaterialRequestActor actor, Guid requestId, int page, int pageSize, CancellationToken ct) => Fail<MaterialRequestPage<MaterialRequestDecision>>();
    private static Task<MaterialRequestOutcome<T>> Fail<T>() => Task.FromResult(MaterialRequestOutcome<T>.Fail(MaterialRequestErrorKind.Unavailable));
}
