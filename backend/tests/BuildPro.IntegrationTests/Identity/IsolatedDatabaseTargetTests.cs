using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.Identity;

[Collection("PostgreSQL")]
public sealed class IsolatedDatabaseTargetTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Authentication_factory_rejects_a_replacement_database()
    {
        await using var db = new TestContextFactory(fixture).CreateDbContext();
        var attempted = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "buildpro_test_unattested" };
        db.Database.SetConnectionString(attempted.ConnectionString);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Database.OpenConnectionAsync());
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task False_instance_or_database_identity_blocks_a_destructive_command(bool wrongInstance)
    {
        var proof = fixture.Target.Proof;
        var mismatched = wrongInstance
            ? proof with { SystemIdentifier = proof.SystemIdentifier ^ 1 }
            : proof with { DatabaseOid = proof.DatabaseOid ^ 1 };
        await using var db = new IsolatedDatabaseTarget(fixture.ConnectionString, mismatched).CreateContext();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            db.Database.ExecuteSqlRawAsync("TRUNCATE notification_links, notifications"));
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [PostgresFact]
    public async Task Migration_cannot_override_the_proof_or_recreate_a_missing_database()
    {
        var name = $"buildpro_test_missing_{Guid.NewGuid():N}";
        var settings = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name };
        await using (var db = fixture.CreateContext())
        {
            db.Database.SetConnectionString(settings.ConnectionString);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Database.MigrateAsync());
        }
        var missing = new IsolatedDatabaseTarget(settings.ConnectionString, fixture.Target.Proof with { Database = name });
        await using (var db = missing.CreateContext())
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync());
            Assert.Equal(PostgresErrorCodes.InvalidCatalogName, error.SqlState);
        }
        await using var source = await fixture.Target.OpenAsync();
        await using var check = new NpgsqlCommand("SELECT EXISTS (SELECT FROM pg_database WHERE datname::text = $1)", source);
        check.Parameters.Add(new() { Value = name });
        Assert.Equal(false, await check.ExecuteScalarAsync());
    }

    [PostgresFact]
    public async Task An_owner_without_required_schema_privileges_is_rejected()
    {
        await using var child = await DisposableTestDatabase.CreateAsync(fixture.Target);
        await using (var connection = await child.Target.OpenAsync())
        {
            await using var revoke = new NpgsqlCommand("REVOKE CREATE ON SCHEMA public FROM pg_database_owner", connection);
            await revoke.ExecuteNonQueryAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => child.Target.OpenAsync());
    }

    [PostgresFact]
    public async Task Changed_database_owner_invalidates_proof_even_when_the_login_can_assume_that_role()
    {
        await using var child = await DisposableTestDatabase.CreateAsync(fixture.Target);
        await using var connection = await fixture.Target.OpenAsync();
        using var identifiers = new NpgsqlCommandBuilder();
        var name = identifiers.QuoteIdentifier(child.Target.Proof.Database);
        var owner = identifiers.QuoteIdentifier(child.Target.Proof.Owner);
        var otherRole = identifiers.QuoteIdentifier($"bp01_other_owner_{Guid.NewGuid():N}");
        await ExecuteAsync($"CREATE ROLE {otherRole} NOLOGIN");
        try
        {
            await ExecuteAsync($"GRANT {otherRole} TO {owner} WITH INHERIT TRUE, SET TRUE");
            await ExecuteAsync($"ALTER DATABASE {name} OWNER TO {otherRole}");
            try
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => child.Target.OpenAsync());
                await Assert.ThrowsAsync<InvalidOperationException>(() => child.DisposeAsync().AsTask());
            }
            finally
            {
                await ExecuteAsync($"ALTER DATABASE {name} OWNER TO {owner}");
            }
        }
        finally
        {
            await ExecuteAsync($"DROP ROLE {otherRole}");
        }

        async Task ExecuteAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
