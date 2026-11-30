using System.Buffers;
using System.Text;
using BuildPro.Domain.Projects;

namespace BuildPro.Application.Projects;

public sealed class ProjectService(IProjectStore commands, IProjectQueries queries)
{
    public const int DefaultPageSize = 25;
    public const int MaximumPageSize = 100;

    public Task<ProjectOutcome<ProjectPage<ProjectView>>> ListAsync(ProjectActor actor, ProjectQuery query, CancellationToken ct) =>
        ValidateQuery<ProjectPage<ProjectView>>(query) ?? queries.ListAsync(actor, query with { Search = TrimSearch(query.Search) }, ct);

    public Task<ProjectOutcome<VersionedProject<ProjectView>>> DetailAsync(ProjectActor actor, Guid projectId, CancellationToken ct) =>
        queries.DetailAsync(actor, projectId, ct);

    public Task<ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>> MembersAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) =>
        ValidateQuery<ProjectPage<VersionedProject<ProjectMemberView>>>(query) ?? queries.MembersAsync(actor, projectId, query with { Search = TrimSearch(query.Search) }, ct);

    public Task<ProjectOutcome<ProjectPage<EligibleProjectUser>>> EligibleAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) =>
        ValidateQuery<ProjectPage<EligibleProjectUser>>(query) ?? queries.EligibleAsync(actor, projectId, query with { Search = TrimSearch(query.Search) }, ct);

    public Task<ProjectOutcome<ProjectWriteView>> CreateAsync(ProjectActor actor, string? name, CancellationToken ct) =>
        WithName(name, normalized => commands.CreateAsync(actor, normalized, ct));

    public Task<ProjectOutcome<ProjectWriteView>> RenameAsync(ProjectActor actor, Guid id, string revision, string? name, CancellationToken ct) =>
        WithName(name, normalized => commands.RenameAsync(actor, id, revision, normalized, ct));

    public Task<ProjectOutcome<ProjectWriteView>> CompleteAsync(ProjectActor actor, Guid id, string? revision, CancellationToken ct) =>
        revision?.StartsWith("p-v1.", StringComparison.Ordinal) == true && ProjectRevision.IsWellFormed(revision)
            ? ConvertAsync(commands.CompleteAsync(actor, id, revision, ct))
            : Task.FromResult(ProjectOutcome<ProjectWriteView>.Fail(ProjectErrorKind.Validation, "expectedProjectRevision"));

    public Task<ProjectOutcome<ProjectWriteView>> AddMemberAsync(ProjectActor actor, Guid id, Guid? userId, CancellationToken ct) =>
        userId is null || userId == Guid.Empty
            ? Task.FromResult(ProjectOutcome<ProjectWriteView>.Fail(ProjectErrorKind.Validation, "userId"))
            : ConvertAsync(commands.AddMemberAsync(actor, id, userId.Value, ct));

    public Task<ProjectOutcome<ProjectWriteView>> RemoveMemberAsync(ProjectActor actor, Guid id, Guid userId, string revision, CancellationToken ct) =>
        ConvertAsync(commands.RemoveMemberAsync(actor, id, userId, revision, ct));

    private static Task<ProjectOutcome<ProjectWriteView>> WithName(string? name, Func<string, Task<ProjectResult>> action)
    {
        string normalized;
        try { normalized = ProjectName.Normalize(name!); }
        catch (ArgumentException) { return Task.FromResult(ProjectOutcome<ProjectWriteView>.Fail(ProjectErrorKind.Validation, "name")); }
        return ConvertAsync(action(normalized));
    }

    private static async Task<ProjectOutcome<ProjectWriteView>> ConvertAsync(Task<ProjectResult> task)
    {
        var result = await task;
        if (result.IsSuccess) return ProjectOutcome<ProjectWriteView>.Success(result.Value!);
        return ProjectOutcome<ProjectWriteView>.Fail(result.Failure switch
        {
            ProjectFailure.Forbidden => ProjectErrorKind.Forbidden,
            ProjectFailure.NotFound => ProjectErrorKind.NotFound,
            ProjectFailure.Validation => ProjectErrorKind.Validation,
            ProjectFailure.InvalidTransition => ProjectErrorKind.InvalidTransition,
            ProjectFailure.MemberExists => ProjectErrorKind.MemberExists,
            ProjectFailure.UnfinishedTasks => ProjectErrorKind.UnfinishedTasks,
            ProjectFailure.UnfulfilledPurchaseOrders => ProjectErrorKind.UnfulfilledPurchaseOrders,
            ProjectFailure.MemberAssignedTask => ProjectErrorKind.MemberAssignedTask,
            ProjectFailure.StaleRevision => ProjectErrorKind.StaleRevision,
            _ => ProjectErrorKind.Unavailable
        }, result.Failure == ProjectFailure.Validation ? "name" : null);
    }

    private static Task<ProjectOutcome<T>>? ValidateQuery<T>(ProjectQuery query)
    {
        string? field = query.Page < 1 || (long)(query.Page - 1) * query.PageSize > int.MaxValue ? "page"
            : query.PageSize is < 1 or > MaximumPageSize ? "pageSize"
            : query.Status is not (null or "ACTIVE" or "COMPLETED") ? "status" : null;
        if (field is null)
        {
            var remaining = TrimSearch(query.Search).AsSpan();
            var count = 0;
            while (!remaining.IsEmpty)
            {
                if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done || rune.Value == 0 || ++count > 200)
                { field = "search"; break; }
                remaining = remaining[consumed..];
            }
        }
        return field is null ? null : Task.FromResult(ProjectOutcome<T>.Fail(ProjectErrorKind.InvalidRequest, field));
    }

    private static string? TrimSearch(string? value) => value?.Trim(ProjectName.BoundaryWhitespace.ToCharArray());
}
