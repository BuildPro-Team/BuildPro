using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

// Test-only entry point. The orchestrator verifies the fresh CI service container;
// this second boundary verifies ownership, version and its exact data directory.
var connection = Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_CONNECTION") ?? throw new Exception("Missing disposable fixture.");
var config = new NpgsqlConnectionStringBuilder(connection);
if (config.Database != "buildpro_test_clients18" || config.Host != "127.0.0.1" || config.Port != 55418)
    throw new Exception("Refusing non-fixture target.");
await using (var conn = new NpgsqlConnection(connection))
{
    await conn.OpenAsync();
    await using var cmd = new NpgsqlCommand("SELECT pg_get_userbyid(datdba)=current_user, current_setting('data_directory'), current_setting('server_version_num')::int FROM pg_database WHERE datname=current_database()", conn);
    await using var reader = await cmd.ExecuteReaderAsync();
    await reader.ReadAsync();
    if (!reader.GetBoolean(0) || reader.GetString(1) != Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_DATA_DIRECTORY") || reader.GetInt32(2) / 10000 != 18)
        throw new Exception("Disposable isolation proof failed.");
}
await using var db = new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection).Options);
await db.Database.MigrateAsync();
if (await db.Users.AnyAsync()) throw new Exception("Refusing to seed a nonempty database.");
var fixture = JsonDocument.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_FILE")!)).RootElement;
var email = fixture.GetProperty("email").GetString()!;
if (!email.EndsWith("@buildpro.test", StringComparison.Ordinal)) throw new Exception("Only synthetic fixture identities are allowed.");
var org = Organization.Create("Disposable client fixture", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
var user = User.CreateBusinessUser(org, "Client Fixture User", email, new PasswordHashingService().Hash(fixture.GetProperty("password").GetString()!), UserStatus.Active, TimeProvider.System);
user.AssignRole(Role.Create(RoleCodes.Manager, "Manager"), TimeProvider.System);
user.AssignRole(Role.Create(RoleCodes.SiteEngineer, "Site Engineer"), TimeProvider.System);
db.Add(org); db.Add(user); await db.SaveChangesAsync();
Console.WriteLine("Disposable client identity fixture ready.");
