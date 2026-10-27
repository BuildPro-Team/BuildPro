using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace BuildPro.Api.Materials;

public static class MaterialCatalogAuthorization
{
    public const string ReadPolicy = "MaterialCatalog.Read";
    public const string ManagePolicy = "MaterialCatalog.Manage";

    public static void AddMaterialCatalogPolicies(AuthorizationOptions options)
    {
        options.AddPolicy(ReadPolicy, policy => policy
            .RequireAuthenticatedUser()
            .RequireRole(
                RoleCodes.Manager,
                RoleCodes.SiteEngineer,
                RoleCodes.ProcurementOfficer,
                RoleCodes.Supplier));
        options.AddPolicy(ManagePolicy, policy => policy
            .RequireAuthenticatedUser()
            .RequireRole(RoleCodes.ProcurementOfficer));
    }
}
