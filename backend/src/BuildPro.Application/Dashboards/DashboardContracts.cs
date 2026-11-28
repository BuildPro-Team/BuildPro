namespace BuildPro.Application.Dashboards;

public sealed record DashboardActor(Guid UserId, Guid? OrganizationId);

public sealed record DashboardRecord(Guid Id, string Title);

public sealed record DashboardSummary(string Role, IReadOnlyDictionary<string, long> Counts,
    IReadOnlyList<DashboardRecord> Preview);

public interface IDashboardQueries
{
    Task<DashboardSummary?> ReadAsync(DashboardActor actor, string role, CancellationToken ct);
}

public sealed class DashboardUnavailableException : Exception;
