using BuildPro.Application.Projects;

namespace BuildPro.Infrastructure.Projects;

public sealed class UnavailableProjectStore : IProjectStore, IProjectQueries
{
    public Task<ProjectResult> CreateAsync(ProjectActor actor, string name, CancellationToken cancellationToken = default) => Command();
    public Task<ProjectResult> RenameAsync(ProjectActor actor, Guid projectId, string expectedRevision, string name, CancellationToken cancellationToken = default) => Command();
    public Task<ProjectResult> CompleteAsync(ProjectActor actor, Guid projectId, string expectedRevision, CancellationToken cancellationToken = default) => Command();
    public Task<ProjectResult> AddMemberAsync(ProjectActor actor, Guid projectId, Guid userId, CancellationToken cancellationToken = default) => Command();
    public Task<ProjectResult> RemoveMemberAsync(ProjectActor actor, Guid projectId, Guid userId, string expectedRevision, CancellationToken cancellationToken = default) => Command();
    public Task<ProjectOutcome<ProjectPage<ProjectView>>> ListAsync(ProjectActor actor, ProjectQuery query, CancellationToken ct) => Read<ProjectPage<ProjectView>>();
    public Task<ProjectOutcome<VersionedProject<ProjectView>>> DetailAsync(ProjectActor actor, Guid projectId, CancellationToken ct) => Read<VersionedProject<ProjectView>>();
    public Task<ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>> MembersAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) => Read<ProjectPage<VersionedProject<ProjectMemberView>>>();
    public Task<ProjectOutcome<ProjectPage<EligibleProjectUser>>> EligibleAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) => Read<ProjectPage<EligibleProjectUser>>();
    private static Task<ProjectResult> Command() => Task.FromResult(ProjectResult.Fail(ProjectFailure.Unavailable));
    private static Task<ProjectOutcome<T>> Read<T>() => Task.FromResult(ProjectOutcome<T>.Fail(ProjectErrorKind.Unavailable));
}
