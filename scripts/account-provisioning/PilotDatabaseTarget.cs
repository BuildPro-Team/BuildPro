using System.Data.Common;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BuildPro.AccountProvisioning;

/// <summary>
/// Non-secret approval record for one pilot database, issued out of band by the approver. Its SHA-256 is
/// passed separately on the command line, so editing the file invalidates the approval. It never holds a password.
/// </summary>
internal sealed record PilotTargetManifest(
    string Purpose,
    string TargetLabel,
    string Host,
    int Port,
    string Database,
    string OperatorLogin,
    long SystemIdentifier,
    uint DatabaseOid,
    string ExpectedSchemaVersion,
    string SslMode,
    IReadOnlyList<string> ApprovedOperatorAccounts,
    string AuthorizationReference,
    DateTimeOffset AuthorizedUntilUtc,
    string AuditDirectory,
    string? RootCertificatePath = null);

internal sealed record VerifiedTarget(string TargetLabel, string OperatorLogin, long SystemIdentifier,
    uint DatabaseOid, string SchemaVersion, string AuthorizationReference, bool InitializesRoles = false);

internal static partial class PilotTargetPolicy
{
    public const string Purpose = "buildpro-pilot-account-provisioning";
    public const string RoleCatalogPurpose = "buildpro-pilot-role-catalog";
    public const int MaximumManifestBytes = 64 * 1024;
    public static readonly TimeSpan MaximumAuthorizationWindow = TimeSpan.FromDays(31);

    // Known graduation/demo/development identifiers. A positive name pattern is required as well;
    // neither is sufficient alone: live server/database identity is always verified afterwards.
    private static readonly string[] ForbiddenFragments = ["demo", "showcase", "graduation", "test", "dev", "sample", "example"];
    public static readonly string[] DemoOrganizationNames =
        ["Graduation Builders", "Graduation Supply", "Graduation Separate Supply", "Disposable Docker demonstration"];
    public const string DemoEmailSuffix = "@buildpro.test";

