using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BuildPro.Infrastructure.Persistence;

public sealed class BuildProDbContextFactory : IDesignTimeDbContextFactory<BuildProDbContext>
{
    public BuildProDbContext CreateDbContext(string[] args)
    {
        // Dedicated, explicit configuration: never fall back to the existing development database.
        var connection = Environment.GetEnvironmentVariable("BUILDPRO_MIGRATIONS_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Set BUILDPRO_MIGRATIONS_CONNECTION_STRING explicitly for EF tooling.");
        IsolatedDatabaseGuard.Validate(connection);
        return new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection).Options);
    }
}
