using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildPro.Infrastructure.Health;

internal sealed class DatabaseConnectivityProbe(
    IDbContextFactory<BuildProDbContext> contextFactory,
    ILogger<DatabaseConnectivityProbe> logger) : IDatabaseConnectivityProbe
{
    public async Task<DatabaseConnectivityResult> CheckAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            var available = await context.Database.CanConnectAsync(cancellationToken);
            return new DatabaseConnectivityResult(true, available);
        }
        catch
        {
            logger.LogWarning("The development PostgreSQL connectivity check failed.");
            return new DatabaseConnectivityResult(true, false);
        }
    }
}
