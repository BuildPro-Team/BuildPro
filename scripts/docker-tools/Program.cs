using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

// Deliberate one-shot operator tool; never invoked by API startup.
try
{
    if (args.Length != 1 || args[0] is not ("migrate" or "status" or "seed-demo"))
        throw new InvalidOperationException();
    var config = JsonDocument.Parse(File.ReadAllText("/run/secrets/api_configuration"));
    var connection = config.RootElement.GetProperty("ConnectionStrings").GetProperty("BuildPro").GetString()!;
    var target = IsolatedDatabaseGuard.Validate(connection);
    var database = Environment.GetEnvironmentVariable("BUILDPRO_DATABASE");
    var owner = Environment.GetEnvironmentVariable("BUILDPRO_DATABASE_USER");
    if (target.Host != "postgres" || target.Port != 5432 || target.Database != database || target.Username != owner
        || database is null || !database.StartsWith("buildpro_test_docker_", StringComparison.Ordinal)
        || owner is null || !owner.StartsWith("buildpro_", StringComparison.Ordinal))
        throw new InvalidOperationException();
    await using (var conn = new NpgsqlConnection(connection))
    {
        await conn.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT pg_get_userbyid(datdba)=current_user, current_setting('data_directory'), current_setting('server_version_num')::int FROM pg_database WHERE datname=current_database()", conn);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || !reader.GetBoolean(0) || reader.GetString(1) != "/var/lib/postgresql/18/docker"
            || reader.GetInt32(2) / 10000 != 18) throw new InvalidOperationException();
    }
    await using var db = new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection).Options);
    if (db.Database.HasPendingModelChanges()) throw new InvalidOperationException();
    if (args[0] == "migrate") await db.Database.MigrateAsync();
    if ((await db.Database.GetPendingMigrationsAsync()).Any()) throw new InvalidOperationException();
    if (args[0] == "seed-demo")
    {
        // Explicit synthetic-only seed, only an empty owned disposable database.
        if (await db.Users.AnyAsync() || await db.Organizations.AnyAsync()) throw new InvalidOperationException();
        var identity = JsonDocument.Parse(File.ReadAllText("/run/secrets/demo_identity")).RootElement;
        var email = identity.GetProperty("email").GetString()!;
        if (!email.EndsWith("@buildpro.test", StringComparison.Ordinal)) throw new InvalidOperationException();
        var org = Organization.Create("Disposable Docker demonstration", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
        var user = User.CreateBusinessUser(org, "Docker Demo User", email,
            new PasswordHashingService().Hash(identity.GetProperty("password").GetString()!), UserStatus.Active, TimeProvider.System);
        user.AssignRole(Role.Create(RoleCodes.Manager, "Manager"), TimeProvider.System);
        user.AssignRole(Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer"), TimeProvider.System);
        db.Add(org);
        db.Add(user);
        await db.SaveChangesAsync();
    }
    Console.WriteLine("PASS: owned PostgreSQL 18 target, model parity, approved migration state and requested operation.");
}
catch
{
    Console.Error.WriteLine("FAIL: container operation refused or failed; verify ownership, PostgreSQL readiness, schema parity and private configuration. No dependent verification may proceed.");
    return 1;
}
return 0;
