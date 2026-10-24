using BuildPro.Application.Authentication;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Authentication;

public sealed class PostgresSessionClock(IDbContextFactory<BuildProDbContext> factory) : ISessionClock
{
    public async Task<DateTime> UtcNowAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Database.SqlQuery<DateTime>($"SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
    }
}
