// Pure isolation decision for the API runtime login, kept separate from SQL so it is unit-testable.
public sealed record RuntimePrivilegeSnapshot(
    bool ElevatedRole,
    bool CreateOnDatabase,
    bool CreateOnPublicSchema,
    bool MigrationHistoryInsert,
    bool MigrationHistoryUpdate,
    bool MigrationHistoryDelete,
    bool MigrationHistoryTruncate,
    bool ReadsUsers);

public static class RuntimePrivileges
{
    // Selected in this exact column order by Program.cs.
    public const string Query = """
        SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls,
               has_database_privilege(current_database(), 'CREATE'),
               has_schema_privilege('public', 'CREATE'),
               has_table_privilege('public."__EFMigrationsHistory"', 'INSERT'),
               has_table_privilege('public."__EFMigrationsHistory"', 'UPDATE'),
               has_table_privilege('public."__EFMigrationsHistory"', 'DELETE'),
               has_table_privilege('public."__EFMigrationsHistory"', 'TRUNCATE'),
               has_table_privilege('public.users', 'SELECT')
        FROM pg_roles WHERE rolname = current_user
        """;

    /// <summary>Returns a fixed violation code, or null when the runtime login is least-privileged.</summary>
    public static string? Violation(RuntimePrivilegeSnapshot snapshot) => snapshot switch
    {
        { ElevatedRole: true } => "elevated-role",
        { CreateOnDatabase: true } => "database-create",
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
