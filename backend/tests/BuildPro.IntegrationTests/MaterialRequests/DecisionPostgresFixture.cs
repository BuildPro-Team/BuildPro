using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildPro.IntegrationTests.MaterialRequests;

// Use the production model and migrations in a separate disposable database.
public sealed class DecisionPostgresFixture : IAsyncLifetime
{
    private DisposableTestDatabase? _database;
    internal IsolatedDatabaseTarget Target => _database?.Target
        ?? throw new InvalidOperationException("No verified disposable decision database is configured.");

    public Task InitializeAsync() => InitializeAsync(null);

    internal async Task InitializeAsync(Func<BuildProDbContext, Task>? seedBeforeApprovalMigration)
    {
        var configured = Environment.GetEnvironmentVariable("BUILDPRO_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured)) return;
        var source = IsolatedDatabaseTarget.FromEnvironment(configured, requiresFixturePrivileges: true);
        _database = await DisposableTestDatabase.CreateAsync(source);

        try
        {
            await using var db = CreateContext();
            if (seedBeforeApprovalMigration is not null)
            {
                await db.GetService<IMigrator>().MigrateAsync("20261119140000_AddSupplierCatalog");
                // Seed with the historical model; the current model includes later image keys.
                await using var historical = new BeforeImageKeys(Target).CreateDbContext();
                await seedBeforeApprovalMigration(historical);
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

    internal BuildProDbContext CreateContext(params IInterceptor[] interceptors) => Target.CreateContext(interceptors);

    public async Task DisposeAsync()
    {
        if (_database is null) return;
        await _database.DisposeAsync();
        _database = null;
    }

    internal sealed class Factory(DecisionPostgresFixture fixture, params IInterceptor[] interceptors)
        : IDbContextFactory<BuildProDbContext>
    {
        public BuildProDbContext CreateDbContext() => fixture.CreateContext(interceptors);
    }
}
