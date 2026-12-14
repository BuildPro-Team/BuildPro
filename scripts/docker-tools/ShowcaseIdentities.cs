using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

/// <summary>Facts about an existing account that decide whether the showcase seed may reuse it.</summary>
public sealed record ExistingAccount(
    Guid? OrganizationId,
    OrganizationType? OrganizationType,
    OrganizationStatus? OrganizationStatus,
    UserStatus Status,
    IReadOnlyList<string> RoleCodes,
    bool CredentialMatches);

// Additive, idempotent provisioning of fictional showcase accounts on top of the graduation identities.
// Existing users are reused unchanged (never re-hashed or re-roled); any mismatch blocks the whole seed.
public static class ShowcaseIdentities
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

    /// <summary>Returns a fixed reason code when an existing account must not be reused, otherwise null.</summary>
    public static string? ReuseProblem(ExistingAccount existing, Guid organizationId, OrganizationType organizationType,
        string role) => existing switch
    {
        _ when existing.OrganizationId != organizationId => "account-organization",
        _ when existing.OrganizationType != organizationType => "account-organization-type",
        _ when existing.OrganizationStatus != OrganizationStatus.Active => "account-organization-inactive",
        _ when existing.Status != UserStatus.Active => "account-inactive",
        _ when existing.RoleCodes.Count != 1 || existing.RoleCodes[0] != role => "account-role",
        _ when !existing.CredentialMatches => "account-credential",
        _ => null
    };

    /// <summary>Validates one private fixture entry; returns a fixed reason code or null.</summary>
    public static string? FixtureProblem(string? email, string? password, ISet<string> seenEmails) =>
        email is null || !email.EndsWith("@buildpro.test", StringComparison.Ordinal) ? "fixture-email"
        : !seenEmails.Add(email) ? "fixture-duplicate-email"
        : password is null || password.Length is < 32 or > 1024 ? "fixture-password"
        : null;

    public static async Task<(int Created, int Reused)> EnsureAsync(BuildProDbContext db, JsonElement accounts)
    {
        var clock = TimeProvider.System;
        if (accounts.ValueKind != JsonValueKind.Object || accounts.EnumerateObject().Count() != Accounts.Length)
            throw new OperatorGuardException("fixture-shape");
        var buyer = await SingleOrganizationAsync(db, BuyerOrganization, OrganizationType.ConstructionCompany)
            ?? throw new OperatorGuardException("buyer-organization-missing");
        if (buyer.Status != OrganizationStatus.Active) throw new OperatorGuardException("buyer-organization-inactive");
        // Check all supplier organizations before staging any users or organizations.
        var suppliers = new Dictionary<string, Organization>(StringComparer.Ordinal);
        foreach (var name in Accounts.Select(account => account.SupplierOrganization).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var supplier = db.Organizations.Local.SingleOrDefault(o => o.Name == name && o.Type == OrganizationType.Supplier)
                ?? await SingleOrganizationAsync(db, name, OrganizationType.Supplier)
                ?? Organization.Create(name, OrganizationType.Supplier, OrganizationStatus.Active, clock);
            if (supplier.Status != OrganizationStatus.Active) throw new OperatorGuardException("supplier-organization-inactive");
            suppliers.Add(name, supplier);
        }

        var roles = await db.Roles.ToDictionaryAsync(r => r.Code, StringComparer.Ordinal);
        var hasher = new PasswordHashingService();
        var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int created = 0, reused = 0;

        foreach (var account in Accounts)
        {
            if (!accounts.TryGetProperty(account.Key, out var identity)) throw new OperatorGuardException("fixture-shape");
            var email = identity.TryGetProperty("email", out var e) ? e.GetString() : null;
            var password = identity.TryGetProperty("password", out var p) ? p.GetString() : null;
            if (FixtureProblem(email, password, emails) is { } fixtureProblem) throw new OperatorGuardException(fixtureProblem);
            if (!roles.TryGetValue(account.Role, out var role)) throw new OperatorGuardException("role-missing");

            var type = account.SupplierOrganization is null ? OrganizationType.ConstructionCompany : OrganizationType.Supplier;
            var organization = buyer;
            if (account.SupplierOrganization is { } supplierName)
            {
                organization = suppliers[supplierName];
                if (db.Entry(organization).State == EntityState.Detached) db.Organizations.Add(organization);
            }

            var normalized = email!.ToLowerInvariant();
            var matches = await db.Users.Include(u => u.Roles).ThenInclude(r => r.Role)
                .Where(u => u.Email.ToLower() == normalized).ToListAsync();
            if (matches.Count > 1) throw new OperatorGuardException("account-ambiguous");
            if (matches.SingleOrDefault() is { } existing)
            {
                var owner = existing.OrganizationId is { } id ? await db.Organizations.SingleOrDefaultAsync(o => o.Id == id) : null;
                var facts = new ExistingAccount(existing.OrganizationId, owner?.Type, owner?.Status, existing.Status,
                    existing.Roles.Select(r => r.Role.Code).ToArray(),
                    hasher.Verify(password!, PasswordHash.FromEncoded(existing.PasswordHash)));
                if (ReuseProblem(facts, organization.Id, type, account.Role) is { } problem) throw new OperatorGuardException(problem);
                reused++;
                continue;
            }

            var user = User.CreateBusinessUser(organization, account.Name, email, hasher.Hash(password!), UserStatus.Active, clock);
            user.AssignRole(role, clock);
            db.Users.Add(user);
            created++;
        }
        return (created, reused);
    }

    private static async Task<Organization?> SingleOrganizationAsync(BuildProDbContext db, string name, OrganizationType type)
    {
        var matches = await db.Organizations.Where(o => o.Name == name && o.Type == type).Take(2).ToListAsync();
        return matches.Count > 1 ? throw new OperatorGuardException("organization-ambiguous") : matches.SingleOrDefault();
    }
}
