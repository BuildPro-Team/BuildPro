using System.Data;
using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

// Deliberate one-shot operator tool; never invoked by API startup.
var phase = "configuration";
try
{
    if (args.Length != 1 || args[0] is not ("migrate" or "status" or "seed-demo" or "seed-graduation" or "seed-showcase-identities"))
        throw new InvalidOperationException();
    var config = JsonDocument.Parse(File.ReadAllText("/run/secrets/operator_configuration"));
    var connection = config.RootElement.GetProperty("ConnectionStrings").GetProperty("BuildPro").GetString()!;
    var target = IsolatedDatabaseGuard.Validate(connection);
    var database = Environment.GetEnvironmentVariable("BUILDPRO_DATABASE");
    var owner = Environment.GetEnvironmentVariable("BUILDPRO_DATABASE_USER");
    if (target.Host != "postgres" || target.Port != 5432 || target.Database != database || target.Username != owner
        || database is null || !database.StartsWith("buildpro_test_docker_", StringComparison.Ordinal)
        || owner is null || !owner.StartsWith("buildpro_", StringComparison.Ordinal))
        throw new InvalidOperationException();
    phase = "database-connect";
    await using (var conn = new NpgsqlConnection(connection))
    {
        await conn.OpenAsync();
        phase = "database-isolation-query";
        await using var command = new NpgsqlCommand("SELECT pg_get_userbyid(datdba)=current_user, current_setting('data_directory'), current_setting('server_version_num')::int, (SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls FROM pg_roles WHERE rolname=current_user) FROM pg_database WHERE datname=current_database()", conn);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException();
        phase = "database-owner";
        if (!reader.GetBoolean(0)) throw new InvalidOperationException();
        phase = "database-directory";
        if (reader.GetString(1) != "/var/lib/postgresql/18/docker") throw new InvalidOperationException();
        phase = "database-version";
        if (reader.GetInt32(2) / 10000 != 18) throw new InvalidOperationException();
        phase = "database-owner-privileges";
        if (reader.GetBoolean(3)) throw new InvalidOperationException();
    }
    phase = "model-parity";
    await using var db = new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection).Options);
    if (db.Database.HasPendingModelChanges()) throw new InvalidOperationException();
    var runtimeUser = config.RootElement.GetProperty("RuntimeUser").GetString()!;
    if (runtimeUser != "buildpro_app_" + database["buildpro_test_docker_".Length..]) throw new InvalidOperationException();
    if (args[0] == "migrate")
    {
        phase = "migration-apply";
        await db.Database.MigrateAsync();
        // Grant only the mapped application tables. The API cannot create schema,
        // administer roles/databases or modify EF migration history.
        phase = "runtime-grants";
        var quote = new NpgsqlCommandBuilder();
        var role = quote.QuoteIdentifier(runtimeUser);
        var name = quote.QuoteIdentifier(database);
        await db.Database.OpenConnectionAsync();
        await using var transaction = await db.Database.GetDbConnection().BeginTransactionAsync();
        await using var grants = db.Database.GetDbConnection().CreateCommand();
        grants.Transaction = transaction;
        // Identifiers cannot be SQL parameters; every interpolated identifier is
        // quoted using the provider, and table names come only from the EF model.
        grants.CommandText = $"REVOKE ALL ON DATABASE {name} FROM PUBLIC; GRANT CONNECT ON DATABASE {name} TO {role}; REVOKE CREATE ON SCHEMA public FROM PUBLIC; GRANT USAGE ON SCHEMA public TO {role}; REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {role}";
        await grants.ExecuteNonQueryAsync();
        foreach (var table in db.Model.GetEntityTypes().Select(entity => entity.GetTableName()).OfType<string>().Distinct())
        {
            var privileges = table switch
            {
                "material_request_decisions" or "notification_links" => "SELECT, INSERT",
                "notifications" => "SELECT, INSERT, UPDATE (is_read)",
                _ => "SELECT, INSERT, UPDATE, DELETE"
            };
            grants.CommandText = $"GRANT {privileges} ON TABLE public.{quote.QuoteIdentifier(table)} TO {role}";
            await grants.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
    phase = "migration-state";
    if ((await db.Database.GetPendingMigrationsAsync()).Any()) throw new InvalidOperationException();
    var runtimeConnection = config.RootElement.GetProperty("RuntimeConnection").GetString()!;
    var runtimeTarget = new NpgsqlConnectionStringBuilder(runtimeConnection);
    if (runtimeTarget.Host != target.Host || runtimeTarget.Port != target.Port || runtimeTarget.Database != database || runtimeTarget.Username != runtimeUser)
        throw new InvalidOperationException();
    phase = "runtime-privileges";
    await using (var conn = new NpgsqlConnection(runtimeConnection))
    {
        await conn.OpenAsync();
        await using var command = new NpgsqlCommand(RuntimePrivileges.Query, conn);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException();
        var snapshot = new RuntimePrivilegeSnapshot(reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2),
            reader.GetBoolean(3), reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7));
        if (RuntimePrivileges.Violation(snapshot) is { } violation) throw new OperatorGuardException(violation);

        await reader.DisposeAsync();
        command.CommandText = """
            SELECT has_table_privilege('public.material_request_decisions', 'SELECT')
                AND has_table_privilege('public.material_request_decisions', 'INSERT')
                AND NOT has_table_privilege('public.material_request_decisions', 'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                AND has_table_privilege('public.notifications', 'SELECT')
                AND has_table_privilege('public.notifications', 'INSERT')
                AND has_column_privilege('public.notifications', 'is_read', 'UPDATE')
                AND NOT has_column_privilege('public.notifications', 'content', 'UPDATE')
                AND NOT has_table_privilege('public.notifications', 'UPDATE,DELETE,TRUNCATE')
                AND has_table_privilege('public.notification_links', 'SELECT')
                AND has_table_privilege('public.notification_links', 'INSERT')
                AND NOT has_table_privilege('public.notification_links', 'UPDATE,DELETE,TRUNCATE')
            """;
        if (await command.ExecuteScalarAsync() is not true) throw new InvalidOperationException();
    }
    if (args[0] is "seed-demo" or "seed-graduation")
    {
        phase = "synthetic-seed";
        // Serialize operator seeds and preserve the existing empty-database requirement.
        await using var seedTransaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE public.organizations, public.users IN SHARE ROW EXCLUSIVE MODE");
        if (await db.Users.AnyAsync() || await db.Organizations.AnyAsync()) throw new InvalidOperationException();
        using var demo = JsonDocument.Parse(File.ReadAllText("/run/secrets/demo_identity"));
        if (args[0] == "seed-graduation")
        {
            GraduationIdentities.Add(db, demo.RootElement.GetProperty("graduationAccounts"));
        }
        else
        {
            var identity = demo.RootElement;
            var email = identity.GetProperty("email").GetString()!;
            if (!email.EndsWith("@buildpro.test", StringComparison.Ordinal)) throw new InvalidOperationException();
            var org = Organization.Create("Disposable Docker demonstration", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
            var user = User.CreateBusinessUser(org, "Docker Demo User", email,
                new PasswordHashingService().Hash(identity.GetProperty("password").GetString()!), UserStatus.Active, TimeProvider.System);
            user.AssignRole(Role.Create(RoleCodes.Manager, "Manager"), TimeProvider.System);
            user.AssignRole(Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer"), TimeProvider.System);
            db.AddRange(org, user);
        }
        await db.SaveChangesAsync();
        await seedTransaction.CommitAsync();
    }
    if (args[0] == "seed-showcase-identities")
    {
        phase = "showcase-identities";
        // Additive and idempotent: requires the graduation identities, reuses exact matches and
        // never changes an existing account. Emits counts only, never identities or secrets.
        await using var seedTransaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE public.organizations, public.users IN SHARE ROW EXCLUSIVE MODE");
        using var demo = JsonDocument.Parse(File.ReadAllText("/run/secrets/demo_identity"));
        var (created, reused) = await ShowcaseIdentities.EnsureAsync(db, demo.RootElement.GetProperty("showcaseAccounts"));
        await db.SaveChangesAsync();
        await seedTransaction.CommitAsync();
        Console.WriteLine($"SHOWCASE: identities created={created}; reused={reused}.");
    }
    Console.WriteLine("PASS: owned PostgreSQL 18 target, model parity, approved migration state and requested operation.");
}
catch (Exception exception)
{
    // Fixed phase names only: never emit provider errors, SQL or connection values.
    var state = exception is PostgresException postgres ? postgres.SqlState : "none";
    if (exception is OperatorGuardException guard) phase += "-" + guard.Reason;
    Console.WriteLine($"FAIL: container operation phase={phase}; sqlstate={state}; dependent verification blocked.");
    return 1;
}
return 0;
