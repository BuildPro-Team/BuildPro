namespace BuildPro.Application.Projects;

public sealed record ProjectPageMetadata(int Number, int Size, long TotalItems, long TotalPages);
public sealed record ProjectPage<T>(IReadOnlyList<T> Data, ProjectPageMetadata Page);
public sealed record EligibleProjectUser(Guid UserId, string FullName, string[] BuyerRoles);
public sealed record ProjectQuery(string? Search, int Page, int PageSize, bool Descending, string? Status = null)
{
    public int Offset => (Page - 1) * PageSize;
}

public enum ProjectErrorKind { InvalidRequest, Validation, Forbidden, NotFound, InvalidTransition, MemberExists, UnfinishedTasks, UnfulfilledPurchaseOrders, MemberAssignedTask, StaleRevision, Unavailable }
public sealed record ProjectError(ProjectErrorKind Kind, string? Field = null);
public sealed record ProjectOutcome<T>(T? Value, ProjectError? Error)
{
    public bool IsSuccess => Error is null;
    public static ProjectOutcome<T> Success(T value) => new(value, null);
    public static ProjectOutcome<T> Fail(ProjectErrorKind kind, string? field = null) => new(default, new(kind, field));
}

public interface IProjectQueries
{
    Task<ProjectOutcome<ProjectPage<ProjectView>>> ListAsync(ProjectActor actor, ProjectQuery query, CancellationToken ct);
    Task<ProjectOutcome<VersionedProject<ProjectView>>> DetailAsync(ProjectActor actor, Guid projectId, CancellationToken ct);
    Task<ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>> MembersAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct);
    Task<ProjectOutcome<ProjectPage<EligibleProjectUser>>> EligibleAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct);
}
