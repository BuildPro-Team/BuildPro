using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.MaterialRequests;

// Use the production model and migrations in a separate disposable database.
public sealed class DecisionPostgresFixture : IAsyncLifetime
{
    private string? _source;
    private string? _database;
    internal string ConnectionString { get; private set; } = null!;

    public Task InitializeAsync() => InitializeAsync(null);

    internal async Task InitializeAsync(Func<BuildProDbContext, Task>? seedBeforeApprovalMigration)
    {
        var configured = Environment.GetEnvironmentVariable("BUILDPRO_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured)) return;
        var source = IsolatedDatabaseGuard.Validate(configured);
        await using var connection = new NpgsqlConnection(source.ConnectionString);
        await connection.OpenAsync();
        await using var proof = new NpgsqlCommand("""
            SELECT current_setting('server_version_num')::int / 10000 = 18 AND pg_get_userbyid(datdba) = current_user
            FROM pg_database WHERE datname = current_database()
            """, connection);
        Assert.Equal(true, await proof.ExecuteScalarAsync());

        var database = $"buildpro_test_mr_decision_{Guid.NewGuid():N}";
        await using var create = new NpgsqlCommand($"""CREATE DATABASE "{database}" """, connection);
        await create.ExecuteNonQueryAsync();
        _source = source.ConnectionString;
        _database = database;
        source.Database = database;
        source.Pooling = false;
        ConnectionString = source.ConnectionString;

        try
        {
            await using var db = CreateContext();
            if (seedBeforeApprovalMigration is not null)
            {
                await db.GetService<IMigrator>().MigrateAsync("20261119140000_AddSupplierCatalog");
                await seedBeforeApprovalMigration(db);
            }

            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    internal BuildProDbContext CreateContext(params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(ConnectionString).AddInterceptors(interceptors);
        return new(builder.Options);
    }

    public async Task DisposeAsync()
    {
        if (_database is null) return;
        await using var connection = new NpgsqlConnection(_source);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"""DROP DATABASE "{_database}" """, connection);
        await drop.ExecuteNonQueryAsync();
        _database = null;
    }

    internal sealed class Factory(DecisionPostgresFixture fixture, params IInterceptor[] interceptors)
        : IDbContextFactory<BuildProDbContext>
    {
        public BuildProDbContext CreateDbContext() => fixture.CreateContext(interceptors);
    }
}