    [GeneratedRegex("^buildpro_pilot_[a-z0-9_]{1,48}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatabaseName();

    [GeneratedRegex("^buildpro_provisioner_[a-z0-9_]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex OperatorLoginName();

    [GeneratedRegex("^buildpro_role_initializer_[a-z0-9_]{1,37}$", RegexOptions.CultureInvariant)]
    private static partial Regex RoleInitializerLoginName();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{2,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    [GeneratedRegex("^[0-9]{14}_[A-Za-z0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex MigrationId();

    public static PilotTargetManifest Load(string path, string expectedSha256)
    {
        if (!Path.IsPathFullyQualified(path))
            throw ProvisioningFailure.Target("manifest-path", "--target-manifest must be an absolute path.");
        if (expectedSha256.Length != 64 || !expectedSha256.All(Uri.IsHexDigit))
            throw ProvisioningFailure.Usage("manifest-hash", "--manifest-sha256 must be 64 hexadecimal characters.");
        byte[] bytes;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Attributes.HasFlag(FileAttributes.Directory))
                throw ProvisioningFailure.Target("manifest-file", "The target manifest must be an existing regular file (no links).");
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaximumManifestBytes)
                throw ProvisioningFailure.Target("manifest-size", "The target manifest is too large.");
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw ProvisioningFailure.Target("manifest-unreadable", "The target manifest cannot be read.");
        }

        // Hash and parse the same bytes, so the approved content is exactly what is used.
        var actual = SHA256.HashData(bytes);
        if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(expectedSha256)))
            throw ProvisioningFailure.Target("manifest-hash-mismatch", "The target manifest does not match the approved SHA-256.");
        try
        {
            return JsonSerializer.Deserialize<PilotTargetManifest>(bytes, ManifestJson)
                ?? throw ProvisioningFailure.Target("manifest-invalid", "The target manifest is empty.");
        }
        catch (JsonException)
        {
            throw ProvisioningFailure.Target("manifest-invalid",
                "The target manifest is not valid: every field is required once, unknown fields (including passwords) are refused.");
        }
    }

    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false
    };

    /// <summary>Static, connection-free checks. Any failure rejects the target before a connection is attempted.</summary>
    public static void Validate(PilotTargetManifest m, string targetArgument, string operatorAccount, DateTimeOffset now,
        string command = "target verify")
    {
        static ProvisioningFailure Reject(string code, string message) => ProvisioningFailure.Target(code, message);

        if (m.Purpose is not (Purpose or RoleCatalogPurpose))
            throw Reject("manifest-purpose", "The manifest is not a pilot account or role-catalog approval.");
        var initializesRoles = m.Purpose == RoleCatalogPurpose;
        if (command is not ("target verify" or "audit reconcile") && (command == "roles initialize") != initializesRoles)
            throw Reject("command-not-authorized", "The command requires the corresponding account or role-catalog approval.");
        if (!Label().IsMatch(m.TargetLabel) || ContainsForbidden(m.TargetLabel))
            throw Reject("target-label", "The manifest target label is malformed or names a demo/test/development target.");
        if (!string.Equals(targetArgument, m.TargetLabel, StringComparison.Ordinal))
            throw Reject("target-not-authorized", "--target does not match the approved target label.");
        if (!DatabaseName().IsMatch(m.Database) || ContainsForbidden(m.Database["buildpro_pilot_".Length..]))
            throw Reject("database-name", "Only an approved buildpro_pilot_* database is accepted; demo, test and development databases are refused.");
        var loginPattern = initializesRoles ? RoleInitializerLoginName() : OperatorLoginName();
        if (!loginPattern.IsMatch(m.OperatorLogin))
            throw Reject("operator-login", "The login must be dedicated to the operation approved by the manifest.");
        if (string.IsNullOrWhiteSpace(m.Host) || m.Host.Contains(',') || m.Host.Equals("postgres", StringComparison.OrdinalIgnoreCase)
            || m.Host.StartsWith('/') || m.Port is < 1 or > 65535)
            throw Reject("server-endpoint", "The approved server endpoint is malformed or names the demo stack's internal host.");
        if (m.SystemIdentifier <= 0 || m.DatabaseOid == 0)
            throw Reject("server-identity", "The approval must record the server system identifier and database OID.");
        if (!MigrationId().IsMatch(m.ExpectedSchemaVersion))
            throw Reject("schema-version", "The approval must record the expected EF migration identifier.");
        var loopback = IPAddress.TryParse(m.Host, out var address) && IPAddress.IsLoopback(address);
        if (!(m.SslMode == "VerifyFull" || loopback && m.SslMode == "Disable"))
            throw Reject("tls-mode", "Remote targets require SslMode VerifyFull; Disable is accepted only for a numeric loopback tunnel.");
        if (m.RootCertificatePath is { } root && !Path.IsPathFullyQualified(root))
            throw Reject("tls-root", "RootCertificatePath must be absolute.");
        if (string.IsNullOrWhiteSpace(m.AuthorizationReference) || m.AuthorizationReference.Length > 200
            || ProvisioningRules.ContainsControl(m.AuthorizationReference))
            throw Reject("authorization-reference", "The approval must cite its authorization reference.");
        RequireCurrentApproval(m, now);
        if (m.ApprovedOperatorAccounts.Count == 0
            || !m.ApprovedOperatorAccounts.Contains(operatorAccount, StringComparer.OrdinalIgnoreCase))
            throw Reject("operator-not-approved", "The current operating-system account is not an approved operator for this target.");
    }

    internal static void RequireCurrentApproval(PilotTargetManifest manifest, DateTimeOffset now)
    {
        if (manifest.AuthorizedUntilUtc.Offset != TimeSpan.Zero || manifest.AuthorizedUntilUtc <= now
            || manifest.AuthorizedUntilUtc - now > MaximumAuthorizationWindow)
            throw ProvisioningFailure.Target("authorization-window", "The approval has expired, is not UTC or exceeds the 31-day maximum window.");
    }

    private static bool ContainsForbidden(string value) =>
        ForbiddenFragments.Any(f => value.Contains(f, StringComparison.OrdinalIgnoreCase));

    public static string ConnectionString(PilotTargetManifest m, string password)
    {
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = m.Host,
            Port = m.Port,
            Database = m.Database,
            Username = m.OperatorLogin,
            Password = password,
            SslMode = Enum.Parse<SslMode>(m.SslMode),
            IncludeErrorDetail = false,
            LogParameters = false,
            PersistSecurityInfo = false,
            Pooling = false, // Every physical connection is opened and re-verified by the guard.
            Multiplexing = false,
            SearchPath = "public",
            ApplicationName = "buildpro-account-provisioning",
            Timeout = 15,
            CommandTimeout = 60
        };
        if (m.RootCertificatePath is { } root) settings.RootCertificate = root;
        return settings.ConnectionString;
    }
}

