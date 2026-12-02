using BuildPro.Infrastructure.Persistence;
using Npgsql;

namespace BuildPro.IntegrationTests.Identity;

internal sealed class DisposableTestDatabase : IAsyncDisposable
{
    private readonly IsolatedDatabaseTarget _source;
    public IsolatedDatabaseTarget Target { get; }

    private DisposableTestDatabase(IsolatedDatabaseTarget source, IsolatedDatabaseTarget target)
    {
        _source = source;
        Target = target;
    }

    public static async Task<DisposableTestDatabase> CreateAsync(IsolatedDatabaseTarget source)
    {
        await using var connection = await source.OpenAsync();
        var name = $"buildpro_test_child_{Guid.NewGuid():N}";
        await using var create = new NpgsqlCommand($"""CREATE DATABASE "{name}" """, connection);
        await create.ExecuteNonQueryAsync();

        var oid = await FindOwnedDatabaseAsync(connection, name)
            ?? throw new InvalidOperationException("Could not prove ownership of the new disposable database.");
        // A failed create or lookup never authorizes cleanup of a pre-existing database.
        var settings = new NpgsqlConnectionStringBuilder(source.ConnectionString) { Database = name, Pooling = false };
        return new(source, new(settings.ConnectionString, source.Proof with { Database = name, DatabaseOid = oid }));
    }

    public async ValueTask DisposeAsync()
    {
        await using var connection = await _source.OpenAsync();
        var name = Target.Proof.Database;
        if (await FindOwnedDatabaseAsync(connection, name) != Target.Proof.DatabaseOid)
            throw new InvalidOperationException("Refusing to drop a database whose recorded identity or owner has changed.");
        await using var drop = new NpgsqlCommand($"""DROP DATABASE "{name}" """, connection);
        await drop.ExecuteNonQueryAsync();
    }

    private static async Task<uint?> FindOwnedDatabaseAsync(NpgsqlConnection connection, string name)
    {
        await using var query = new NpgsqlCommand("""
            SELECT oid::bigint FROM pg_catalog.pg_database
            WHERE datname::text = $1 AND pg_catalog.pg_get_userbyid(datdba) = current_user
            """, connection);
        query.Parameters.Add(new() { Value = name });
        return await query.ExecuteScalarAsync() is long oid ? (uint)oid : null;
    }
}
