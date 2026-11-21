namespace BuildPro.Domain.MaterialRequests;

public enum MaterialRequestDecisionKind { Approved, Rejected, ModificationRequested }

public sealed class MaterialRequestDecision
{
    public Guid Id { get; }
    public Guid MaterialRequestId { get; }
    public Guid DecidedByUserId { get; }
    public MaterialRequestDecisionKind Kind { get; }
    public string? Comments { get; }
    public DateTime DecidedAt { get; }

    internal MaterialRequestDecision(Guid requestId, Guid managerId, MaterialRequestDecisionKind kind, string? comments, TimeProvider clock)
        : this(Guid.CreateVersion7(), requestId, managerId, kind, comments, ReadTime(clock))
    {
        if (managerId == Guid.Empty)
            throw new ArgumentException("A non-empty Manager identifier is required.", nameof(managerId));
    }

    // EF binds the stored values to this constructor when rehydrating the immutable record.
    private MaterialRequestDecision(Guid id, Guid materialRequestId, Guid decidedByUserId,
        MaterialRequestDecisionKind kind, string? comments, DateTime decidedAt)
    {
        Id = id;
        MaterialRequestId = materialRequestId;
        DecidedByUserId = decidedByUserId;
        Kind = kind;
        Comments = comments;
        DecidedAt = decidedAt;
    }

    private static DateTime ReadTime(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }
}
