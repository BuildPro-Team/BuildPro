using System.Text.Json.Serialization;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.MaterialRequests;

namespace BuildPro.Api.MaterialRequests;

// Draft wire contract. Registration, authorization and routing await independent review.
internal sealed class MaterialRequestDecisionBodyAttribute() : MaterialRequestBodyAttribute("comments")
{
    protected override bool RequireApplicationJson => true;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class MaterialRequestDecisionRequest
{
    public string? Comments { get; init; }
    public override string ToString() => nameof(MaterialRequestDecisionRequest);
}

internal sealed record MaterialRequestDecisionResponse(Guid MaterialRequestDecisionId, Guid MaterialRequestId,
    Guid DecidedByUserId, string Decision, string? Comments, DateTime DecidedAt)
{
    public override string ToString() => nameof(MaterialRequestDecisionResponse);

    internal static MaterialRequestDecisionResponse From(MaterialRequestDecision decision) =>
        new(decision.Id, decision.MaterialRequestId, decision.DecidedByUserId, decision.Kind switch
        {
            MaterialRequestDecisionKind.Approved => MaterialRequestStatusCodes.Approved,
            MaterialRequestDecisionKind.Rejected => MaterialRequestStatusCodes.Rejected,
            MaterialRequestDecisionKind.ModificationRequested => MaterialRequestStatusCodes.ModificationRequested,
            _ => throw new ArgumentOutOfRangeException(nameof(decision))
        }, decision.Comments, decision.DecidedAt);
}

internal sealed record MaterialRequestDecisionPageResponse(IReadOnlyList<MaterialRequestDecisionResponse> Data,
    MaterialRequestPageMetadata Page)
{
    internal static MaterialRequestDecisionPageResponse From(MaterialRequestPage<MaterialRequestDecision> result) =>
        new(result.Data.Select(MaterialRequestDecisionResponse.From).ToArray(), result.Page);
}