/// <summary>A verified pilot target. Every connection it opens is checked against the approved identity.</summary>
internal sealed class PilotDatabaseTarget
{
    private readonly string _connectionString;
    private readonly ConnectionGuard _guard;

    public PilotTargetManifest Manifest { get; }

    public PilotDatabaseTarget(PilotTargetManifest manifest, string password, TimeProvider clock)
    {
        Manifest = manifest;
        _connectionString = PilotTargetPolicy.ConnectionString(manifest, password);
        _guard = new ConnectionGuard(manifest, clock);
    }

    public BuildProDbContext CreateContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
        // Never fall back to the 'postgres' maintenance database.
        .UseNpgsql(_connectionString, options => options.UseAdminDatabase(Manifest.Database))
        .AddInterceptors(_guard)
        .Options);

    /// <summary>
    /// Proves server, database, login, privileges, schema version and absence of demo markers inside a
    /// READ ONLY transaction. No write is possible during verification.
    /// </summary>
    public async Task<VerifiedTarget> VerifyAsync(CancellationToken ct)
    {
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        await PilotSchema.VerifyAsync(db, Manifest.ExpectedSchemaVersion, ct);
        await PilotSchema.RejectDemoMarkersAsync(db, ct);
        var initializesRoles = Manifest.Purpose == PilotTargetPolicy.RoleCatalogPurpose;
        if (!initializesRoles && !await BusinessRoleCatalog.IsCompleteAsync(db, ct))
            throw ProvisioningFailure.Target("role-catalog-incomplete", "The four business roles must be initialized before account provisioning.");
        await transaction.RollbackAsync(ct);
        return new(Manifest.TargetLabel, Manifest.OperatorLogin, Manifest.SystemIdentifier, Manifest.DatabaseOid,
            Manifest.ExpectedSchemaVersion, Manifest.AuthorizationReference, initializesRoles);
    }

    internal sealed class ConnectionGuard(PilotTargetManifest manifest, TimeProvider clock) : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result)
        {
            // Interactive prompts can outlast the approval checked at command startup.
            PilotTargetPolicy.RequireCurrentApproval(manifest, clock.GetUtcNow());
            var settings = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
            if (settings.Host != manifest.Host || settings.Port != manifest.Port || settings.Database != manifest.Database
                || settings.Username != manifest.OperatorLogin || settings.Pooling || settings.Multiplexing
                || !string.IsNullOrEmpty(settings.Options))
                throw ProvisioningFailure.Target("connection-mismatch", "The connection does not match the approved pilot target.");
            return result;
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection,
            ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(ConnectionOpening(connection, eventData, result));

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            try { PilotIdentityCheck.VerifyAsync(connection, manifest, CancellationToken.None).GetAwaiter().GetResult(); }
            catch
            {
                connection.Close();
                throw;
            }
        }

        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            try { await PilotIdentityCheck.VerifyAsync(connection, manifest, cancellationToken); }
            catch
            {
                await connection.CloseAsync();
                throw;
            }
        }
    }
}

/// <summary>Live server-side proof of the approved identity and least-privilege grants.</summary>
internal static class PilotIdentityCheck
{
    // Server and database identity are proven first, then the login and its privileges.
    internal static readonly string[] IdentityChecks =
    [
        "database-oid", "database-name", "system-identifier", "postgresql-18", "primary-server", "operator-login",
        "operator-role-attributes", "operator-not-owner", "operator-not-schema-owner", "operator-no-role-membership",
        "schema-create-revoked", "database-create-revoked", "database-temporary",
        "other-database-connect", "other-database-temporary"
    ];

