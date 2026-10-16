namespace BuildPro.Infrastructure.Health;

public interface IDatabaseConnectivityProbe
{
    Task<DatabaseConnectivityResult> CheckAsync(CancellationToken cancellationToken = default);
}

public sealed record DatabaseConnectivityResult(bool Configured, bool Available);
