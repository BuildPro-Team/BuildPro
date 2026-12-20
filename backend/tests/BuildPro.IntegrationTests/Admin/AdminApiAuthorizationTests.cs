using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using BuildPro.Application.Admin;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildPro.IntegrationTests.Admin;

// In-process API tests for the Admin authorization boundary and request validation. Authentication is replaced by a
// synthetic test scheme and the data layer by a recording fake, so no database or pilot record is involved.
public sealed class AdminApiAuthorizationTests(AdminApiFactory factory) : IClassFixture<AdminApiFactory>
{
    private static readonly string[] Endpoints = ["/api/v1/admin/dashboard", "/api/v1/admin/users", $"/api/v1/admin/users/{FakeAdminQueries.KnownUser}",
        "/api/v1/admin/organizations", $"/api/v1/admin/organizations/{FakeAdminQueries.KnownOrganization}"];

    private HttpClient Client(string? roles = null, Guid? organization = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        if (roles is not null) client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, roles);
        if (organization is Guid id) client.DefaultRequestHeaders.Add(TestAuthHandler.OrganizationHeader, id.ToString());
        return client;
    }

    [Fact]
    public async Task Unauthenticated_requests_are_rejected_for_every_admin_endpoint()
    {
        using var client = Client();
        foreach (var path in Endpoints) Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData(RoleCodes.Manager)]
    [InlineData(RoleCodes.SiteEngineer)]
    [InlineData(RoleCodes.ProcurementOfficer)]
    [InlineData(RoleCodes.Supplier)]
    [InlineData(RoleCodes.Manager + "," + RoleCodes.ProcurementOfficer + "," + RoleCodes.SiteEngineer)]
    public async Task Business_roles_are_forbidden_and_never_reach_the_data_layer(string roles)
    {
        var before = factory.Queries.Calls;
        using var client = Client(roles, Guid.NewGuid());
        foreach (var path in Endpoints) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(before, factory.Queries.Calls);
    }

    [Fact]
    public async Task Administrators_read_the_dashboard_with_no_store_and_an_organization_less_actor()
    {
        using var client = Client(RoleCodes.SystemAdministrator);
        var response = await client.GetAsync("/api/v1/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"activeAdministrators\":1", body);
        Assert.Null(factory.Queries.LastActor!.OrganizationId);
    }

    [Fact]
    public async Task An_administrator_claim_rejected_by_the_store_is_forbidden()
    {
        using var client = Client(RoleCodes.SystemAdministrator, FakeAdminQueries.TenantOrganizationForRejectedAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/admin/users?pageSize=101")]
    [InlineData("/api/v1/admin/users?page=0")]
    [InlineData("/api/v1/admin/users?role=OWNER")]
    [InlineData("/api/v1/admin/users?status=DELETED")]
    [InlineData("/api/v1/admin/users?organizationId=not-a-guid")]
    [InlineData("/api/v1/admin/users?unknown=1")]
    [InlineData("/api/v1/admin/users?page=1&page=2")]
    [InlineData("/api/v1/admin/organizations?type=GOVERNMENT")]
    [InlineData("/api/v1/admin/organizations?status=SUSPENDED")]
    [InlineData("/api/v1/admin/dashboard?verbose=true")]
    public async Task Invalid_queries_are_rejected(string path)
    {
        using var client = Client(RoleCodes.SystemAdministrator);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Filters_reach_the_query_layer_exactly()
    {
        using var client = Client(RoleCodes.SystemAdministrator);
        var response = await client.GetAsync("/api/v1/admin/users?page=2&pageSize=10&search=%20lina%20&organizationId=PLATFORM&role=SYSTEM_ADMINISTRATOR&status=ACTIVE");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new AdminUserQuery(2, 10, "lina", null, true, RoleCodes.SystemAdministrator, "ACTIVE"), factory.Queries.LastUserQuery);
        response = await client.GetAsync("/api/v1/admin/organizations?type=SUPPLIER&status=INACTIVE");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new AdminOrganizationQuery(1, 25, null, "SUPPLIER", "INACTIVE"), factory.Queries.LastOrganizationQuery);
    }

    [Fact]
    public async Task Unknown_and_malformed_identifiers_are_not_found_and_details_exclude_secrets()
    {
        using var client = Client(RoleCodes.SystemAdministrator);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/admin/users/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/admin/users/not-a-guid")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/admin/organizations/{Guid.NewGuid()}")).StatusCode);
        var detail = await (await client.GetAsync($"/api/v1/admin/users/{FakeAdminQueries.KnownUser}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("password", detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("session", detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", detail, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task Read_resource_routes_reject_unsupported_methods_and_empty_mutation_bodies(string method)
    {
        using var client = Client(RoleCodes.SystemAdministrator);
        foreach (var path in Endpoints)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json") };
            request.Headers.Add("Origin", "https://localhost");
            var status = (int)(await client.SendAsync(request)).StatusCode;
            Assert.True(status >= 400, $"{method} {path} returned {status}");
        }
    }
}

