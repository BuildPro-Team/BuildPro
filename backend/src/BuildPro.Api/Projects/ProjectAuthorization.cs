using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace BuildPro.Api.Projects;

public static class ProjectAuthorization
{
    public const string Read = "Projects.Read";
    public const string Manage = "Projects.Manage";
    public static void AddProjectPolicies(AuthorizationOptions options)
    {
        // Coarse capability gates only. Stores recheck authoritative organization/resource state.
        options.AddPolicy(Read, x => x.RequireAuthenticatedUser().RequireRole(RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer));
        options.AddPolicy(Manage, x => x.RequireAuthenticatedUser().RequireRole(RoleCodes.Manager));
    }
}