    private const string IdentitySql = """
        SELECT
            d.oid::bigint = $1,
            d.datname::text = $2,
            s.system_identifier = $4,
            pg_catalog.current_setting('server_version_num')::int / 10000 = 18,
            NOT pg_catalog.pg_is_in_recovery(),
            session_user::text = $3 AND current_user::text = $3,
            r.rolcanlogin AND NOT (r.rolsuper OR r.rolcreaterole OR r.rolcreatedb OR r.rolreplication OR r.rolbypassrls),
            NOT pg_catalog.pg_has_role(r.oid, d.datdba, 'MEMBER'),
            NOT pg_catalog.pg_has_role(r.oid, n.nspowner, 'MEMBER'),
            NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles g WHERE g.oid <> r.oid
                AND pg_catalog.pg_has_role(r.oid, g.oid, 'MEMBER')),
            NOT pg_catalog.has_schema_privilege(r.oid, 'public', 'CREATE') AND pg_catalog.has_schema_privilege(r.oid, 'public', 'USAGE'),
            NOT pg_catalog.has_database_privilege(r.oid, d.oid, 'CREATE'),
            NOT pg_catalog.has_database_privilege(r.oid, d.oid, 'TEMPORARY'),
            other.connect_count = 0,
            other.temporary_count = 0
        FROM pg_catalog.pg_database d
        JOIN pg_catalog.pg_roles r ON r.rolname = current_user
        JOIN pg_catalog.pg_namespace n ON n.nspname = 'public'
        CROSS JOIN pg_catalog.pg_control_system() AS s
        CROSS JOIN LATERAL (
            SELECT count(*) FILTER (WHERE pg_catalog.has_database_privilege(r.oid, db.oid, 'CONNECT')) AS connect_count,
                   count(*) FILTER (WHERE pg_catalog.has_database_privilege(r.oid, db.oid, 'TEMPORARY')) AS temporary_count
            FROM pg_catalog.pg_database db
            WHERE db.datallowconn AND db.oid <> d.oid
        ) AS other
        WHERE d.datname = pg_catalog.current_database()
        """;

    // Column "*" checks table grants and grants on any column.
    internal sealed record Grant(string Relation, string Privilege, bool Expected, string? Column = null);

    private static readonly Grant[] CommonPrivileges =
    [
        new("public.organizations", "DELETE", false), new("public.organizations", "TRUNCATE", false),
        new("public.users", "DELETE", false), new("public.users", "TRUNCATE", false),
        new("public.user_roles", "TRUNCATE", false), new("public.user_roles", "UPDATE", false, "*"),
        new("public.roles", "SELECT", true), new("public.roles", "UPDATE", false, "*"),
        new("public.roles", "DELETE", false), new("public.roles", "TRUNCATE", false),
        new("public.authentication_sessions", "INSERT", false, "*"), new("public.authentication_sessions", "DELETE", false),
        new("public.authentication_sessions", "TRUNCATE", false),
        new("public.\"__EFMigrationsHistory\"", "SELECT", true), new("public.\"__EFMigrationsHistory\"", "INSERT", false, "*"),
        new("public.\"__EFMigrationsHistory\"", "UPDATE", false, "*"), new("public.\"__EFMigrationsHistory\"", "DELETE", false),
        new("public.\"__EFMigrationsHistory\"", "TRUNCATE", false),
        new("public.project_members", "DELETE", false), new("public.project_members", "TRUNCATE", false),
        new("public.projects", "DELETE", false), new("public.projects", "TRUNCATE", false)
    ];

    internal static readonly Grant[] Privileges =
    [
        .. CommonPrivileges,
        new("public.organizations", "SELECT", true), new("public.organizations", "INSERT", true),
        new("public.organizations", "UPDATE", false), // Only one column is needed for FOR SHARE.
        new("public.organizations", "UPDATE", true, "name"),
        new("public.organizations", "UPDATE", false, "organization_id"), new("public.organizations", "UPDATE", false, "organization_type"),
        new("public.organizations", "UPDATE", false, "status"), new("public.organizations", "UPDATE", false, "created_at"),
        new("public.users", "SELECT", true), new("public.users", "INSERT", true), new("public.users", "UPDATE", false),
        new("public.users", "UPDATE", true, "password_hash"), new("public.users", "UPDATE", true, "status"),
        new("public.users", "UPDATE", false, "user_id"), new("public.users", "UPDATE", false, "organization_id"),
        new("public.users", "UPDATE", false, "email"), new("public.users", "UPDATE", false, "full_name"),
        new("public.users", "UPDATE", false, "created_at"),
        new("public.user_roles", "SELECT", true), new("public.user_roles", "INSERT", true), new("public.user_roles", "DELETE", true),
        new("public.roles", "INSERT", false, "*"),
        new("public.authentication_sessions", "UPDATE", false), new("public.authentication_sessions", "SELECT", false),
        new("public.authentication_sessions", "SELECT", true, "session_id"),
        new("public.authentication_sessions", "SELECT", true, "user_id"),
        new("public.authentication_sessions", "SELECT", true, "revoked_at"),
        new("public.authentication_sessions", "UPDATE", true, "revoked_at")
    ];

