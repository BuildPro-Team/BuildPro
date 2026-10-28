using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

// Add synthetic roles to the already isolated CI auth fixture; never reset it.
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") throw new Exception("CI isolation is required.");
var connection = Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_CONNECTION") ?? throw new Exception("Missing fixture target.");
var config = new NpgsqlConnectionStringBuilder(connection);
if (config.Database != "buildpro_test_clients18" || config.Host != "127.0.0.1" || config.Port != 55418)
    throw new Exception("Refusing non-fixture target.");
await using (var conn = new NpgsqlConnection(connection))
{
    await conn.OpenAsync();
    await using var cmd = new NpgsqlCommand("SELECT pg_get_userbyid(datdba)=current_user, current_setting('data_directory'), current_setting('server_version_num')::int FROM pg_database WHERE datname=current_database()", conn);
    await using var reader = await cmd.ExecuteReaderAsync(); await reader.ReadAsync();
    if (!reader.GetBoolean(0) || reader.GetString(1) != Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_DATA_DIRECTORY") || reader.GetInt32(2) / 10000 != 18)
        throw new Exception("Disposable isolation proof failed.");
}
var path = Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_FILE")!;
var values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
if (!values["email"].EndsWith("@buildpro.test", StringComparison.Ordinal)) throw new Exception("Synthetic fixture required.");
await using var db = new BuildProDbContext(new DbContextOptionsBuilder<BuildProDbContext>().UseNpgsql(connection).Options);
// No migrations: the base fixture already applied them to this fresh container.
if (await db.Projects.AnyAsync()) throw new Exception("Refusing reused Project fixture.");
var manager = await db.Users.SingleAsync(user => user.Email == values["email"]);
var org = await db.Organizations.SingleAsync(organization => organization.Id == manager.OrganizationId);
if (org.Type != OrganizationType.ConstructionCompany || org.Status != OrganizationStatus.Active)
    throw new Exception("Wrong fixture organization.");
var roles = await db.Roles.ToDictionaryAsync(role => role.Code);
foreach (var code in new[] { RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer, RoleCodes.Supplier, RoleCodes.SystemAdministrator })
{
    if (!roles.ContainsKey(code)) { var role = Role.Create(code, code); roles.Add(code, role); db.Add(role); }
}
var foreign = Organization.Create("Synthetic Other Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
var supplier = Organization.Create("Synthetic Supplier", OrganizationType.Supplier, OrganizationStatus.Active, TimeProvider.System);
db.AddRange(foreign, supplier);
void Add(string key, string name, string code, Organization organization)
{
    var email = key + "-projects@buildpro.test";
    var hash = new PasswordHashingService().Hash(values["password"]);
    var person = code == RoleCodes.SystemAdministrator
        ? User.CreatePlatformAdministrator(name, email, hash, UserStatus.Active, roles[code], TimeProvider.System)
        : User.CreateBusinessUser(organization, name, email, hash, UserStatus.Active, TimeProvider.System);
    if (code != RoleCodes.SystemAdministrator) person.AssignRole(roles[code], TimeProvider.System);
    db.Add(person); values[key + "Email"] = email;
}
Add("engineer", "Synthetic Project Engineer", RoleCodes.SiteEngineer, org);
Add("procurement", "Synthetic Project Procurement", RoleCodes.ProcurementOfficer, org);
Add("supplier", "Synthetic Project Supplier", RoleCodes.Supplier, supplier);
Add("administrator", "Synthetic Project Administrator", RoleCodes.SystemAdministrator, org);
Add("foreign", "Synthetic Foreign Manager", RoleCodes.Manager, foreign);
await db.SaveChangesAsync(); File.WriteAllText(path, JsonSerializer.Serialize(values));
Console.WriteLine("PASS: isolated synthetic native Project identities ready.");
