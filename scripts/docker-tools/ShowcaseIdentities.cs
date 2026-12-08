using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

// Additive, idempotent provisioning of fictional showcase accounts on top of the graduation identities.
// Existing users are reused unchanged (never re-hashed or re-roled); a mismatching existing user blocks the seed.
internal static class ShowcaseIdentities
{
    private const string BuyerOrganization = "Graduation Builders";

    private static readonly (string Key, string Name, string? SupplierOrganization, string Role)[] Accounts =
    [
        ("siteEngineerLina", "Lina Haddad", null, RoleCodes.SiteEngineer),
        ("siteEngineerOmar", "Omar Nassar", null, RoleCodes.SiteEngineer),
        ("procurementOfficerRana", "Rana Khalil", null, RoleCodes.ProcurementOfficer),
        ("supplierCrestline", "Sami Odeh", "Crestline Building Materials", RoleCodes.Supplier),
        ("supplierMeridian", "Dana Saleh", "Meridian Steel & Rebar", RoleCodes.Supplier),
        ("supplierHarborview", "Karim Aziz", "Harborview Electrical Supply", RoleCodes.Supplier),
    ];

    public static async Task<(int Created, int Reused)> EnsureAsync(BuildProDbContext db, JsonElement accounts)
    {
        var clock = TimeProvider.System;
        if (accounts.EnumerateObject().Count() != Accounts.Length) throw new InvalidOperationException();
        var buyer = await db.Organizations.SingleAsync(o => o.Name == BuyerOrganization && o.Type == OrganizationType.ConstructionCompany);
        var roles = await db.Set<Role>().ToDictionaryAsync(r => r.Code, StringComparer.Ordinal);
        var hasher = new PasswordHashingService();
        var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int created = 0, reused = 0;

        foreach (var account in Accounts)
        {
            var identity = accounts.GetProperty(account.Key);
            var email = identity.GetProperty("email").GetString();
            var password = identity.GetProperty("password").GetString();
            if (email is null || !email.EndsWith("@buildpro.test", StringComparison.Ordinal) || !emails.Add(email)
                || password is null || password.Length is < 32 or > 1024)
                throw new InvalidOperationException();

            Organization organization = buyer;
            if (account.SupplierOrganization is { } supplierName)
            {
                organization = db.Organizations.Local.SingleOrDefault(o => o.Name == supplierName && o.Type == OrganizationType.Supplier)
                    ?? await db.Organizations.SingleOrDefaultAsync(o => o.Name == supplierName && o.Type == OrganizationType.Supplier)
                    ?? Organization.Create(supplierName, OrganizationType.Supplier, OrganizationStatus.Active, clock);
                if (db.Entry(organization).State == EntityState.Detached) db.Organizations.Add(organization);
            }

            var normalized = email.ToLowerInvariant();
            var existing = await db.Users.Include(u => u.Roles).ThenInclude(r => r.Role)
                .SingleOrDefaultAsync(u => u.Email.ToLower() == normalized);
            if (existing is not null)
            {
                // Reuse only an exact match; never mutate an account someone else may own.
                if (existing.OrganizationId != organization.Id || existing.Roles.Count != 1
                    || existing.Roles.Single().Role.Code != account.Role)
                    throw new InvalidOperationException();
                reused++;
                continue;
            }

            var user = User.CreateBusinessUser(organization, account.Name, email, hasher.Hash(password), UserStatus.Active, clock);
            user.AssignRole(roles[account.Role], clock);
            db.Users.Add(user);
            created++;
        }
        return (created, reused);
    }
}