    internal static readonly Grant[] RoleInitializationPrivileges =
    [
        .. CommonPrivileges,
        new("public.roles", "INSERT", true),
        new("public.organizations", "SELECT", false), new("public.organizations", "SELECT", true, "name"),
        new("public.organizations", "INSERT", false, "*"), new("public.organizations", "UPDATE", false, "*"),
        new("public.users", "SELECT", false), new("public.users", "SELECT", true, "email"),
        new("public.users", "SELECT", true, "user_id"), new("public.users", "SELECT", true, "organization_id"),
        new("public.users", "SELECT", false, "password_hash"),
        new("public.users", "INSERT", false, "*"), new("public.users", "UPDATE", false, "*"),
        new("public.user_roles", "SELECT", false), new("public.user_roles", "SELECT", true, "user_id"),
        new("public.user_roles", "SELECT", true, "role_id"), new("public.user_roles", "INSERT", false, "*"),
        new("public.user_roles", "DELETE", false),
        new("public.authentication_sessions", "SELECT", false, "*"), new("public.authentication_sessions", "UPDATE", false, "*")
    ];

    private const string PrivilegeSql = """
        SELECT coalesce(array_agg(t.ord::int ORDER BY t.ord), '{}')
        FROM unnest($1::text[], $2::text[], $3::bool[], $4::text[]) WITH ORDINALITY AS t(relation, privilege, expected, col, ord)
        WHERE CASE
            WHEN t.col = '*' THEN pg_catalog.has_any_column_privilege(current_user, t.relation, t.privilege)
            WHEN t.col IS NOT NULL THEN pg_catalog.has_column_privilege(current_user, t.relation, t.col, t.privilege)
            ELSE pg_catalog.has_table_privilege(current_user, t.relation, t.privilege)
        END IS DISTINCT FROM t.expected
        """;

    // Positive grants define the entire application-relation allowlist. PostgreSQL's table-level
    // checks alone miss column grants (for example SELECT(token_hash)), and a denylist of known
    // tables misses excess grants on new or unrelated business tables.
    private const string UnexpectedPrivilegeSql = """
        WITH allowed AS (
            SELECT pg_catalog.to_regclass(relation)::oid AS relation, privilege, col
            FROM unnest($1::text[], $2::text[], $3::text[]) AS t(relation, privilege, col)
        ), application_schemas AS (
            SELECT oid FROM pg_catalog.pg_namespace
            WHERE nspname <> 'information_schema' AND left(nspname, 3) <> 'pg_'
        ), relations AS (
            SELECT c.oid FROM pg_catalog.pg_class c
            JOIN application_schemas n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p', 'v', 'm', 'f')
        )
        SELECT EXISTS (
            SELECT 1 FROM relations r
            CROSS JOIN unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE','TRUNCATE','REFERENCES','TRIGGER','MAINTAIN']) p(privilege)
            WHERE pg_catalog.has_table_privilege(r.oid, p.privilege)
              AND NOT EXISTS (SELECT FROM allowed a WHERE a.relation = r.oid AND a.privilege = p.privilege AND a.col IS NULL)
            UNION ALL
            SELECT 1 FROM relations r
            JOIN pg_catalog.pg_attribute c ON c.attrelid = r.oid AND c.attnum > 0 AND NOT c.attisdropped
            CROSS JOIN unnest(ARRAY['SELECT','INSERT','UPDATE','REFERENCES']) p(privilege)
            WHERE pg_catalog.has_column_privilege(r.oid, c.attnum, p.privilege)
              AND NOT EXISTS (SELECT FROM allowed a WHERE a.relation = r.oid AND a.privilege = p.privilege
                              AND (a.col IS NULL OR a.col = c.attname::text))
            UNION ALL
            SELECT 1 FROM pg_catalog.pg_class c JOIN application_schemas n ON n.oid = c.relnamespace
            -- PostgreSQL can reorder AND predicates. The privilege function rejects non-sequence OIDs.
            WHERE CASE WHEN c.relkind = 'S'
                THEN pg_catalog.has_sequence_privilege(c.oid, 'USAGE,SELECT,UPDATE')
                ELSE false END
            UNION ALL
            SELECT 1 FROM application_schemas n WHERE pg_catalog.has_schema_privilege(n.oid, 'CREATE')
        )
        """;

