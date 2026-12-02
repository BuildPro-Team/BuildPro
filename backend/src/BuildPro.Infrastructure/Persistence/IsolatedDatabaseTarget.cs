using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BuildPro.Infrastructure.Persistence;

/// <summary>Identity captured by the provisioner of a fresh, isolated PostgreSQL cluster.</summary>
public sealed record IsolatedDatabaseProof(
    string Host, int Port, string Database, string Owner, long SystemIdentifier, uint DatabaseOid);

public sealed class IsolatedDatabaseTarget
{
    private readonly bool _requiresFixturePrivileges;
    private readonly ConnectionGuard _guard;

    public string ConnectionString { get; }
    public IsolatedDatabaseProof Proof { get; }

    public IsolatedDatabaseTarget(string connectionString, IsolatedDatabaseProof proof, bool requiresFixturePrivileges = false)
    {
        Proof = proof;
        _requiresFixturePrivileges = requiresFixturePrivileges;
        var settings = CheckConnectionString(connectionString);
        settings.IncludeErrorDetail = false;
        ConnectionString = settings.ConnectionString;
        _guard = new(this);
    }

    public static IsolatedDatabaseTarget FromEnvironment(string connectionString, bool requiresFixturePrivileges = false)
    {
        var path = Environment.GetEnvironmentVariable("BUILDPRO_DISPOSABLE_POSTGRES_PROOF");
        return new(connectionString, ReadProof(path), requiresFixturePrivileges);
    }

    public static IsolatedDatabaseProof ReadProof(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("Set BUILDPRO_DISPOSABLE_POSTGRES_PROOF to an absolute provisioner proof file.");

        try
        {
            using var file = PrivatePostgresProofFile.OpenRead(path);
            return JsonSerializer.Deserialize<IsolatedDatabaseProof>(file)
                ?? throw new InvalidOperationException("Disposable PostgreSQL proof is missing.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidOperationException("Disposable PostgreSQL proof is unreadable or invalid.");
        }
    }

    public BuildProDbContext CreateContext(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<BuildProDbContext>()
            // If the certified database disappears, EF must not fall back to postgres to recreate it.
            .UseNpgsql(ConnectionString, options => options.UseAdminDatabase(Proof.Database))
            .AddInterceptors(_guard)
            .AddInterceptors(interceptors)
            .Options);

    public async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new NpgsqlConnection(ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await VerifyAsync(connection, cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private NpgsqlConnectionStringBuilder CheckConnectionString(string value)
    {
        var settings = IsolatedDatabaseGuard.Validate(value);
        var host = settings.Host!;
        var localEndpoint = IPAddress.TryParse(host, out var address)
            ? IPAddress.IsLoopback(address)
            : host.StartsWith('/') && Path.IsPathFullyQualified(host) && !host.Contains(',');
        if (!localEndpoint || host != Proof.Host || settings.Port != Proof.Port
            || settings.Database != Proof.Database || settings.Username != Proof.Owner
            || string.IsNullOrWhiteSpace(Proof.Owner) || Proof.SystemIdentifier == 0 || Proof.DatabaseOid == 0
            || settings.Multiplexing || settings.NoResetOnClose || !string.IsNullOrEmpty(settings.Options))
            throw new InvalidOperationException("The connection does not match the approved disposable PostgreSQL target.");
        return settings;
    }

    private DbCommand CreateVerificationCommand(DbConnection connection)
    {
        var command = (NpgsqlCommand)connection.CreateCommand();
        command.CommandText = """
            SELECT d.oid::bigint = $1 AND d.datname::text = $2
                AND r.rolname::text = $3 AND r.rolname = session_user AND d.datdba = r.oid
                AND r.rolcanlogin AND NOT (r.rolsuper OR r.rolreplication OR r.rolbypassrls)
                AND (NOT $4 OR (r.rolcreatedb AND r.rolcreaterole))
                AND pg_catalog.has_schema_privilege(r.oid, 'public', 'USAGE')
                AND pg_catalog.has_schema_privilege(r.oid, 'public', 'CREATE')
                AND pg_catalog.current_setting('server_version_num')::int / 10000 = 18
                AND NOT pg_catalog.pg_is_in_recovery()
                AND system.system_identifier = $5
            FROM pg_catalog.pg_database d
            JOIN pg_catalog.pg_roles r ON r.rolname = current_user
            CROSS JOIN pg_catalog.pg_control_system() AS system
            WHERE d.datname = current_database()
            """;
        command.Parameters.Add(new() { Value = (long)Proof.DatabaseOid });
        command.Parameters.Add(new() { Value = Proof.Database });
        command.Parameters.Add(new() { Value = Proof.Owner });
        command.Parameters.Add(new() { Value = _requiresFixturePrivileges });
        command.Parameters.Add(new() { Value = Proof.SystemIdentifier });
        return command;
    }

    private static InvalidOperationException UnverifiedTarget() =>
        new("PostgreSQL did not prove the expected disposable database, instance and owner privileges.");

    private void Verify(DbConnection connection)
    {
        using var command = CreateVerificationCommand(connection);
        try
        {
            if (command.ExecuteScalar() is not true) throw UnverifiedTarget();
        }
        catch (NpgsqlException)
        {
            throw UnverifiedTarget();
        }
    }

    private async Task VerifyAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        await using var command = CreateVerificationCommand(connection);
        try
        {
            if (await command.ExecuteScalarAsync(cancellationToken) is not true) throw UnverifiedTarget();
        }
        catch (NpgsqlException)
        {
            throw UnverifiedTarget();
        }
    }

    private sealed class ConnectionGuard(IsolatedDatabaseTarget target) : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result)
        {
            target.CheckConnectionString(connection.ConnectionString);
            return result;
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection,
            ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(ConnectionOpening(connection, eventData, result));

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            try { target.Verify(connection); }
            catch
            {
                connection.Close();
                throw;
            }
        }

        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            try { await target.VerifyAsync(connection, cancellationToken); }
            catch
            {
                await connection.CloseAsync();
                throw;
            }
        }
    }
}
