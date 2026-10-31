using System.Text.Json.Serialization;
using BuildPro.Application.Projects;

namespace BuildPro.Api.Projects;

public sealed record ProjectResponse(Guid ProjectId, Guid OrganizationId, string Name, string Status, DateTime CreatedAt)
{
    public static ProjectResponse From(ProjectView value) => new(value.ProjectId, value.OrganizationId, value.Name, value.Status, value.CreatedAt);
}
public sealed record ProjectMemberResponse(Guid ProjectId, Guid UserId, DateTime JoinedAt, string FullName, string[] BuyerRoles, string Etag)
{
    public static ProjectMemberResponse From(VersionedProject<ProjectMemberView> member) => new(member.Value.ProjectId,
        member.Value.UserId, member.Value.JoinedAt, member.Value.FullName, member.Value.BuyerRoles, ProjectHttp.Quote(member.Revision));
}
public sealed record EligibleProjectUserResponse(Guid UserId, string FullName, string[] BuyerRoles)
{
    public static EligibleProjectUserResponse From(EligibleProjectUser user) => new(user.UserId, user.FullName, user.BuyerRoles);
}
public sealed record ProjectPageResponse<T>(IReadOnlyList<T> Data, ProjectPageMetadata Page);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ProjectNameRequest
{
    public string? Name { get; set; }
    public override string ToString() => nameof(ProjectNameRequest);
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CompleteProjectRequest
{
    public string? ExpectedProjectRevision { get; set; }
    public override string ToString() => nameof(CompleteProjectRequest);
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AddProjectMemberRequest
{
    public Guid? UserId { get; set; }
    public override string ToString() => nameof(AddProjectMemberRequest);
}
