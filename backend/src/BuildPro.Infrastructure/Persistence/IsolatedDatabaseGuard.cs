using Npgsql;

namespace BuildPro.Infrastructure.Persistence;

public static class IsolatedDatabaseGuard
{
    // This name check is only a prefilter. Callers must prove the live target separately.
    public static NpgsqlConnectionStringBuilder Validate(string connectionString)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database)
            || !connection.Database.StartsWith("buildpro_test_", StringComparison.Ordinal)
            || connection.Database.Equals("buildpro_dev", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only an explicitly named buildpro_test_* database is allowed for migration tooling and persistence tests.");
        return connection;
    }
}
