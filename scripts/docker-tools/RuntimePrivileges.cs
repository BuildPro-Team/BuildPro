using Npgsql;

// Pure isolation decision for the API runtime login, kept separate from SQL so it is unit-testable.
public sealed record RuntimePrivilegeSnapshot(
    bool ElevatedRole,
    bool CreateOnDatabase,
    bool TemporaryOnDatabase,
    long OtherDatabaseConnectCount,
    long OtherDatabaseTemporaryCount,
    bool CreateOnPublicSchema,
    bool MigrationHistoryInsert,
    bool MigrationHistoryUpdate,
    bool MigrationHistoryDelete,
    bool MigrationHistoryTruncate,
    bool ReadsUsers);

public static class RuntimePrivileges
{
    // Use effective privileges for the current role, including PUBLIC and role inheritance.
    // Non-connectable databases (for example template0) are outside the login boundary.
    public const string Query = """
        SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls,
               has_database_privilege(current_database(), 'CREATE'),
               has_database_privilege(current_database(), 'TEMPORARY'),
               other.connect_count, other.temporary_count,
               has_schema_privilege('public', 'CREATE'),
               has_table_privilege('public."__EFMigrationsHistory"', 'INSERT'),
               has_table_privilege('public."__EFMigrationsHistory"', 'UPDATE'),
               has_table_privilege('public."__EFMigrationsHistory"', 'DELETE'),
               has_table_privilege('public."__EFMigrationsHistory"', 'TRUNCATE'),
               has_table_privilege('public.users', 'SELECT')
        FROM pg_catalog.pg_roles
        CROSS JOIN (
            SELECT count(*) FILTER (WHERE pg_catalog.has_database_privilege(oid, 'CONNECT')) AS connect_count,
                   count(*) FILTER (WHERE pg_catalog.has_database_privilege(oid, 'TEMPORARY')) AS temporary_count
            FROM pg_catalog.pg_database
            WHERE datallowconn AND datname <> current_database()
        ) AS other
        WHERE rolname = current_user
        """;

    public static async Task<RuntimePrivilegeSnapshot> ReadAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(Query, connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new OperatorGuardException("role-missing");
        return new(
            ElevatedRole: reader.GetBoolean(0),
            CreateOnDatabase: reader.GetBoolean(1),
            TemporaryOnDatabase: reader.GetBoolean(2),
            OtherDatabaseConnectCount: reader.GetInt64(3),
            OtherDatabaseTemporaryCount: reader.GetInt64(4),
            CreateOnPublicSchema: reader.GetBoolean(5),
            MigrationHistoryInsert: reader.GetBoolean(6),
            MigrationHistoryUpdate: reader.GetBoolean(7),
            MigrationHistoryDelete: reader.GetBoolean(8),
            MigrationHistoryTruncate: reader.GetBoolean(9),
            ReadsUsers: reader.GetBoolean(10));
    }

    /// <summary>Returns a fixed violation code, or null when the runtime login is least-privileged.</summary>
    public static string? Violation(RuntimePrivilegeSnapshot snapshot) => snapshot switch
    {
        { ElevatedRole: true } => "elevated-role",
        { CreateOnDatabase: true } => "database-create",
        { TemporaryOnDatabase: true } => "database-temporary",
        { OtherDatabaseConnectCount: > 0 } => "other-database-connect",
        { OtherDatabaseTemporaryCount: > 0 } => "other-database-temporary",
        { CreateOnPublicSchema: true } => "schema-create",
        { MigrationHistoryInsert: true } => "migration-history-insert",
        { MigrationHistoryUpdate: true } => "migration-history-update",
        { MigrationHistoryDelete: true } => "migration-history-delete",
        { MigrationHistoryTruncate: true } => "migration-history-truncate",
        { ReadsUsers: false } => "missing-application-read",
        _ => null
    };
}

/// <summary>A guard failure with a fixed, secret-free reason code appended to the reported phase.</summary>
public sealed class OperatorGuardException(string reason) : Exception(reason)
{
    public string Reason { get; } = reason;
}
