using System.Collections.Concurrent;
using System.Net;
using System.Text;
using BuildPro.Application.Admin;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace BuildPro.IntegrationTests.Admin;

// In-process HTTP tests for the Admin mutation contract: authorization, CSRF, If-Match, strict bodies, outcome mapping and
// audit redaction. The command layer is a recording fake; PostgreSQL behavior is covered by AdminCommandPostgresTests.
public sealed class AdminApiMutationTests(AdminApiFactory factory) : IClassFixture<AdminApiFactory>
{
    private static readonly string UserRoles = $"/api/v1/admin/users/{FakeAdminQueries.KnownUser}/roles";
    private static readonly string UserStatus = $"/api/v1/admin/users/{FakeAdminQueries.KnownUser}/status";
    private static readonly string OrganizationStatus = $"/api/v1/admin/organizations/{FakeAdminQueries.KnownOrganization}/status";
    private const string Organizations = "/api/v1/admin/organizations";

    private HttpClient Client(string? roles = RoleCodes.SystemAdministrator, Guid? organization = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        if (roles is not null) client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, roles);
        if (organization is Guid id) client.DefaultRequestHeaders.Add(TestAuthHandler.OrganizationHeader, id.ToString());
        return client;
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string? json, string? ifMatch = null, string contentType = "application/json")
    {
        var request = new HttpRequestMessage(method, path);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, contentType);
        if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        request.Headers.Add("Origin", "https://localhost");
        return request;
    }

    private static string Quoted(string revision) => $"\"{revision}\"";

    private static IEnumerable<HttpRequestMessage> ValidMutations() =>
    [
        Request(HttpMethod.Put, UserRoles, """{"roles":["MANAGER"]}""", Quoted(FakeAdminQueries.UserRevision)),
        Request(HttpMethod.Put, UserStatus, """{"status":"INACTIVE"}""", Quoted(FakeAdminQueries.UserRevision)),
        Request(HttpMethod.Post, Organizations, """{"name":"Synthetic Builders","type":"CONSTRUCTION_COMPANY"}"""),
        Request(HttpMethod.Put, OrganizationStatus, """{"status":"INACTIVE"}""", Quoted(FakeAdminQueries.OrganizationRevision)),
    ];

    [Fact]
    public async Task Unauthenticated_and_business_callers_never_reach_the_command_layer()
    {
        var before = factory.Commands.Calls;
        using (var anonymous = Client(null))
            foreach (var request in ValidMutations()) Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(request)).StatusCode);
        foreach (var roles in new[] { RoleCodes.Manager, RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer, RoleCodes.Supplier })
        {
            using var business = Client(roles, Guid.NewGuid());
            foreach (var request in ValidMutations()) Assert.Equal(HttpStatusCode.Forbidden, (await business.SendAsync(request)).StatusCode);
        }
        Assert.Equal(before, factory.Commands.Calls);
    }

    [Fact]
    public async Task Organization_bound_administrator_claims_are_rejected_by_the_command_layer()
    {
        using var client = Client(RoleCodes.SystemAdministrator, FakeAdminQueries.TenantOrganizationForRejectedAdmin);
        foreach (var request in ValidMutations()) Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Browser_cookie_sessions_require_the_csrf_token()
    {
        var before = factory.Commands.Calls;
        using var client = Client();
        var request = Request(HttpMethod.Put, UserStatus, """{"status":"INACTIVE"}""", Quoted(FakeAdminQueries.UserRevision));
        request.Headers.Add("Cookie", "__Host-buildpro-session=synthetic-cookie-value");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("AUTH_CSRF_INVALID", await response.Content.ReadAsStringAsync());
        Assert.Equal(before, factory.Commands.Calls);
    }

    [Fact]
    public async Task Revisions_are_required_and_must_match_the_resource_kind()
    {
        using var client = Client();
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await client.SendAsync(Request(HttpMethod.Put, UserStatus, """{"status":"INACTIVE"}"""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Request(HttpMethod.Put, UserStatus, """{"status":"INACTIVE"}""", "\"au-v1.short\""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Request(HttpMethod.Put, UserStatus, """{"status":"INACTIVE"}""",
            Quoted(FakeAdminQueries.OrganizationRevision)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Request(HttpMethod.Put, OrganizationStatus, """{"status":"INACTIVE"}""",
            Quoted(FakeAdminQueries.UserRevision)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Request(HttpMethod.Put, UserStatus + "?force=true", """{"status":"INACTIVE"}""",
            Quoted(FakeAdminQueries.UserRevision)))).StatusCode);
    }

    [Theory]
    [InlineData("""{"status":"INACTIVE","organizationId":"7d1c0000-0000-4000-8000-000000000999"}""", 400)]
    [InlineData("""{"status":"INACTIVE","status":"ACTIVE"}""", 400)]
    [InlineData("""{"Status":"INACTIVE"}""", 400)]
    [InlineData("""["INACTIVE"]""", 400)]
    [InlineData("""{"status":""", 400)]
    [InlineData("""{"status":1}""", 422)]
    public async Task Bodies_are_strict_and_reject_overposting(string json, int expected)
    {
        using var client = Client();
        var before = factory.Commands.Calls;
        var response = await client.SendAsync(Request(HttpMethod.Put, UserStatus, json, Quoted(FakeAdminQueries.UserRevision)));
        Assert.Equal(expected, (int)response.StatusCode);
        Assert.Equal(before, factory.Commands.Calls);
    }

    [Fact]
    public async Task Content_type_and_size_are_enforced()
    {
        using var client = Client();
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.SendAsync(Request(HttpMethod.Put, UserStatus, "status=INACTIVE",
            Quoted(FakeAdminQueries.UserRevision), "application/x-www-form-urlencoded"))).StatusCode);
        var large = "{\"name\":\"" + new string('a', 5000) + "\",\"type\":\"SUPPLIER\"}";
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.SendAsync(Request(HttpMethod.Post, Organizations, large))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.SendAsync(Request(HttpMethod.Put, UserRoles, """{"roles":"MANAGER"}""",
            Quoted(FakeAdminQueries.UserRevision)))).StatusCode);
    }

    [Fact]
    public async Task Successful_mutations_return_the_new_revision_and_pass_exact_inputs()
    {
        using var client = Client();
        var response = await client.SendAsync(Request(HttpMethod.Put, UserRoles, """{"roles":["SITE_ENGINEER","MANAGER"]}""", Quoted(FakeAdminQueries.UserRevision)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Quoted(FakeAdminCommands.NextUserRevision), response.Headers.ETag?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(FakeAdminQueries.UserRevision, factory.Commands.LastRevision);
        Assert.Equal(new[] { RoleCodes.SiteEngineer, RoleCodes.Manager }, factory.Commands.LastRoles);
        Assert.Null(factory.Commands.LastActor!.OrganizationId);

        response = await client.SendAsync(Request(HttpMethod.Post, Organizations, """{"name":"Synthetic Builders","type":"CONSTRUCTION_COMPANY"}"""));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/v1/admin/organizations/{FakeAdminCommands.CreatedOrganization}", response.Headers.Location?.ToString());
        Assert.Equal(new AdminOrganizationCreate("Synthetic Builders", "CONSTRUCTION_COMPANY"), factory.Commands.LastCreate);
    }

    [Theory]
    [InlineData(AdminCommandStatus.StaleRevision, 412, "ADMIN_VERSION_CONFLICT")]
    [InlineData(AdminCommandStatus.PlatformAccountProtected, 409, "ADMIN_PLATFORM_ACCOUNT_PROTECTED")]
    [InlineData(AdminCommandStatus.NoChange, 409, "ADMIN_NO_CHANGE")]
    [InlineData(AdminCommandStatus.AccountNotActive, 409, "ADMIN_ACCOUNT_NOT_ACTIVE")]
    [InlineData(AdminCommandStatus.RoleNotEligible, 422, "ADMIN_ROLE_NOT_ELIGIBLE")]
    [InlineData(AdminCommandStatus.OrganizationInactive, 409, "ADMIN_ORGANIZATION_INACTIVE")]
    [InlineData(AdminCommandStatus.NotFound, 404, "ADMIN_USER_NOT_FOUND")]
    [InlineData(AdminCommandStatus.Invalid, 422, "ADMIN_VALIDATION_FAILED")]
    [InlineData(AdminCommandStatus.SupplierOrdersInProgress, 409, "ADMIN_ORGANIZATION_HAS_UNFULFILLED_ORDERS")]
    [InlineData(AdminCommandStatus.RoleCatalogIncomplete, 409, "ADMIN_ROLE_CATALOG_INCOMPLETE")]
    public async Task Command_outcomes_map_to_sanitized_problems(AdminCommandStatus status, int expected, string code)
    {
        using var client = Client();
        factory.Commands.NextFailure = status;
        try
        {
            var response = await client.SendAsync(Request(HttpMethod.Put, UserStatus, """{"status":"SUSPENDED"}""", Quoted(FakeAdminQueries.UserRevision)));
            Assert.Equal(expected, (int)response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains(code, body);
            Assert.Null(response.Headers.ETag);
        }
        finally { factory.Commands.NextFailure = null; }
    }

    [Fact]
    public async Task Details_expose_revisions_and_system_status_is_sanitized()
    {
        using var client = Client();
        var detail = await client.GetAsync($"/api/v1/admin/users/{FakeAdminQueries.KnownUser}");
        Assert.Equal(Quoted(FakeAdminQueries.UserRevision), detail.Headers.ETag?.ToString());
        var organization = await client.GetAsync($"/api/v1/admin/organizations/{FakeAdminQueries.KnownOrganization}");
        Assert.Equal(Quoted(FakeAdminQueries.OrganizationRevision), organization.Headers.ETag?.ToString());

        var system = await client.GetAsync("/api/v1/admin/system");
        Assert.Equal(HttpStatusCode.OK, system.StatusCode);
        var text = await system.Content.ReadAsStringAsync();
        Assert.Contains("\"databaseStatus\":\"AVAILABLE\"", text);
        Assert.Contains("\"auditTrail\":\"RECENT_EVENTS\"", text);
        foreach (var forbidden in new[] { "password", "host=", "connection", "secret", "token", "cpu", "memory", "uptime" })
            Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase);
        using var manager = Client(RoleCodes.Manager, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/admin/system")).StatusCode);
    }

    [Fact]
    public async Task Settings_and_recent_events_require_platform_scope_and_only_expose_allowlisted_metadata()
    {
        const string settings = "/api/v1/admin/settings";
        const string events = "/api/v1/admin/system/events";
        using var anonymous = Client(null);
        using var manager = Client(RoleCodes.Manager, Guid.NewGuid());
        using var tenantAdmin = Client(RoleCodes.SystemAdministrator, Guid.NewGuid());
        foreach (var path in new[] { settings, events })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await tenantAdmin.GetAsync(path)).StatusCode);
        }

        using var client = Client();
        var policy = await client.GetAsync(settings);
        Assert.Equal(HttpStatusCode.OK, policy.StatusCode);
        Assert.True(policy.Headers.CacheControl?.NoStore);
        using var policyBody = System.Text.Json.JsonDocument.Parse(await policy.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "absoluteLifetimeSeconds", "idleTimeoutSeconds" },
            policyBody.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());

        using var command = Request(HttpMethod.Put, UserStatus, """{"status":"INACTIVE"}""", Quoted(FakeAdminQueries.UserRevision));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(command)).StatusCode);
        var response = await client.GetAsync(events);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var latest = body.RootElement[0];
        Assert.Equal("UserStatus", latest.GetProperty("operation").GetString());
        Assert.Equal("Committed", latest.GetProperty("outcome").GetString());
        Assert.Equal(new[] { "operation", "outcome", "timestamp" }, latest.EnumerateObject().Select(property => property.Name).Order().ToArray());
    }

    [Fact]
    public async Task Audit_events_hold_identifiers_and_outcomes_only()
    {
        using var client = Client();
        var response = await client.SendAsync(Request(HttpMethod.Post, Organizations, """{"name":"Confidential Tenant Name","type":"SUPPLIER"}"""));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var audit = factory.Logs.Messages.Where(message => message.Contains("Admin audit", StringComparison.Ordinal)).ToList();
        Assert.Contains(audit, message => message.Contains("OrganizationCreated", StringComparison.Ordinal)
            && message.Contains(FakeAdminCommands.CreatedOrganization.ToString(), StringComparison.Ordinal));
        Assert.All(audit, message =>
        {
            Assert.DoesNotContain("Confidential Tenant Name", message, StringComparison.Ordinal);
            Assert.DoesNotContain("@", message, StringComparison.Ordinal);
            Assert.DoesNotContain("password", message, StringComparison.OrdinalIgnoreCase);
        });
    }
}

