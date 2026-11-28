using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BuildPro.Application.MaterialRequests;
using BuildPro.Application.Projects;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;

namespace BuildPro.Application.Tasks;

public sealed record TaskView(Guid TaskId, Guid ProjectId, string Title, string Status, DateOnly? DueDate,
    Guid? AssignedToUserId, string? AssigneeName, bool CanManage, bool CanOperate);
public sealed record TaskPage(IReadOnlyList<TaskView> Data, ProjectPageMetadata Page, bool CanCreate);
public sealed record TaskRequirementView(Guid TaskMaterialRequirementId, Guid TaskId, Guid MaterialId,
    string MaterialName, string RequiredQuantity, string Unit, string Etag);
public sealed record TaskVersion(TaskView Value, string Etag);
public sealed record TaskInput(string? Title, Guid? Assignee, bool ChangeAssignee, DateOnly? DueDate, bool ChangeDueDate);

public sealed class TaskError(int status, string code, string? field = null) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string? Field { get; } = field;
    public static TaskError Invalid(string field) => new(422, "TASK_VALIDATION_FAILED", field);
    public static TaskError Denied() => new(403, "TASK_ACCESS_DENIED");
    public static TaskError Missing() => new(404, "TASK_NOT_FOUND");
    public static TaskError Conflict(string code) => new(409, code);
    public static TaskError Stale() => new(412, "TASK_VERSION_CONFLICT");
    public static TaskError Unavailable() => new(503, "TASK_UNAVAILABLE");
}

public interface ITaskStore
{
    Task<TaskPage> ListAsync(ProjectActor actor, Guid projectId, int page, int size, string? status, CancellationToken ct);
    Task<TaskVersion> DetailAsync(ProjectActor actor, Guid taskId, CancellationToken ct);
    Task<TaskVersion> SaveAsync(ProjectActor actor, Guid id, bool create, TaskInput input, string? tag, CancellationToken ct);
    Task<TaskVersion> AdvanceAsync(ProjectActor actor, Guid taskId, bool complete, string? tag, CancellationToken ct);
    Task<ProjectPage<TaskRequirementView>> RequirementsAsync(ProjectActor actor, Guid taskId, int page, int size, CancellationToken ct);
    Task<TaskRequirementView> AddRequirementAsync(ProjectActor actor, Guid taskId, Guid materialId, RequestedQuantity quantity, CancellationToken ct);
    Task<TaskRequirementView> ChangeRequirementAsync(ProjectActor actor, Guid requirementId, RequestedQuantity quantity, string? tag, CancellationToken ct);
}

public static class TaskInputRules
{
    public static string Title(string? title)
    {
        try { return ProjectName.Normalize(title!); }
        catch (ArgumentException) { throw TaskError.Invalid("title"); }
    }

    public static Guid? Assignee(string? value) => value is null ? null : Id(value, "assignedToUserId");
    public static Guid Id(string? value, string field) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty ? id : throw TaskError.Invalid(field);
    public static DateOnly? DueDate(string? value) =>
        MaterialRequestService.TryDate(value, out var date) ? date : throw TaskError.Invalid("dueDate");
    public static RequestedQuantity Quantity(string? value) =>
        RequestedQuantity.TryParse(value, out var quantity) ? quantity : throw TaskError.Invalid("requiredQuantity");

    public static void CheckPage(int page, int size)
    {
        if (page < 1 || size is < 1 or > 100 || (long)(page - 1) * size > int.MaxValue)
            throw new TaskError(400, "TASK_INVALID_REQUEST");
    }
}

public static class TaskTags
{
    public const string Task = "task-v1";
    public const string Requirement = "tmr-v1";

    public static string Create(string prefix, uint xmin, object value)
    {
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Version = xmin.ToString(CultureInfo.InvariantCulture), Value = value }));
        return $"\"{prefix}.{Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_')}\"";
    }

    public static void Require(string? expected, string current, string prefix)
    {
        if (expected is null) throw new TaskError(428, "TASK_PRECONDITION_REQUIRED");
        if (!expected.StartsWith("\"" + prefix + ".", StringComparison.Ordinal)
            || expected.Length != prefix.Length + 46 || expected[^1] != '"'
            || expected.AsSpan(prefix.Length + 2, 43).ContainsAnyExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_"))
            throw new TaskError(400, "TASK_INVALID_IF_MATCH");
        if (!string.Equals(expected, current, StringComparison.Ordinal)) throw TaskError.Stale();
    }
}
