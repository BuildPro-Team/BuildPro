using BuildPro.Domain.Projects;

namespace BuildPro.Domain.Tasks;

public enum TaskStatus { NotStarted, InProgress, Completed }

public static class TaskStatuses
{
    public const string NotStarted = "NOT_STARTED";
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";

    public static string Code(TaskStatus status) => status switch
    {
        TaskStatus.NotStarted => NotStarted,
        TaskStatus.InProgress => InProgress,
        TaskStatus.Completed => Completed,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    public static TaskStatus? Parse(string? code) => code switch
    {
        NotStarted => TaskStatus.NotStarted,
        InProgress => TaskStatus.InProgress,
        Completed => TaskStatus.Completed,
        _ => null
    };
}

public sealed class TaskStateException(string code) : InvalidOperationException(code)
{
    public string Code { get; } = code;
}

public sealed class ProjectTask
{
    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? AssignedToUserId { get; private set; }
    public string Title { get; private set; } = null!;
    public TaskStatus Status { get; private set; }
    public DateOnly? DueDate { get; private set; }

    private ProjectTask() { }

    public static ProjectTask Create(Guid projectId, string title, Guid? assignee, DateOnly? dueDate)
    {
        if (projectId == Guid.Empty || assignee == Guid.Empty) throw new ArgumentException("Invalid Task identity.");
        return new ProjectTask
        {
            Id = Guid.CreateVersion7(), ProjectId = projectId, Title = ProjectName.Normalize(title),
            AssignedToUserId = assignee, Status = TaskStatus.NotStarted, DueDate = dueDate
        };
    }

    public void Change(string title, Guid? assignee, DateOnly? dueDate)
    {
        RequireMutable();
        if (assignee == Guid.Empty) throw new ArgumentException("Invalid assignee.");
        if (Status == TaskStatus.InProgress && assignee is null)
            throw new TaskStateException("TASK_ASSIGNEE_REQUIRED");
        Title = ProjectName.Normalize(title);
        AssignedToUserId = assignee;
        DueDate = dueDate;
    }

    public void Advance(bool complete, bool eligibleAssignee)
    {
        if (Status == TaskStatus.Completed) throw new TaskStateException("TASK_ALREADY_COMPLETED");
        if (complete && Status != TaskStatus.InProgress) throw new TaskStateException("TASK_INVALID_TRANSITION");
        if (!complete && Status == TaskStatus.InProgress) throw new TaskStateException("TASK_ALREADY_IN_PROGRESS");
        if (!eligibleAssignee || AssignedToUserId is null) throw new TaskStateException("TASK_ASSIGNEE_REQUIRED");
        Status = complete ? TaskStatus.Completed : TaskStatus.InProgress;
    }

    public void RequireMutable()
    {
        if (Status == TaskStatus.Completed) throw new TaskStateException("TASK_IMMUTABLE");
    }
}
