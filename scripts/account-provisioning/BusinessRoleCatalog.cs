using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.AccountProvisioning;

internal static class BusinessRoleCatalog
{
    private static readonly (string Code, string Name)[] Definitions =
    [
        (RoleCodes.Manager, "Manager"),
        (RoleCodes.ProcurementOfficer, "Procurement Officer"),
        (RoleCodes.SiteEngineer, "Site Engineer"),
        (RoleCodes.Supplier, "Supplier")
    ];

    private static readonly string[] Codes = Definitions.Select(role => role.Code).ToArray();

    public static async Task<bool> IsCompleteAsync(BuildProDbContext db, CancellationToken ct) =>
        (await MissingAsync(db, ct)).Count == 0;

    public static async Task InitializeAsync(BuildProDbContext db, CancellationToken ct)
    {
        // Serialize CLI initializers in this database before reading the catalog in READ COMMITTED.
        // The unique role-code constraint still protects against concurrent writes from outside the CLI.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_catalog.pg_advisory_xact_lock(1628314987, 1)", ct);
        var missing = await MissingAsync(db, ct);
        if (missing.Count == 0) return;

        db.Roles.AddRange(missing.Select(role => Role.Create(role.Code, role.Name)));
        await db.SaveChangesAsync(ct);
    }

    private static async Task<IReadOnlyList<(string Code, string Name)>> MissingAsync(BuildProDbContext db, CancellationToken ct) =>
        Missing(await db.Roles.AsNoTracking().Where(role => Codes.Contains(role.Code)).ToListAsync(ct));

    internal static IReadOnlyList<(string Code, string Name)> Missing(IEnumerable<Role> roles)
    {
        var byCode = roles.ToDictionary(role => role.Code, StringComparer.Ordinal);
        var missing = new List<(string Code, string Name)>();
        foreach (var role in Definitions)
        {
            if (!byCode.TryGetValue(role.Code, out var existing))
                missing.Add(role);
            else if (!string.Equals(existing.Name, role.Name, StringComparison.Ordinal))
                throw ProvisioningFailure.Rejected("role-catalog-conflict", $"The existing definition for {role.Code} conflicts with the expected business role.");
        }
        return missing;
    }
}