public sealed class FakeAdminCommands : IAdminCommands
{
    public static readonly Guid CreatedOrganization = Guid.Parse("7d1c0000-0000-4000-8000-000000000401");
    private int _calls;
    public int Calls => _calls;
    public AdminActor? LastActor { get; private set; }
    public string? LastRevision { get; private set; }
    public IReadOnlyList<string>? LastRoles { get; private set; }
    public AdminOrganizationCreate? LastCreate { get; private set; }
    public AdminCommandStatus? NextFailure { get; set; }

    private static readonly AdminUser User = new(FakeAdminQueries.KnownUser, "Synthetic Person", "person@example.test",
        new AdminOrganizationReference(FakeAdminQueries.KnownOrganization, "Synthetic Tenant", "CONSTRUCTION_COMPANY", "ACTIVE"),
        [RoleCodes.Manager, RoleCodes.SiteEngineer], "ACTIVE", DateTime.UnixEpoch);

    public static readonly string NextUserRevision = AdminRevision.ForUser(User, 8);

    private AdminCommandResult<T> Answer<T>(AdminActor actor, string? revision, T value, string nextRevision) where T : class
    {
        Interlocked.Increment(ref _calls);
        LastActor = actor; LastRevision = revision;
        if (actor.OrganizationId is not null) return AdminCommandResult<T>.Fail(AdminCommandStatus.Forbidden);
        if (NextFailure is { } failure) return AdminCommandResult<T>.Fail(failure, failure == AdminCommandStatus.Invalid ? "status" : null);
        return new(AdminCommandStatus.Success, value, nextRevision);
    }

