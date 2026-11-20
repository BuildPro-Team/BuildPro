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
    {
        if (managerId == Guid.Empty)
            throw new ArgumentException("A non-empty Manager identifier is required.", nameof(managerId));
        ArgumentNullException.ThrowIfNull(clock);

        var now = clock.GetUtcNow().UtcDateTime;
        Id = Guid.CreateVersion7();
        MaterialRequestId = requestId;
        DecidedByUserId = managerId;
        Kind = kind;
        Comments = comments;
        DecidedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }
}
