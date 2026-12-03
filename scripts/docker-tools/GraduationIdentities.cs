using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;

internal static class GraduationIdentities
{
    public static void Add(BuildProDbContext db, JsonElement accounts)
    {
        var clock = TimeProvider.System;
        var buyer = Organization.Create("Graduation Builders", OrganizationType.ConstructionCompany, OrganizationStatus.Active, clock);
        var supplier = Organization.Create("Graduation Supply", OrganizationType.Supplier, OrganizationStatus.Active, clock);
        var otherSupplier = Organization.Create("Graduation Separate Supply", OrganizationType.Supplier, OrganizationStatus.Active, clock);
        var supplierRole = Role.Create(RoleCodes.Supplier, "Supplier");
        var administratorRole = Role.Create(RoleCodes.SystemAdministrator, "System Administrator");
        var roles = new (string Key, string Name, Organization? Organization, Role Role)[]
        {
            ("manager", "Graduation Manager", buyer, Role.Create(RoleCodes.Manager, "Manager")),
            ("siteEngineer", "Graduation Site Engineer", buyer, Role.Create(RoleCodes.SiteEngineer, "Site Engineer")),
            ("procurementOfficer", "Graduation Procurement Officer", buyer, Role.Create(RoleCodes.ProcurementOfficer, "Procurement Officer")),
            ("supplier", "Graduation Supplier", supplier, supplierRole),
            ("uninvitedSupplier", "Graduation Separate Supplier", otherSupplier, supplierRole),
            ("systemAdministrator", "Graduation Platform Administrator", null, administratorRole)
        };
        if (accounts.EnumerateObject().Count() != roles.Length) throw new InvalidOperationException();

        var hasher = new PasswordHashingService();
        var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        db.AddRange(buyer, supplier, otherSupplier);
        foreach (var actor in roles)
        {
            var identity = accounts.GetProperty(actor.Key);
            var email = identity.GetProperty("email").GetString();
            var password = identity.GetProperty("password").GetString();
            if (email is null || !email.EndsWith("@buildpro.test", StringComparison.Ordinal) || !emails.Add(email)
                || password is null || password.Length is < 32 or > 1024)
                throw new InvalidOperationException();

            var hash = hasher.Hash(password);
            if (actor.Organization is { } organization)
            {
                var user = User.CreateBusinessUser(organization, actor.Name, email, hash, UserStatus.Active, clock);
                user.AssignRole(actor.Role, clock);
                db.Add(user);
            }
            else
            {
                db.Add(User.CreatePlatformAdministrator(actor.Name, email, hash, UserStatus.Active, actor.Role, clock));
            }
        }
    }
}