    public Task<AdminCommandResult<AdminUser>> SetRolesAsync(AdminActor actor, Guid userId, string expectedRevision, AdminRoleChange change, CancellationToken ct)
    {
        LastRoles = change.Roles;
        return Task.FromResult(Answer(actor, expectedRevision, User, NextUserRevision));
    }

    public Task<AdminCommandResult<AdminUser>> SetUserStatusAsync(AdminActor actor, Guid userId, string expectedRevision, AdminStatusChange change, CancellationToken ct) =>
        Task.FromResult(Answer(actor, expectedRevision, User with { Status = change.Status }, AdminRevision.ForUser(User with { Status = change.Status }, 8)));

    public Task<AdminCommandResult<AdminOrganization>> CreateOrganizationAsync(AdminActor actor, AdminOrganizationCreate input, CancellationToken ct)
    {
        LastCreate = input;
        var organization = new AdminOrganization(CreatedOrganization, input.Name, input.Type, "ACTIVE", DateTime.UnixEpoch, 0, 0);
        return Task.FromResult(Answer(actor, null, organization, OrganizationSummaryRevision(organization)));
    }

    public Task<AdminCommandResult<AdminOrganization>> SetOrganizationStatusAsync(AdminActor actor, Guid organizationId, string expectedRevision,
        AdminStatusChange change, CancellationToken ct)
    {
        var organization = new AdminOrganization(organizationId, "Synthetic Tenant", "CONSTRUCTION_COMPANY", change.Status, DateTime.UnixEpoch, 1, 1);
        return Task.FromResult(Answer(actor, expectedRevision, organization, OrganizationSummaryRevision(organization)));
    }

    private static string OrganizationSummaryRevision(AdminOrganization organization) => AdminRevision.ForOrganizationSummary(
        AdminRevision.ForOrganizationDetail(new(organization, [], new Dictionary<string, long>()), 1));
}

/// <summary>Captures rendered log messages so tests can prove audit events are redacted.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();
    public IReadOnlyCollection<string> Messages => _messages.ToArray();
    public ILogger CreateLogger(string categoryName) => new Capture(_messages);
    public void Dispose() { }

    private sealed class Capture(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue(formatter(state, exception));
    }
}
