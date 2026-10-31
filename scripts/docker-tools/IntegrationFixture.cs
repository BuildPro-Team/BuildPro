using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.TestFixtures;
using Microsoft.EntityFrameworkCore;

// Temporary verification tool only. Caller has already proved the actual Docker
// database owner, PG18/data directory, model parity and restricted runtime role.
internal static class IntegrationFixture
{
    internal static async Task Seed(BuildProDbContext db, string database)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") throw new InvalidOperationException();
        var run = Environment.GetEnvironmentVariable("BUILDPRO_INTEGRATION_RUN");
        if (run is null || !Regex.IsMatch(run, "\\A[0-9]+-[0-9]+\\z")) throw new InvalidOperationException();
        var path = "/integration/fixture.json";
        var json = File.ReadAllText(path);
        var envelope = FixtureEnvelope.Parse(json); // Same nested-preserving Project parser, unchanged.
        var values = JsonNode.Parse(json)!.AsObject();
        var suffix = database["buildpro_test_docker_".Length..];
        if (!Regex.IsMatch(suffix, "\\A[a-f0-9]{12}\\z") ||
            values["dockerDatabase"]?.GetValue<string>() != database ||
            values["dockerProject"]?.GetValue<string>() != "buildpro-docker-" + suffix ||
            values["integrationRun"]?.GetValue<string>() != run || values.ContainsKey("disposableDatabase"))
            throw new InvalidOperationException();
        if (await db.Users.AnyAsync() || await db.Organizations.AnyAsync() || await db.Roles.AnyAsync()
            || await db.MaterialCategories.AnyAsync() || await db.Materials.AnyAsync() || await db.Projects.AnyAsync())
            throw new InvalidOperationException();
        envelope.RequireUnused(false, false);
        var roles = new[] { RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer,
            RoleCodes.Supplier, RoleCodes.SystemAdministrator }.ToDictionary(code => code, code => Role.Create(code, code));
        db.AddRange(roles.Values);
        var buyer = Organization.Create("Disposable integrated buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
        var supplier = Organization.Create("Disposable integrated supplier", OrganizationType.Supplier, OrganizationStatus.Active, TimeProvider.System);
        var foreign = Organization.Create("Synthetic Other Buyer", OrganizationType.ConstructionCompany, OrganizationStatus.Active, TimeProvider.System);
        db.AddRange(buyer, supplier, foreign);
        var hashing = new PasswordHashingService();
        User Add(string email, string password, string name, Organization org, params string[] codes)
        {
            if (!Regex.IsMatch(email, "\\A[a-z0-9][a-z0-9._+-]{0,63}@buildpro\\.test\\z") ||
                !Regex.IsMatch(password, "\\A[A-Za-z0-9_-]{32,256}\\z")) throw new InvalidOperationException();
            var user = codes.Contains(RoleCodes.SystemAdministrator)
                ? User.CreatePlatformAdministrator(name, email, hashing.Hash(password), UserStatus.Active, roles[RoleCodes.SystemAdministrator], TimeProvider.System)
                : User.CreateBusinessUser(org, name, email, hashing.Hash(password), UserStatus.Active, TimeProvider.System);
            if (!codes.Contains(RoleCodes.SystemAdministrator)) foreach (var code in codes) user.AssignRole(roles[code], TimeProvider.System);
            db.Add(user); return user;
        }
        User Account(string key, string name, Organization org, params string[] codes)
        {
            var account = values["accounts"]![key]!;
            return Add(account["email"]!.GetValue<string>(), account["password"]!.GetValue<string>(), name, org, codes);
        }
        var manager = Account("android", "Client Fixture User", buyer, RoleCodes.Manager, RoleCodes.SiteEngineer);
        if (manager.Email != envelope.Email) throw new InvalidOperationException();
        Account("manager", "Catalog Manager Fixture", buyer, RoleCodes.Manager);
        Account("siteEngineer", "Catalog Site Engineer Fixture", buyer, RoleCodes.SiteEngineer);
        Account("procurementOfficer", "Catalog Procurement Fixture", buyer, RoleCodes.ProcurementOfficer);
        Account("supplier", "Catalog Supplier Fixture", supplier, RoleCodes.Supplier);
        Account("multiRole", "Catalog Multi-role Fixture", buyer, RoleCodes.Manager, RoleCodes.ProcurementOfficer);
        Account("systemAdministrator", "Catalog Administrator Fixture", buyer, RoleCodes.SystemAdministrator);
        var steel = MaterialCategory.Create("Structural Steel");
        var concrete = MaterialCategory.Create("Concrete Products");
        db.AddRange(steel, concrete);
        db.AddRange(Enumerable.Range(1, 30).Select(i => Material.Create(i % 2 == 0 ? steel.Id : concrete.Id,
            i == 1 ? "Search Target Aggregate" : $"Catalog Fixture Material {i:00}", i % 3 == 0 ? "ton" : "kg",
            i == 2 ? "Fixture specification" : null)));
        var identities = new Dictionary<string, User>();
        foreach (var (key, name, role, org) in new[] {
            ("engineer", "Synthetic Project Engineer", RoleCodes.SiteEngineer, buyer),
            ("procurement", "Synthetic Project Procurement", RoleCodes.ProcurementOfficer, buyer),
            ("supplier", "Synthetic Project Supplier", RoleCodes.Supplier, supplier),
            ("administrator", "Synthetic Project Administrator", RoleCodes.SystemAdministrator, buyer),
            ("foreign", "Synthetic Foreign Manager", RoleCodes.Manager, foreign) })
            identities[key] = Add(envelope.AddProjectIdentity(key), envelope.Password, name, org, role);
        await db.SaveChangesAsync();
        var output = JsonNode.Parse(envelope.Serialize())!.AsObject();
        output["managerEmail"] = envelope.Email; output["managerId"] = manager.Id.ToString();
        output["buyerId"] = buyer.Id.ToString();
        foreach (var (key, user) in identities) output[key + "Id"] = user.Id.ToString();
        // Only the mounted fixture is updated; no schema/migration or API startup seed.
        File.WriteAllText(path, output.ToJsonString());
    }
}