    public static async Task VerifyAsync(DbConnection connection, PilotTargetManifest manifest, CancellationToken ct)
    {
        var npgsql = (NpgsqlConnection)connection;
        try
        {
            await using (var identity = new NpgsqlCommand(IdentitySql, npgsql))
            {
                identity.Parameters.Add(new() { Value = (long)manifest.DatabaseOid });
                identity.Parameters.Add(new() { Value = manifest.Database });
                identity.Parameters.Add(new() { Value = manifest.OperatorLogin });
                identity.Parameters.Add(new() { Value = manifest.SystemIdentifier });
                await using var reader = await identity.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct))
                    throw ProvisioningFailure.Target("target-identity", "The server did not report the approved database.");
                for (var i = 0; i < IdentityChecks.Length; i++)
                    if (reader.IsDBNull(i) || !reader.GetBoolean(i))
                        throw ProvisioningFailure.Target("target-" + IdentityChecks[i],
                            $"Live target verification failed: {IdentityChecks[i]}. The target is not the approved pilot database or login.");
            }

            await using var privileges = new NpgsqlCommand(PrivilegeSql, npgsql);
            var grants = manifest.Purpose == PilotTargetPolicy.RoleCatalogPurpose ? RoleInitializationPrivileges : Privileges;
            privileges.Parameters.Add(new() { Value = grants.Select(p => p.Relation).ToArray() });
            privileges.Parameters.Add(new() { Value = grants.Select(p => p.Privilege).ToArray() });
            privileges.Parameters.Add(new() { Value = grants.Select(p => p.Expected).ToArray() });
            privileges.Parameters.Add(new() { Value = grants.Select(p => p.Column).ToArray() });
            var failing = (int[])(await privileges.ExecuteScalarAsync(ct))!;
            if (failing.Length > 0)
                throw ProvisioningFailure.Target("target-privileges", "The operator login does not have the approved least-privilege grants: "
                    + string.Join("; ", failing.Select(i => grants[i - 1]).Select(p =>
                        $"{p.Relation} {p.Privilege}{(p.Column is null ? "" : $" ({p.Column})")} must {(p.Expected ? "" : "not ")}be granted")));

            var allowed = grants.Where(grant => grant.Expected).ToArray();
            await using var unexpected = new NpgsqlCommand(UnexpectedPrivilegeSql, npgsql);
            unexpected.Parameters.Add(new() { Value = allowed.Select(p => p.Relation).ToArray() });
            unexpected.Parameters.Add(new() { Value = allowed.Select(p => p.Privilege).ToArray() });
            unexpected.Parameters.Add(new() { Value = allowed.Select(p => p.Column).ToArray() });
            if (await unexpected.ExecuteScalarAsync(ct) is not false)
                throw ProvisioningFailure.Target("target-privileges", "The operator login has privileges outside the approved application relation, column or schema grants.");
        }
        catch (PostgresException)
        {
            // Missing pg_control_system() EXECUTE, missing tables or other server refusals all fail closed.
            throw ProvisioningFailure.Target("target-unverifiable",
                "The server refused a target-verification query (check the documented verification grants and schema).");
        }
    }
}

internal static class PilotSchema
{
    public static async Task VerifyAsync(BuildProDbContext db, string expected, CancellationToken ct)
    {
        var compiled = db.Database.GetMigrations().ToArray();
        if (compiled.Length == 0 || compiled[^1] != expected)
            throw ProvisioningFailure.Target("schema-version-tool",
                "This tool build does not match the approved schema version; use the approved BuildPro revision.");
        if (db.Database.HasPendingModelChanges())
            throw ProvisioningFailure.Target("schema-model", "This tool build has model changes without a migration.");
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray();
        if (!applied.SequenceEqual(compiled, StringComparer.Ordinal))
            throw ProvisioningFailure.Target("schema-version-database",
                "The database migration history does not exactly match the approved schema version.");
    }

    public static async Task RejectDemoMarkersAsync(BuildProDbContext db, CancellationToken ct)
    {
        var names = PilotTargetPolicy.DemoOrganizationNames;
        if (await db.Organizations.AsNoTracking().AnyAsync(o => names.Contains(o.Name), ct)
            || await db.Users.AsNoTracking().AnyAsync(u => u.Email.EndsWith(PilotTargetPolicy.DemoEmailSuffix), ct))
            throw ProvisioningFailure.Target("demo-target", "The target contains graduation/demo identities and is refused.");
    }
}

internal static class OperatorIdentity
{
    /// <summary>The operating-system account running the tool, as matched against the approval.</summary>
    public static string Current()
    {
        if (OperatingSystem.IsWindows())
            return System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        return Environment.UserName;
    }
}
