using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

// Only the orchestrator's newly-created, owned private-cluster database is accepted.
var connection = Environment.GetEnvironmentVariable("BUILDPRO_PROJECT_FIXTURE_CONNECTION") ?? throw new Exception("Missing disposable target.");
var config = new NpgsqlConnectionStringBuilder(connection);
if (config.Database != Environment.GetEnvironmentVariable("BUILDPRO_PROJECT_FIXTURE_DATABASE") ||
    !config.Database!.StartsWith("buildpro_test_projects22_web_", StringComparison.Ordinal) ||
    config.Host != Environment.GetEnvironmentVariable("BUILDPRO_PROJECT_FIXTURE_SOCKET") || !config.Host!.StartsWith('/'))
    throw new Exception("Refusing non-fixture target.");
await using (var conn = new NpgsqlConnection(connection))
{
    await conn.OpenAsync();
    await using var cmd = new NpgsqlCommand("SELECT pg_get_userbyid(datdba)=current_user, current_setting('data_directory'), current_setting('server_version_num')::int, current_setting('listen_addresses') FROM pg_database WHERE datname=current_database()", conn);
    await using var reader = await cmd.ExecuteReaderAsync(); await reader.ReadAsync();
    if (!reader.GetBoolean(0) || reader.GetString(1) != Environment.GetEnvironmentVariable("BUILDPRO_PROJECT_FIXTURE_DATA_DIRECTORY") || reader.GetInt32(2) / 10000 != 18 || reader.GetString(3) != "")
        throw new Exception("Disposable isolation proof failed.");
}
await using var db = new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection).Options);
await db.Database.MigrateAsync();
if (await db.Users.AnyAsync() || await db.Organizations.AnyAsync()) throw new Exception("Refusing nonempty fixture.");
var path = Environment.GetEnvironmentVariable("BUILDPRO_PROJECT_FIXTURE_FILE")!;
var fixture = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
var clock = TimeProvider.System;
var org = Organization.Create("Synthetic Web Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, clock);
var foreign = Organization.Create("Synthetic Other Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, clock);
var supplier = Organization.Create("Synthetic Web Supplier", OrganizationType.Supplier, OrganizationStatus.Active, clock);
db.AddRange(org, foreign, supplier);
var roles = new[] { RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer, RoleCodes.Supplier, RoleCodes.SystemAdministrator }.ToDictionary(code => code, code => Role.Create(code, code));
db.AddRange(roles.Values);
void Add(string key, string name, string role, Organization organization)
{
    var email = key + "@buildpro.test";
    var hash = new PasswordHashingService().Hash(fixture["password"]);
    var user = role == RoleCodes.SystemAdministrator
        ? User.CreatePlatformAdministrator(name, email, hash, UserStatus.Active, roles[role], clock)
        : User.CreateBusinessUser(organization, name, email, hash, UserStatus.Active, clock);
    if (role != RoleCodes.SystemAdministrator) user.AssignRole(roles[role], clock);
    db.Add(user); fixture[key + "Email"] = email; fixture[key + "Id"] = user.Id.ToString();
}
Add("manager", "Synthetic Web Manager", RoleCodes.Manager, org);
Add("engineer", "Synthetic Web Engineer", RoleCodes.SiteEngineer, org);
Add("procurement", "Synthetic Web Procurement", RoleCodes.ProcurementOfficer, org);
Add("supplier", "Synthetic Web Supplier", RoleCodes.Supplier, supplier);
Add("administrator", "Synthetic Web Administrator", RoleCodes.SystemAdministrator, org);
Add("foreign", "Synthetic Foreign Manager", RoleCodes.Manager, foreign);
await db.SaveChangesAsync();
File.WriteAllText(path, JsonSerializer.Serialize(fixture));
Console.WriteLine("PASS: disposable Project Web identities seeded.");
