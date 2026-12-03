using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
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
if (await db.Users.AnyAsync() || await db.Organizations.AnyAsync() || await db.Roles.AnyAsync()
    || await db.MaterialCategories.AnyAsync() || await db.Materials.AnyAsync())
    throw new Exception("Refusing to seed a nonempty database.");
var fixture = JsonDocument.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("BUILDPRO_CLIENT_FIXTURE_FILE")!)).RootElement;
if (fixture.GetProperty("disposableDatabase").GetString() != "buildpro_test_clients18")
    throw new Exception("Invalid disposable fixture marker.");
var hashing = new PasswordHashingService();
var roles = new Dictionary<string, Role>(StringComparer.Ordinal)
{
    [RoleCodes.Manager] = Role.Create(RoleCodes.Manager, "Manager"),
    [RoleCodes.SiteEngineer] = Role.Create(RoleCodes.SiteEngineer, "Site Engineer"),
    [RoleCodes.ProcurementOfficer] = Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer"),
    [RoleCodes.Supplier] = Role.Create(RoleCodes.Supplier, "Supplier"),
    [RoleCodes.SystemAdministrator] = Role.Create(RoleCodes.SystemAdministrator, "System Administrator")
};
var buyer = Organization.Create("Disposable buyer fixture", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
var supplier = Organization.Create("Disposable supplier fixture", OrganizationType.Supplier, OrganizationStatus.Active, TimeProvider.System);

User BusinessUser(string account, string fullName, Organization organization, params string[] roleCodes)
{
    var value = fixture.GetProperty("accounts").GetProperty(account);
    var email = value.GetProperty("email").GetString()!;
    var password = value.GetProperty("password").GetString()!;
    if (!email.EndsWith("@buildpro.test", StringComparison.Ordinal) || password.Length < 32)
        throw new Exception("Only strong synthetic fixture identities are allowed.");
    var user = User.CreateBusinessUser(organization, fullName, email, hashing.Hash(password), UserStatus.Active, TimeProvider.System);
    foreach (var roleCode in roleCodes) user.AssignRole(roles[roleCode], TimeProvider.System);
    return user;
}

var android = BusinessUser("android", "Client Fixture User", buyer, RoleCodes.Manager, RoleCodes.SiteEngineer);
var manager = BusinessUser("manager", "Catalog Manager Fixture", buyer, RoleCodes.Manager);
var engineer = BusinessUser("siteEngineer", "Catalog Site Engineer Fixture", buyer, RoleCodes.SiteEngineer);
var procurement = BusinessUser("procurementOfficer", "Catalog Procurement Fixture", buyer, RoleCodes.ProcurementOfficer);
var supplierUser = BusinessUser("supplier", "Catalog Supplier Fixture", supplier, RoleCodes.Supplier);
var multiRole = BusinessUser("multiRole", "Catalog Multi-role Fixture", buyer, RoleCodes.Manager, RoleCodes.ProcurementOfficer);
var administratorValue = fixture.GetProperty("accounts").GetProperty("systemAdministrator");
var administratorEmail = administratorValue.GetProperty("email").GetString()!;
var administratorPassword = administratorValue.GetProperty("password").GetString()!;
if (!administratorEmail.EndsWith("@buildpro.test", StringComparison.Ordinal) || administratorPassword.Length < 32)
    throw new Exception("Only strong synthetic fixture identities are allowed.");
var administrator = User.CreatePlatformAdministrator("Catalog Administrator Fixture", administratorEmail,
    hashing.Hash(administratorPassword), UserStatus.Active, roles[RoleCodes.SystemAdministrator], TimeProvider.System);

var steel = MaterialCategory.Create("Structural Steel");
var concrete = MaterialCategory.Create("Concrete Products");
var materials = Enumerable.Range(1, 30).Select(index => Material.Create(
    index % 2 == 0 ? steel.Id : concrete.Id,
    index == 1 ? "Search Target Aggregate" : $"Catalog Fixture Material {index:00}",
    index % 3 == 0 ? "ton" : "kg",
    index == 2 ? "Fixture specification" : null)).ToArray();

db.AddRange(buyer, supplier);
db.AddRange(roles.Values);
db.AddRange(android, manager, engineer, procurement, supplierUser, multiRole, administrator);
if (fixture.GetProperty("accounts").TryGetProperty("supplierTwo", out _))
{
    var secondSupplier = Organization.Create("Disposable second supplier fixture",
        OrganizationType.Supplier, OrganizationStatus.Active, TimeProvider.System);
    db.Add(secondSupplier);
    db.Add(BusinessUser("supplierTwo", "Catalog Second Supplier Fixture", secondSupplier, RoleCodes.Supplier));
}
db.AddRange(steel, concrete);
db.AddRange(materials);
await db.SaveChangesAsync();
Console.WriteLine("Disposable client identity and material catalog fixture ready.");
