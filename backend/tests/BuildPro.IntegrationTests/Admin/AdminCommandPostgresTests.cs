using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using BuildPro.Application.Admin;
using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Admin;
using BuildPro.Infrastructure.Authentication;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildPro.IntegrationTests.Admin;

// Admin mutations against the verified disposable PostgreSQL 18 cluster only (skipped without its proof). Every test
// asserts the stored rows and session state, not just the command outcome.
[Collection("PostgreSQL")]
public sealed class AdminCommandPostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record World(Guid Admin, Guid InactiveAdmin, Guid Builder, Guid Supplier, Guid Manager, Guid Vendor, Guid Project);

    private async Task<World> SeedAsync()
    {
        await using var db = fixture.CreateContext();
        var roles = new[] { RoleCodes.SystemAdministrator, RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer, RoleCodes.Supplier }
            .ToDictionary(code => code, code => Role.Create(code, code));
        var builder = Organization.Create("Synthetic Builder", OrganizationType.ConstructionCompany, OrganizationStatus.Active, PostgresFixture.Clock);
        var supplier = Organization.Create("Synthetic Supplier", OrganizationType.Supplier, OrganizationStatus.Active, PostgresFixture.Clock);
        var admin = User.CreatePlatformAdministrator("Synthetic Admin", "admin@example.test", PostgresFixture.Hash, UserStatus.Active,
            roles[RoleCodes.SystemAdministrator], PostgresFixture.Clock);
        var retired = User.CreatePlatformAdministrator("Retired Admin", "retired@example.test", PostgresFixture.Hash, UserStatus.Inactive,
            roles[RoleCodes.SystemAdministrator], PostgresFixture.Clock);
        var manager = User.CreateBusinessUser(builder, "Synthetic Manager", "manager@example.test", PostgresFixture.Hash, UserStatus.Active, PostgresFixture.Clock);
        manager.AssignRole(roles[RoleCodes.Manager], PostgresFixture.Clock);
        var vendor = User.CreateBusinessUser(supplier, "Synthetic Vendor", "vendor@example.test", PostgresFixture.Hash, UserStatus.Active, PostgresFixture.Clock);
        vendor.AssignRole(roles[RoleCodes.Supplier], PostgresFixture.Clock);
        db.AddRange(roles.Values);
        db.AddRange(builder, supplier, admin, retired, manager, vendor);
        await db.SaveChangesAsync();
        var project = Project.Create(builder, manager, "Synthetic Tower", PostgresFixture.Clock);
        db.Add(project);
        await db.SaveChangesAsync();
        return new(admin.Id, retired.Id, builder.Id, supplier.Id, manager.Id, vendor.Id, project.Id);
    }

    private PostgresAdminCommands Commands(params IInterceptor[] interceptors) =>
        new(interceptors.Length == 0 ? fixture : new InterceptedFactory(fixture, interceptors), PostgresFixture.Clock);

    private PostgresAdminQueries Queries => new(fixture);
    private static AdminActor Actor(Guid id) => new(id, null);

    private async Task<string> UserRevisionAsync(World world, Guid user) => (await Queries.UserAsync(Actor(world.Admin), user, default))!.Revision!;
    private async Task<string> OrganizationRevisionAsync(World world, Guid organization) =>
        (await Queries.OrganizationAsync(Actor(world.Admin), organization, default))!.Revision!;

    private PostgresAuthenticationStore Sessions => new(fixture, new TestSessionClock(), new SessionPolicy());

    private async Task<byte[]> SignInAsync(Guid userId)
    {
        await using var db = fixture.CreateContext();
        var email = await db.Users.Where(user => user.Id == userId).Select(user => user.Email).SingleAsync();
        var account = await Sessions.FindAccountAsync(email, default) ?? throw new InvalidOperationException("Account missing.");
        var digest = SHA256.HashData(RandomNumberGenerator.GetBytes(32));
        Assert.NotNull(await Sessions.CreateAsync(account, digest, SessionTransport.WebCookie, null, default));
        return digest;
    }

    private async Task<User> ReloadAsync(Guid id)
    {
        await using var db = fixture.CreateContext();
        return await db.Users.AsNoTracking().Include(user => user.Roles).ThenInclude(role => role.Role).SingleAsync(user => user.Id == id);
    }

    private static string[] Codes(User user) => user.Roles.Select(role => role.Role.Code).Order(StringComparer.Ordinal).ToArray();

    [PostgresFact]
    public async Task Only_active_platform_administrators_can_mutate()
    {
        var world = await SeedAsync();
        var revision = await UserRevisionAsync(world, world.Manager);
        var change = new AdminStatusChange("INACTIVE");
        Assert.Equal(AdminCommandStatus.Forbidden, (await Commands().SetUserStatusAsync(new AdminActor(world.Manager, world.Builder), world.Manager, revision, change, default)).Status);
        Assert.Equal(AdminCommandStatus.Forbidden, (await Commands().SetUserStatusAsync(Actor(world.Manager), world.Manager, revision, change, default)).Status);
        Assert.Equal(AdminCommandStatus.Forbidden, (await Commands().SetUserStatusAsync(Actor(world.InactiveAdmin), world.Manager, revision, change, default)).Status);
        Assert.Equal(AdminCommandStatus.Forbidden, (await Commands().CreateOrganizationAsync(Actor(world.InactiveAdmin),
            new AdminOrganizationCreate("Blocked Org", "SUPPLIER"), default)).Status);
        Assert.Equal(UserStatus.Active, (await ReloadAsync(world.Manager)).Status);
        await using var db = fixture.CreateContext();
        Assert.Equal(2, await db.Organizations.CountAsync());
    }

    [PostgresFact]
    public async Task Role_changes_persist_enforce_eligibility_and_revoke_only_that_accounts_sessions()
    {
        var world = await SeedAsync();
        var managerSession = await SignInAsync(world.Manager);
        var vendorSession = await SignInAsync(world.Vendor);
        var revision = await UserRevisionAsync(world, world.Manager);

        var result = await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, revision,
            new AdminRoleChange([RoleCodes.Manager, RoleCodes.SiteEngineer]), default);
        Assert.Equal(AdminCommandStatus.Success, result.Status);
        Assert.NotEqual(revision, result.Revision);
        Assert.Equal(new[] { RoleCodes.Manager, RoleCodes.SiteEngineer }, Codes(await ReloadAsync(world.Manager)));
        Assert.Null(await Sessions.ValidateAsync(managerSession, SessionTransport.WebCookie, false, default)); // Stale role claims are gone.
        Assert.NotNull(await Sessions.ValidateAsync(vendorSession, SessionTransport.WebCookie, false, default));

        Assert.Equal(AdminCommandStatus.StaleRevision, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, revision,
            new AdminRoleChange([RoleCodes.Manager]), default)).Status);
        var current = result.Revision!;
        Assert.Equal(AdminCommandStatus.RoleNotEligible, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, current,
            new AdminRoleChange([RoleCodes.Supplier]), default)).Status);
        Assert.Equal(AdminCommandStatus.RoleNotEligible, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, current,
            new AdminRoleChange([RoleCodes.SystemAdministrator]), default)).Status);
        Assert.Equal(AdminCommandStatus.Invalid, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, current,
            new AdminRoleChange([]), default)).Status);
        Assert.Equal(AdminCommandStatus.NoChange, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, current,
            new AdminRoleChange([RoleCodes.SiteEngineer, RoleCodes.Manager]), default)).Status);
        Assert.Equal(new[] { RoleCodes.Manager, RoleCodes.SiteEngineer }, Codes(await ReloadAsync(world.Manager)));
    }

    [PostgresFact]
    public async Task Platform_accounts_including_the_caller_and_the_last_administrator_are_protected()
    {
        var world = await SeedAsync();
        var self = await UserRevisionAsync(world, world.Admin);
        Assert.Equal(AdminCommandStatus.PlatformAccountProtected, (await Commands().SetUserStatusAsync(Actor(world.Admin), world.Admin, self,
            new AdminStatusChange("INACTIVE"), default)).Status);
        Assert.Equal(AdminCommandStatus.PlatformAccountProtected, (await Commands().SetRolesAsync(Actor(world.Admin), world.Admin, self,
            new AdminRoleChange([RoleCodes.Manager]), default)).Status);
        var retired = await UserRevisionAsync(world, world.InactiveAdmin);
        Assert.Equal(AdminCommandStatus.PlatformAccountProtected, (await Commands().SetUserStatusAsync(Actor(world.Admin), world.InactiveAdmin, retired,
            new AdminStatusChange("ACTIVE"), default)).Status);
        Assert.Equal(UserStatus.Active, (await ReloadAsync(world.Admin)).Status);
        Assert.Equal(UserStatus.Inactive, (await ReloadAsync(world.InactiveAdmin)).Status);
        Assert.Equal(1, (await Queries.DashboardAsync(Actor(world.Admin), default))!.ActiveAdministrators);
    }

    [PostgresFact]
    public async Task Status_changes_revoke_sessions_and_reactivation_does_not_resurrect_them()
    {
        var world = await SeedAsync();
        var session = await SignInAsync(world.Manager);
        var deactivated = await Commands().SetUserStatusAsync(Actor(world.Admin), world.Manager, await UserRevisionAsync(world, world.Manager),
            new AdminStatusChange("INACTIVE"), default);
        Assert.Equal(AdminCommandStatus.Success, deactivated.Status);
        Assert.Equal(UserStatus.Inactive, (await ReloadAsync(world.Manager)).Status);
        Assert.Null(await Sessions.ValidateAsync(session, SessionTransport.WebCookie, false, default));
        Assert.Null(await Sessions.CreateAsync((await Sessions.FindAccountAsync("manager@example.test", default))!,
            SHA256.HashData(RandomNumberGenerator.GetBytes(32)), SessionTransport.WebCookie, null, default));
        Assert.Equal(AdminCommandStatus.AccountNotActive, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager, deactivated.Revision!,
            new AdminRoleChange([RoleCodes.SiteEngineer]), default)).Status);

        var reactivated = await Commands().SetUserStatusAsync(Actor(world.Admin), world.Manager, deactivated.Revision!, new AdminStatusChange("ACTIVE"), default);
        Assert.Equal(AdminCommandStatus.Success, reactivated.Status);
        Assert.Null(await Sessions.ValidateAsync(session, SessionTransport.WebCookie, false, default));
        Assert.Equal(AdminCommandStatus.NoChange, (await Commands().SetUserStatusAsync(Actor(world.Admin), world.Manager, reactivated.Revision!,
            new AdminStatusChange("ACTIVE"), default)).Status);
        Assert.Equal(new[] { RoleCodes.Manager }, Codes(await ReloadAsync(world.Manager)));
        await using var db = fixture.CreateContext();
        Assert.True(await db.Projects.AnyAsync(project => project.Id == world.Project)); // Business records are untouched.
    }

    [PostgresFact]
    public async Task Concurrent_changes_with_the_same_revision_commit_exactly_once()
    {
        var world = await SeedAsync();
        var revision = await UserRevisionAsync(world, world.Manager);
        var outcomes = await Task.WhenAll(
            Commands().SetUserStatusAsync(Actor(world.Admin), world.Manager, revision, new AdminStatusChange("SUSPENDED"), default),
            Commands().SetRolesAsync(Actor(world.Admin), world.Manager, revision, new AdminRoleChange([RoleCodes.ProcurementOfficer]), default));
        Assert.Single(outcomes, outcome => outcome.Status == AdminCommandStatus.Success);
        Assert.Single(outcomes, outcome => outcome.Status is AdminCommandStatus.StaleRevision or AdminCommandStatus.AccountNotActive);
        var stored = await ReloadAsync(world.Manager);
        Assert.True(stored.Status == UserStatus.Suspended ^ Codes(stored).SequenceEqual([RoleCodes.ProcurementOfficer]));
    }

    [PostgresFact]
    public async Task A_failure_during_session_revocation_rolls_back_the_whole_change()
    {
        var world = await SeedAsync();
        var session = await SignInAsync(world.Manager);
        var revision = await UserRevisionAsync(world, world.Manager);
        await Assert.ThrowsAsync<AdminUnavailableException>(() => Commands(new FailSessionRevocation()).SetUserStatusAsync(Actor(world.Admin),
            world.Manager, revision, new AdminStatusChange("SUSPENDED"), default));
        Assert.Equal(UserStatus.Active, (await ReloadAsync(world.Manager)).Status);
        Assert.NotNull(await Sessions.ValidateAsync(session, SessionTransport.WebCookie, false, default));
    }

    [PostgresFact]
    public async Task Organizations_are_created_deduplicated_and_deactivated_without_losing_records()
    {
        var world = await SeedAsync();
        var created = await Commands().CreateOrganizationAsync(Actor(world.Admin), new AdminOrganizationCreate("  North Steel  ", "SUPPLIER"), default);
        Assert.Equal(AdminCommandStatus.Success, created.Status);
        Assert.Equal("North Steel", created.Value!.Name);
        await using (var db = fixture.CreateContext())
            Assert.Equal(OrganizationType.Supplier, (await db.Organizations.SingleAsync(org => org.Id == created.Value.OrganizationId)).Type);
        Assert.Equal(AdminCommandStatus.DuplicateOrganizationName, (await Commands().CreateOrganizationAsync(Actor(world.Admin),
            new AdminOrganizationCreate("north steel", "SUPPLIER"), default)).Status);
        Assert.Equal(AdminCommandStatus.Invalid, (await Commands().CreateOrganizationAsync(Actor(world.Admin),
            new AdminOrganizationCreate("Gov Org", "GOVERNMENT"), default)).Status);
        Assert.Equal(AdminCommandStatus.Invalid, (await Commands().CreateOrganizationAsync(Actor(world.Admin),
            new AdminOrganizationCreate(" ", "SUPPLIER"), default)).Status);

        var managerSession = await SignInAsync(world.Manager);
        var vendorSession = await SignInAsync(world.Vendor);
        var deactivated = await Commands().SetOrganizationStatusAsync(Actor(world.Admin), world.Builder,
            await OrganizationRevisionAsync(world, world.Builder), new AdminStatusChange("INACTIVE"), default);
        Assert.Equal(AdminCommandStatus.Success, deactivated.Status);
        Assert.Null(await Sessions.ValidateAsync(managerSession, SessionTransport.WebCookie, false, default));
        Assert.NotNull(await Sessions.ValidateAsync(vendorSession, SessionTransport.WebCookie, false, default)); // Other tenants are untouched.
        Assert.Null(await Sessions.CreateAsync((await Sessions.FindAccountAsync("manager@example.test", default))!,
            SHA256.HashData(RandomNumberGenerator.GetBytes(32)), SessionTransport.WebCookie, null, default));
        var manager = await ReloadAsync(world.Manager);
        Assert.Equal(UserStatus.Active, manager.Status); // No cascading account deactivation.
        Assert.Equal(new[] { RoleCodes.Manager }, Codes(manager));
        await using (var db = fixture.CreateContext())
            Assert.True(await db.Projects.AnyAsync(project => project.Id == world.Project));

        Assert.Equal(AdminCommandStatus.OrganizationInactive, (await Commands().SetRolesAsync(Actor(world.Admin), world.Manager,
            await UserRevisionAsync(world, world.Manager), new AdminRoleChange([RoleCodes.SiteEngineer]), default)).Status);
        Assert.Equal(AdminCommandStatus.StaleRevision, (await Commands().SetOrganizationStatusAsync(Actor(world.Admin), world.Builder,
            await OrganizationRevisionAsync(world, world.Supplier), new AdminStatusChange("ACTIVE"), default)).Status);
        var reactivated = await Commands().SetOrganizationStatusAsync(Actor(world.Admin), world.Builder, deactivated.Revision!,
            new AdminStatusChange("ACTIVE"), default);
        Assert.Equal(AdminCommandStatus.Success, reactivated.Status);
        Assert.Null(await Sessions.ValidateAsync(managerSession, SessionTransport.WebCookie, false, default));
        Assert.NotNull(await SignInAsync(world.Manager));
    }

    [PostgresFact]
    public async Task Projections_report_revisions_system_status_and_empty_filters()
    {
        var world = await SeedAsync();
        var lookup = await Queries.UserAsync(Actor(world.Admin), world.Manager, default);
        Assert.True(AdminRevision.IsWellFormed(lookup!.Revision, AdminRevision.UserPrefix));
        Assert.Equal(lookup.Revision, await UserRevisionAsync(world, world.Manager)); // Stable without changes.
        var system = await Queries.SystemAsync(Actor(world.Admin), default);
        Assert.Equal(18, system!.DatabaseMajorVersion);
        Assert.Equal(0, system.PendingMigrations);
        Assert.False(string.IsNullOrEmpty(system.SchemaVersion));
        Assert.Null(await Queries.SystemAsync(Actor(world.Manager), default));
        var none = await Queries.UsersAsync(Actor(world.Admin), new AdminUserQuery(1, 25, "no-such-person", null, false, null, null), default);
        Assert.Empty(none!.Data);
        Assert.Equal(0, none.Page.TotalPages);
        var suppliers = await Queries.OrganizationsAsync(Actor(world.Admin), new AdminOrganizationQuery(1, 25, null, "SUPPLIER", "ACTIVE"), default);
        Assert.Equal(world.Supplier, Assert.Single(suppliers!.Data).OrganizationId);
    }

    [PostgresFact]
    public async Task Real_sessions_enforce_platform_scope_and_a_committed_role_change_invalidates_the_previous_session()
    {
        var harness = new AuthenticationHarness(fixture);
        var administrator = await harness.SeedAsync("admin@example.test", platform: true);
        var target = await harness.SeedAsync("manager@example.test", roleCode: RoleCodes.Manager);
        var otherTenant = await harness.SeedAsync("engineer@example.test", roleCode: RoleCodes.SiteEngineer);
        using var api = new AuthenticationApiFactory(harness);
        using var admin = api.Client(cookies: false);
        using var manager = api.Client(cookies: false);
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await harness.LoginAsync("admin@example.test")).Secret);
        manager.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await harness.LoginAsync("manager@example.test")).Secret);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("/api/v1/me")).StatusCode);

        using var reviewed = await admin.GetAsync($"/api/v1/admin/users/{target.Id}");
        using var reviewedOther = await admin.GetAsync($"/api/v1/admin/users/{otherTenant.Id}");
        using var reviewedSelf = await admin.GetAsync($"/api/v1/admin/users/{administrator.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, await ReplaceRoles(manager, otherTenant.Id, reviewedOther.Headers.ETag!, RoleCodes.Manager));
        Assert.Equal(HttpStatusCode.Conflict, await ReplaceRoles(admin, administrator.Id, reviewedSelf.Headers.ETag!, RoleCodes.Manager));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await ReplaceRoles(admin, target.Id, reviewed.Headers.ETag!, RoleCodes.SystemAdministrator));
        Assert.Equal(HttpStatusCode.OK, await ReplaceRoles(admin, target.Id, reviewed.Headers.ETag!, RoleCodes.SiteEngineer));
        Assert.Equal(HttpStatusCode.Unauthorized, (await manager.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(new[] { RoleCodes.SiteEngineer }, Codes(await ReloadAsync(target.Id)));
    }

    [PostgresFact]
    public async Task User_detail_etag_rejects_a_write_after_the_organizations_status_changes()
    {
        var harness = new AuthenticationHarness(fixture);
        var platform = await harness.SeedAsync("admin@example.test", platform: true);
        var target = await harness.SeedAsync("manager@example.test", roleCode: RoleCodes.Manager);
        var actor = Actor(platform.Id);
        using var api = new AuthenticationApiFactory(harness);
        using var admin = api.Client(cookies: false);
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await harness.LoginAsync("admin@example.test")).Secret);
        var userPath = $"/api/v1/admin/users/{target.Id}";
        using var reviewed = await admin.GetAsync(userPath);
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
        var organization = (await Queries.OrganizationAsync(actor, target.OrganizationId!.Value, default))!;
        Assert.Equal(AdminCommandStatus.Success, (await Commands().SetOrganizationStatusAsync(actor, target.OrganizationId.Value,
            organization.Revision!, new("INACTIVE"), default)).Status);

        using var latest = await admin.GetAsync(userPath);
        Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
        Assert.NotEqual(reviewed.Headers.ETag, latest.Headers.ETag);
        Assert.Equal("INACTIVE", (await latest.Content.ReadFromJsonAsync<AdminUser>())!.Organization!.Status);
        var status = new { status = "SUSPENDED" };
        Assert.Equal(HttpStatusCode.PreconditionFailed, await PutWithRevision(admin, userPath + "/status", reviewed.Headers.ETag!, status));
        Assert.Equal(UserStatus.Active, (await ReloadAsync(target.Id)).Status);
        Assert.Equal(HttpStatusCode.OK, await PutWithRevision(admin, userPath + "/status", latest.Headers.ETag!, status));
    }

    [PostgresFact]
    public async Task Organization_detail_etag_rejects_a_write_after_member_roles_change()
    {
        var harness = new AuthenticationHarness(fixture);
        var platform = await harness.SeedAsync("admin@example.test", platform: true);
        var target = await harness.SeedAsync("manager@example.test", roleCode: RoleCodes.Manager);
        await harness.SeedAsync("engineer@example.test", roleCode: RoleCodes.SiteEngineer);
        var actor = Actor(platform.Id);
        using var api = new AuthenticationApiFactory(harness);
        using var admin = api.Client(cookies: false);
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await harness.LoginAsync("admin@example.test")).Secret);
        var organizationPath = $"/api/v1/admin/organizations/{target.OrganizationId}";
        using var reviewed = await admin.GetAsync(organizationPath);
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
        var before = (await reviewed.Content.ReadFromJsonAsync<AdminOrganizationDetail>())!;
        var user = (await Queries.UserAsync(actor, target.Id, default))!;
        Assert.Equal(AdminCommandStatus.Success, (await Commands().SetRolesAsync(actor, target.Id, user.Revision!,
            new([RoleCodes.SiteEngineer]), default)).Status);

        using var latest = await admin.GetAsync(organizationPath);
        Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
        var after = (await latest.Content.ReadFromJsonAsync<AdminOrganizationDetail>())!;
        Assert.Equal(before.Organization, after.Organization);
        Assert.Equal(new[] { RoleCodes.SiteEngineer }, Assert.Single(after.Members).Roles);
        Assert.Equal(1, after.RoleAssignments[RoleCodes.SiteEngineer]);
        Assert.NotEqual(reviewed.Headers.ETag, latest.Headers.ETag);
        var status = new { status = "INACTIVE" };
        var session = await SignInAsync(target.Id);
        Assert.Equal(HttpStatusCode.PreconditionFailed, await PutWithRevision(admin, organizationPath + "/status", reviewed.Headers.ETag!, status));
        Assert.NotNull(await Sessions.ValidateAsync(session, SessionTransport.WebCookie, false, default));
        Assert.Equal(HttpStatusCode.OK, await PutWithRevision(admin, organizationPath + "/status", latest.Headers.ETag!, status));
        Assert.Null(await Sessions.ValidateAsync(session, SessionTransport.WebCookie, false, default));
    }

    private static Task<HttpStatusCode> ReplaceRoles(HttpClient client, Guid userId, EntityTagHeaderValue revision, string role) =>
        PutWithRevision(client, $"/api/v1/admin/users/{userId}/roles", revision, new { roles = new[] { role } });

    private static async Task<HttpStatusCode> PutWithRevision(HttpClient client, string path, EntityTagHeaderValue revision, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.IfMatch.Add(revision);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private sealed class InterceptedFactory(PostgresFixture fixture, IInterceptor[] interceptors) : IDbContextFactory<BuildPro.Infrastructure.Persistence.BuildProDbContext>
    {
        public BuildPro.Infrastructure.Persistence.BuildProDbContext CreateDbContext() => fixture.CreateContext(interceptors);
    }

    private sealed class FailSessionRevocation : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            command.CommandText.Contains("UPDATE authentication_sessions", StringComparison.Ordinal)
                ? throw new TimeoutException("Simulated failure during session revocation.")
                : ValueTask.FromResult(result);
    }
}
