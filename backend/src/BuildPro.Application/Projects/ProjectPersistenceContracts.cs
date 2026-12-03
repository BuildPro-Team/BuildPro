namespace BuildPro.Application.Projects;

// These internal-layer contracts are not HTTP endpoints or client permission grants.
public sealed record ProjectActor(Guid UserId, Guid? OrganizationId);
public sealed record ProjectView(Guid ProjectId, Guid OrganizationId, string Name, string Status, DateTime CreatedAt);
public sealed record ProjectMemberView(Guid ProjectId, Guid UserId, DateTime JoinedAt, string FullName, string[] BuyerRoles);
public sealed record VersionedProject<T>(T Value, string Revision);
public sealed record ProjectWriteView(VersionedProject<ProjectView> Project, VersionedProject<ProjectMemberView>? Member);
public enum ProjectFailure { Forbidden, NotFound, Validation, InvalidTransition, MemberExists, UnfinishedTasks, UnfulfilledPurchaseOrders, MemberAssignedTask, StaleRevision, Unavailable }
public sealed record ProjectResult(ProjectWriteView? Value, ProjectFailure? Failure)
{
    public bool IsSuccess => Failure is null;
    public static ProjectResult Success(ProjectWriteView value) => new(value, null);
    public static ProjectResult Fail(ProjectFailure failure) => new(null, failure);
}

public interface IProjectStore
{
    Task<ProjectResult> CreateAsync(ProjectActor actor, string name, CancellationToken cancellationToken = default);
    Task<ProjectResult> RenameAsync(ProjectActor actor, Guid projectId, string expectedRevision, string name, CancellationToken cancellationToken = default);
    Task<ProjectResult> CompleteAsync(ProjectActor actor, Guid projectId, string expectedRevision, CancellationToken cancellationToken = default);
    Task<ProjectResult> AddMemberAsync(ProjectActor actor, Guid projectId, Guid userId, CancellationToken cancellationToken = default);
    Task<ProjectResult> RemoveMemberAsync(ProjectActor actor, Guid projectId, Guid userId, string expectedRevision, CancellationToken cancellationToken = default);
}
