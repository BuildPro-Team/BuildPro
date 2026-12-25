namespace BuildPro.Api.Admin;

public enum AdminOperation { UserRoles, UserStatus, OrganizationCreated, OrganizationStatus }
public enum AdminEventResult { Committed, Rejected, Unavailable }

public sealed record AdminOperationalEvent(DateTimeOffset Timestamp, string Operation, string Outcome);

/// <summary>Recent events for this API instance. Only allowlisted metadata enters the buffer.</summary>
public sealed class AdminOperationalEvents(TimeProvider clock)
{
    private const int Capacity = 100;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);
    private readonly object _gate = new();
    private readonly Queue<AdminOperationalEvent> _events = new();

    internal void Record(AdminOperation operation, AdminEventResult outcome)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            Expire(now);
            if (_events.Count == Capacity) _events.Dequeue();
            _events.Enqueue(new(now, operation.ToString(), outcome.ToString()));
        }
    }

    internal IReadOnlyList<AdminOperationalEvent> Snapshot()
    {
        lock (_gate)
        {
            Expire(clock.GetUtcNow());
            return _events.Reverse().ToArray();
        }
    }

    private void Expire(DateTimeOffset now)
    {
        while (_events.TryPeek(out var entry) && now - entry.Timestamp >= Retention) _events.Dequeue();
    }
}
