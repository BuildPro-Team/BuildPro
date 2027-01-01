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

    // The roles.initialize audit action permanently denotes this four-role catalog.
    // A future catalog expansion needs a separate action and reconciliation rule.
    public static IReadOnlyList<string> InitializationCodes { get; } =
        Array.AsReadOnly(Definitions.Select(role => role.Code).ToArray());

    public static async Task<bool> IsCompleteAsync(BuildProDbContext db, CancellationToken ct) =>
        (await MissingAsync(db, Definitions, ct)).Count == 0;

    public static async Task<bool> MatchesInitializationIntentAsync(BuildProDbContext db,
        IReadOnlyList<string>? recordedCodes, CancellationToken ct) =>
        (await MissingAsync(db, DefinitionsForIntent(recordedCodes), ct)).Count == 0;

    private static (string Code, string Name)[] DefinitionsForIntent(IReadOnlyList<string>? recordedCodes)
    {
        if (recordedCodes is null) return Definitions;
        var codes = recordedCodes.ToHashSet(StringComparer.Ordinal);
        var definitions = Definitions.Where(role => codes.Contains(role.Code)).ToArray();
        if (definitions.Length == 0 || definitions.Length != recordedCodes.Count)
            throw ProvisioningFailure.Rejected("reconcile-role-set-invalid",
                "The audit intent has an invalid role set for roles.initialize.");
        return definitions;
    }

    public static async Task InitializeAsync(BuildProDbContext db, CancellationToken ct)
    {
        // Serialize CLI initializers in this database before reading the catalog in READ COMMITTED.
        // The unique role-code constraint still protects against concurrent writes from outside the CLI.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_catalog.pg_advisory_xact_lock(1628314987, 1)", ct);
        var missing = await MissingAsync(db, Definitions, ct);
        if (missing.Count == 0) return;

        db.Roles.AddRange(missing.Select(role => Role.Create(role.Code, role.Name)));
        await db.SaveChangesAsync(ct);
    }

    private static async Task<IReadOnlyList<(string Code, string Name)>> MissingAsync(BuildProDbContext db,
        (string Code, string Name)[] definitions, CancellationToken ct)
    {
        var codes = definitions.Select(role => role.Code).ToArray();
        var existing = await db.Roles.AsNoTracking().Where(role => codes.Contains(role.Code)).ToListAsync(ct);
        return Missing(existing, definitions);
    }

    internal static IReadOnlyList<(string Code, string Name)> Missing(IEnumerable<Role> roles) =>
        Missing(roles, Definitions);

    private static IReadOnlyList<(string Code, string Name)> Missing(IEnumerable<Role> roles,
        (string Code, string Name)[] definitions)
    {
        var byCode = roles.ToDictionary(role => role.Code, StringComparer.Ordinal);
        var missing = new List<(string Code, string Name)>();
        foreach (var role in definitions)
        {
            if (!byCode.TryGetValue(role.Code, out var existing))
                missing.Add(role);
            else if (!string.Equals(existing.Name, role.Name, StringComparison.Ordinal))
                throw ProvisioningFailure.Rejected("role-catalog-conflict", $"The existing definition for {role.Code} conflicts with the expected role.");
        }
        return missing;
    }
}
