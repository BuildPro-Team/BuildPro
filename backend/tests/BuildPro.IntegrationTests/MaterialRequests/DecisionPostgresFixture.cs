using BuildPro.Domain.MaterialRequests;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Persistence.MaterialRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace BuildPro.IntegrationTests.MaterialRequests;

// The draft table lives only in a new disposable database. The regular DbContext and
// snapshot never register it, and ordinary integration tests use their existing schema.
public sealed class DecisionPostgresFixture : IAsyncLifetime
{
    private string? _source;
    private string? _database;
    internal string ConnectionString { get; private set; } = null!;

    public Task InitializeAsync() => InitializeAsync(null);

    internal async Task InitializeAsync(Func<BuildProDbContext, Task>? seedBeforeDraftSchema)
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
            await using var baseline = CreateContext(withDecisions: false);
            await baseline.Database.MigrateAsync();
            await baseline.Database.MigrateAsync();
            Assert.False(baseline.Database.HasPendingModelChanges());
            Assert.Null(baseline.Model.FindEntityType(typeof(MaterialRequestDecision)));
            if (seedBeforeDraftSchema is not null) await seedBeforeDraftSchema(baseline);

            await using var draft = CreateContext();
            var from = baseline.GetService<IDesignTimeModel>().Model.GetRelationalModel();
            var to = draft.GetService<IDesignTimeModel>().Model.GetRelationalModel();
            var operations = draft.GetService<IMigrationsModelDiffer>().GetDifferences(from, to);
            var table = Assert.Single(operations.OfType<CreateTableOperation>());
            Assert.Equal("material_request_decisions", table.Name);
            Assert.Equal(6, table.Columns.Count);
            Assert.Equal(2, table.ForeignKeys.Count);
            Assert.All(table.ForeignKeys, fk => Assert.Equal(ReferentialAction.Restrict, fk.OnDelete));
            Assert.All(operations.Where(op => op != table), op => Assert.Equal(table.Name, Assert.IsType<CreateIndexOperation>(op).Table));

            await using var transaction = await draft.Database.BeginTransactionAsync();
            foreach (var command in draft.GetService<IMigrationsSqlGenerator>().Generate(operations, to.Model))
                await draft.Database.ExecuteSqlRawAsync(command.CommandText);
            await transaction.CommitAsync();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    internal BuildProDbContext CreateContext(bool withDecisions = true, params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(ConnectionString).AddInterceptors(interceptors);
        if (withDecisions) builder.ReplaceService<IModelCustomizer, DecisionModelCustomizer>();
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

    internal sealed class Factory(DecisionPostgresFixture fixture, bool withDecisions = true, params IInterceptor[] interceptors)
        : IDbContextFactory<BuildProDbContext>
    {
        public BuildProDbContext CreateDbContext() => fixture.CreateContext(withDecisions, interceptors);
    }

    private sealed class DecisionModelCustomizer(ModelCustomizerDependencies dependencies) : ModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            MaterialRequestDecisionMapping.Configure(modelBuilder.Entity<MaterialRequestDecision>());
        }
    }
}
