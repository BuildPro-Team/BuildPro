namespace BuildPro.Domain.Projects;

public sealed class ProjectMember
{
    public Guid ProjectId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime JoinedAt { get; private set; }

    private ProjectMember() { }

    internal static ProjectMember Join(Guid projectId, Guid userId, TimeProvider clock)
    {
        if (projectId == Guid.Empty || userId == Guid.Empty)
            throw new ArgumentException("Non-empty membership identifiers are required.");
        return new ProjectMember { ProjectId = projectId, UserId = userId, JoinedAt = UtcNow(clock) };
    }

    internal static DateTime UtcNow(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var now = clock.GetUtcNow().UtcDateTime;
        // PostgreSQL timestamps have microsecond precision. Stable after round-trip.
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }
}