public sealed class AdminApiFactory : WebApplicationFactory<Program>
{
    public FakeAdminQueries Queries { get; } = new();
    public FakeAdminCommands Commands { get; } = new();
    public CapturingLoggerProvider Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminQueries>(Queries);
            services.AddSingleton<IAdminCommands>(Commands);
            services.AddSingleton<ILoggerProvider>(Logs);
            services.AddAuthentication(options =>
            {
                options.DefaultScheme = TestAuthHandler.SchemeName;
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultForbidScheme = TestAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }
}

public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AdminTest";
    public const string RolesHeader = "X-Test-Roles";
    public const string OrganizationHeader = "X-Test-Organization";
    public static readonly Guid UserId = Guid.Parse("7d1c0000-0000-4000-8000-000000000001");

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(RolesHeader, out var roles)) return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, UserId.ToString()) };
        if (Request.Headers.TryGetValue(OrganizationHeader, out var organization)) claims.Add(new Claim("organization_id", organization.ToString()));
        claims.AddRange(roles.ToString().Split(',').Select(role => new Claim(ClaimTypes.Role, role)));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName)));
    }
}

public sealed class FakeAdminQueries : IAdminQueries
{
    public Task<bool> IsAdministratorAsync(AdminActor actor, CancellationToken ct) => Task.FromResult(Accept(actor));
    public static readonly Guid KnownUser = Guid.Parse("7d1c0000-0000-4000-8000-000000000101");
    public static readonly Guid KnownOrganization = Guid.Parse("7d1c0000-0000-4000-8000-000000000201");
    public static readonly Guid TenantOrganizationForRejectedAdmin = Guid.Parse("7d1c0000-0000-4000-8000-000000000301");
    private int _calls;
    public int Calls => _calls;
    public AdminActor? LastActor { get; private set; }
    public AdminUserQuery? LastUserQuery { get; private set; }
    public AdminOrganizationQuery? LastOrganizationQuery { get; private set; }

    // Mirrors the real store: only an organization-less actor is accepted.
    private bool Accept(AdminActor actor) { Interlocked.Increment(ref _calls); LastActor = actor; return actor.OrganizationId is null; }
    private static readonly AdminOrganization Organization = new(KnownOrganization, "Synthetic Tenant", "CONSTRUCTION_COMPANY", "ACTIVE", DateTime.UnixEpoch, 1, 1);
    private static readonly AdminUser User = new(KnownUser, "Synthetic Person", "person@example.test",
        new AdminOrganizationReference(KnownOrganization, "Synthetic Tenant", "CONSTRUCTION_COMPANY", "ACTIVE"), [RoleCodes.Manager], "ACTIVE", DateTime.UnixEpoch);

    public Task<AdminDashboard?> DashboardAsync(AdminActor actor, CancellationToken ct) => Task.FromResult(Accept(actor)
        ? new AdminDashboard(1, new Dictionary<string, long> { ["ACTIVE"] = 1, ["INACTIVE"] = 0, ["SUSPENDED"] = 0 }, 1,
            new Dictionary<string, long> { ["ACTIVE"] = 1, ["INACTIVE"] = 0 }, new Dictionary<string, long> { ["CONSTRUCTION_COMPANY"] = 1, ["SUPPLIER"] = 0 },
            new Dictionary<string, long> { [RoleCodes.Manager] = 1 }, 1) : null);

    public Task<AdminUserPage?> UsersAsync(AdminActor actor, AdminUserQuery query, CancellationToken ct)
    { LastUserQuery = query; return Task.FromResult(Accept(actor) ? new AdminUserPage([User], new AdminPageInfo(query.Page, query.PageSize, 1, 1)) : null); }

    public Task<AdminLookup<AdminUser>?> UserAsync(AdminActor actor, Guid userId, CancellationToken ct) =>
        Task.FromResult(Accept(actor) ? new AdminLookup<AdminUser>(userId == KnownUser ? User : null, userId == KnownUser ? UserRevision : null) : null);

    public static readonly string UserRevision = AdminRevision.ForUser(KnownUser, 7, KnownOrganization, "ACTIVE", [RoleCodes.Manager]);
    public static readonly string OrganizationRevision = AdminRevision.ForOrganization(KnownOrganization, 7, "Synthetic Tenant", "CONSTRUCTION_COMPANY", "ACTIVE");

    public Task<AdminSystemStatus?> SystemAsync(AdminActor actor, CancellationToken ct) =>
        Task.FromResult(Accept(actor) ? new AdminSystemStatus("AVAILABLE", 18, "20261128201659_AddTaskManagement", 0, DateTime.UnixEpoch) : null);

    public Task<AdminOrganizationPage?> OrganizationsAsync(AdminActor actor, AdminOrganizationQuery query, CancellationToken ct)
    { LastOrganizationQuery = query; return Task.FromResult(Accept(actor) ? new AdminOrganizationPage([Organization], new AdminPageInfo(query.Page, query.PageSize, 1, 1)) : null); }

    public Task<AdminLookup<AdminOrganizationDetail>?> OrganizationAsync(AdminActor actor, Guid organizationId, CancellationToken ct) =>
        Task.FromResult(Accept(actor) ? new AdminLookup<AdminOrganizationDetail>(organizationId == KnownOrganization
            ? new AdminOrganizationDetail(Organization, [new AdminMember(KnownUser, "Synthetic Person", "person@example.test", [RoleCodes.Manager], "ACTIVE")],
                new Dictionary<string, long> { [RoleCodes.Manager] = 1 }) : null, organizationId == KnownOrganization ? OrganizationRevision : null) : null);
}
