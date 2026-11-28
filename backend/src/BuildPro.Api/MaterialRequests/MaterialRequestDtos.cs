using System.Text.Json.Serialization;
using BuildPro.Application.MaterialRequests;
using Microsoft.AspNetCore.Authorization;
using BuildPro.Domain.Identity;

namespace BuildPro.Api.MaterialRequests;

public static class MaterialRequestAuthorization
{
    public const string Read = "MaterialRequests.Read";
    public const string Write = "MaterialRequests.Write";
    public const string Decide = "MaterialRequests.Decide";

    public static void AddMaterialRequestPolicies(AuthorizationOptions options)
    {
        // Coarse capability gates only; the stores re-check organization, membership and ownership.
        options.AddPolicy(Read, x => x.RequireAuthenticatedUser().RequireRole(RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer));
        options.AddPolicy(Write, x => x.RequireAuthenticatedUser().RequireRole(RoleCodes.SiteEngineer));
        options.AddPolicy(Decide, x => x.RequireAuthenticatedUser().RequireRole(RoleCodes.Manager));
    }
}

public sealed record MaterialRequestItemResponse(Guid MaterialRequestItemId, Guid MaterialId, string MaterialName,
    string RequestedQuantity, string Unit, string? Specification)
{
    public static MaterialRequestItemResponse From(MaterialRequestItemView item) => new(item.MaterialRequestItemId,
        item.MaterialId, item.MaterialName, item.RequestedQuantity, item.Unit, item.Specification);
}

public sealed record MaterialRequestResponse(Guid MaterialRequestId, Guid ProjectId, Guid RequestedByUserId, string RequestedByName,
    string Status, DateOnly? RequiredDate, DateTime CreatedAt, IReadOnlyList<MaterialRequestItemResponse> Items, Guid? TaskId = null)
{
    public static MaterialRequestResponse From(MaterialRequestView view) => new(view.MaterialRequestId, view.ProjectId,
        view.RequestedByUserId, view.RequestedByName, view.Status, view.RequiredDate, view.CreatedAt,
        view.Items.Select(MaterialRequestItemResponse.From).ToArray(), view.TaskId);
}

public sealed record MaterialRequestSummaryResponse(Guid MaterialRequestId, Guid ProjectId, Guid RequestedByUserId, string RequestedByName,
    string Status, DateOnly? RequiredDate, DateTime CreatedAt, int ItemCount, Guid? TaskId = null)
{
    public static MaterialRequestSummaryResponse From(MaterialRequestSummaryView view) => new(view.MaterialRequestId, view.ProjectId,
        view.RequestedByUserId, view.RequestedByName, view.Status, view.RequiredDate, view.CreatedAt, view.ItemCount, view.TaskId);
}

public sealed record MaterialRequestPageResponse(IReadOnlyList<MaterialRequestSummaryResponse> Data, MaterialRequestPageMetadata Page);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateMaterialRequestRequest
{
    public string? RequiredDate { get; set; }
    public string? TaskId { get; set; }
    public override string ToString() => nameof(CreateMaterialRequestRequest);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateMaterialRequestRequest
{
    public string? RequiredDate { get; set; }
    public string? TaskId { get; set; }
    public override string ToString() => nameof(UpdateMaterialRequestRequest);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AddMaterialRequestItemRequest
{
    public string? MaterialId { get; set; }
    public string? RequestedQuantity { get; set; }
    public string? Specification { get; set; }
    public override string ToString() => nameof(AddMaterialRequestItemRequest);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ChangeMaterialRequestItemRequest
{
    public string? RequestedQuantity { get; set; }
    public string? Specification { get; set; }
    public override string ToString() => nameof(ChangeMaterialRequestItemRequest);
}
