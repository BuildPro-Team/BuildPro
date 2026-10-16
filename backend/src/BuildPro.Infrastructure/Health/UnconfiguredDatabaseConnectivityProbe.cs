namespace BuildPro.Infrastructure.Health;

internal sealed class UnconfiguredDatabaseConnectivityProbe : IDatabaseConnectivityProbe
{
    public Task<DatabaseConnectivityResult> CheckAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new DatabaseConnectivityResult(false, false));
    }
}
