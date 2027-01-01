using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Api.Authentication;
using BuildPro.Api.Controllers;
using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace BuildPro.IntegrationTests.Authentication;

[Collection("PostgreSQL")]
public sealed class AuthenticationApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Mobile_login_me_logout_and_replay_have_exact_transport_and_no_store_behavior()
    {
        var h = new AuthenticationHarness(fixture); var user = await SeedDualRoleAsync(h);
        using var factory = new AuthenticationApiFactory(h);
        using var client = factory.Client();
        var login = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials());
        Assert.Equal(HttpStatusCode.OK, login.StatusCode); Assert.True(login.Headers.CacheControl?.NoStore);
        Assert.False(login.Headers.Contains("Set-Cookie"));
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        var secret = body.GetProperty("sessionToken").GetString()!;
        Assert.True(body.GetProperty("tokenType").GetString() == "Bearer" && SessionSecret.TryDigest(secret, out _));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        var me = await client.GetAsync("/api/v1/me?organizationId=" + Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var current = await me.Content.ReadFromJsonAsync<CurrentSession>();
        Assert.Equal(user.Id, current!.User.Id); Assert.Equal(user.OrganizationId, current.User.OrganizationId);
        Assert.True(current.User.Roles.SequenceEqual([RoleCodes.Manager, RoleCodes.ProcurementOfficer]));
        Assert.False((await me.Content.ReadAsStringAsync()).Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
    }

    [PostgresFact]
    public async Task Web_cookie_is_http_only_and_csrf_is_required_before_and_after_identity_binding_changes()
    {
        var h = new AuthenticationHarness(fixture); var user = await SeedDualRoleAsync(h);
        using var factory = new AuthenticationApiFactory(h);
        using var client = factory.Client();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/login", Credentials())).StatusCode);
        await CsrfAsync(client);
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", Credentials());
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var current = await login.Content.ReadFromJsonAsync<CurrentSession>();
        Assert.Equal(user.OrganizationId, current!.User.OrganizationId);
        Assert.True(current.User.Roles.SequenceEqual([RoleCodes.Manager, RoleCodes.ProcurementOfficer]));
        var cookie = login.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith(AuthenticationHttp.Cookie + "="));
        Assert.True(cookie.Contains("secure", StringComparison.OrdinalIgnoreCase) && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase)
            && cookie.Contains("samesite=lax", StringComparison.OrdinalIgnoreCase) && cookie.Contains("path=/", StringComparison.OrdinalIgnoreCase));
        Assert.False(cookie.Contains("domain=", StringComparison.OrdinalIgnoreCase) || cookie.Contains("max-age=", StringComparison.OrdinalIgnoreCase)
            || cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.False((await login.Content.ReadAsStringAsync()).Contains("sessionToken", StringComparison.OrdinalIgnoreCase));
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
    }

    [PostgresTheory]
    [InlineData(UserStatus.Inactive, OrganizationStatus.Active)]
    [InlineData(UserStatus.Suspended, OrganizationStatus.Active)]
    [InlineData(UserStatus.Active, OrganizationStatus.Inactive)]
    public async Task Ineligible_accounts_and_invalid_credentials_have_generic_identical_failures(UserStatus status, OrganizationStatus organization)
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(status: status, organizationStatus: organization);
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        foreach (var credentials in new[] { Credentials(), Credentials("unknown@example.test"), Credentials(password: "wrong-fixture-input") })
        {
            var response = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", credentials);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(body.GetProperty("code").GetString() == "AUTH_INVALID_CREDENTIALS");
            var disclosedIdentity = (await response.Content.ReadAsStringAsync()).Contains("example.test");
            Assert.False(disclosedIdentity);
        }
        await using var db = fixture.CreateContext(); Assert.False(await db.AuthenticationSessions.AnyAsync());
    }

    [PostgresFact]
    public async Task Native_login_cannot_exchange_cookie_and_mixed_or_wrong_carriers_are_rejected()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        var web = await h.LoginAsync(transport: SessionTransport.WebCookie);
        var mobile = await h.LoginAsync();
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client(false);
        client.DefaultRequestHeaders.Add("Cookie", AuthenticationHttp.Cookie + "=" + web.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials())).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mobile.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me")).StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", web.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me")).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Add("Cookie", AuthenticationHttp.Cookie + "=" + mobile.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me")).StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", AuthenticationHttp.Cookie + "=" + web.Secret + "; " + AuthenticationHttp.Cookie + "=" + web.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me")).StatusCode);
    }

    [PostgresFact]
    public async Task Strict_json_bounds_origins_and_query_credentials_are_enforced()
    {
        var h = new AuthenticationHarness(fixture);
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        foreach (var payload in new[] { "{", "[]", "{}", "{\"email\":\"a\",\"email\":\"b\",\"password\":\"p\"}",
            "{\"email\":\"a\",\"password\":\"p\",\"organizationId\":\"spoof\"}" })
        {
            var response = await client.PostAsync("/api/v1/auth/mobile/login", new StringContent(payload, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.PostAsync("/api/v1/auth/mobile/login", new StringContent("input"))).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PostAsync("/api/v1/auth/mobile/login", new StringContent(new string('a', 16_385), Encoding.UTF8, "application/json"))).StatusCode);
        client.DefaultRequestHeaders.Add("Origin", "https://untrusted.example");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials())).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me?sessionToken=not-a-credential")).StatusCode);
    }

    [PostgresFact]
    public async Task Rate_limits_are_shared_across_both_routes_and_do_not_trust_forwarded_ip_headers()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        await CsrfAsync(client);
        for (var i = 0; i < 5; i++)
        {
            client.DefaultRequestHeaders.Remove("X-Forwarded-For"); client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2." + i);
            var response = await client.PostAsJsonAsync(i % 2 == 0 ? "/api/v1/auth/mobile/login" : "/api/v1/auth/login", Credentials(password: "invalid-fixture-input"));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        var limited = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials());
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
    }

    [PostgresFact]
    public async Task Account_and_organization_deactivation_are_seen_on_next_http_validation()
    {
        var h = new AuthenticationHarness(fixture); var user = await h.SeedAsync();
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        var login = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials());
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("sessionToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me")).StatusCode);
        await using (var db = fixture.CreateContext())
        {
            (await db.Organizations.SingleAsync(x => x.Id == user.OrganizationId)).ChangeStatus(OrganizationStatus.Inactive);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
    }

    [PostgresFact]
    public async Task Unconfigured_store_returns_sanitized_503_and_health_remains_public()
    {
        var h = new AuthenticationHarness(fixture);
        using var factory = new AuthenticationApiFactory(h, unavailable: true); using var client = factory.Client();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/health")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", SessionSecret.Generate());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/health")).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        var response = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("code").GetString() == "AUTH_UNAVAILABLE");
        var disclosedConnection = (await response.Content.ReadAsStringAsync()).Contains("Host=");
        Assert.False(disclosedConnection);
    }

    [PostgresFact]
    public async Task Production_rejects_insecure_authentication_before_https_redirection()
    {
        var h = new AuthenticationHarness(fixture);
        using var factory = new AuthenticationApiFactory(h, environment: "Production");
        using var client = factory.Client(); client.BaseAddress = new Uri("http://localhost");
        var response = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/auth/csrf")).StatusCode);
    }

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Session_read_and_required_activity_write_errors_fail_closed_without_revoking_credentials(bool writeFailure)
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync(); var issued = await h.LoginAsync();
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", issued.Secret);
        h.Clock.Advance(TimeSpan.FromMinutes(2));
        h.Factory.Writes.FailActivityWrites = writeFailure; h.Factory.Writes.FailSessionReads = !writeFailure;
        var response = await client.GetAsync(writeFailure ? "/api/v1/auth-test/activity" : "/api/v1/me");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("code").GetString() == "AUTH_UNAVAILABLE");
        h.Factory.Writes.FailActivityWrites = false; h.Factory.Writes.FailSessionReads = false;
        Assert.NotNull(await h.Store.ValidateAsync(AuthenticationHarness.Digest(issued), SessionTransport.MobileBearer, false, default));
    }

    [PostgresFact]
    public async Task Cookie_names_cannot_alias_host_prefix_protection_through_case_or_duplicates()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        var issued = await h.LoginAsync(transport: SessionTransport.WebCookie);
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client(cookies: false);
        foreach (var cookie in new[]
        {
            "__host-buildpro-session=" + issued.Secret,
            AuthenticationHttp.Cookie + "=" + issued.Secret + "; __host-buildpro-session=" + issued.Secret,
            "__host-buildpro-antiforgery=invalid"
        })
        {
            client.DefaultRequestHeaders.Remove("Cookie"); client.DefaultRequestHeaders.Add("Cookie", cookie);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me")).StatusCode);
        }
    }

    [PostgresFact]
    public async Task Platform_and_supplier_sessions_do_not_receive_buyer_role_or_project_grants()
    {
        var h = new AuthenticationHarness(fixture);
        await h.SeedAsync("platform@example.test", platform: true); await h.SeedAsync("supplier@example.test", RoleCodes.Supplier);
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        foreach (var email in new[] { "platform@example.test", "supplier@example.test" })
        {
            var issued = await h.LoginAsync(email);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", issued.Secret);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/auth-test/buyer")).StatusCode);
            var response = await client.GetFromJsonAsync<CurrentSession>("/api/v1/me");
            Assert.NotNull(response);
            if (email.StartsWith("platform")) Assert.Null(response.User.OrganizationId);
            Assert.False(response.User.Roles.Contains(RoleCodes.ProcurementOfficer));
        }
    }

    [PostgresFact]
    public async Task Csrf_applies_to_every_unsafe_cookie_request_including_lenient_cookie_syntax()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login", Credentials())).StatusCode);
        // The pre-login anonymous token cannot authorize an authenticated action.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/auth-test/change", null)).StatusCode);
        await CsrfAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth-test/change", null)).StatusCode);
        var cookie = await h.LoginAsync(transport: SessionTransport.WebCookie);
        using var raw = factory.Client(false);
        raw.DefaultRequestHeaders.Add("Cookie", AuthenticationHttp.Cookie + " =" + cookie.Secret);
        Assert.Equal(HttpStatusCode.BadRequest, (await raw.PostAsync("/api/v1/auth-test/change", null)).StatusCode);
        raw.DefaultRequestHeaders.Remove("Cookie");
        var mobile = await h.LoginAsync();
        raw.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mobile.Secret);
        Assert.Equal(HttpStatusCode.NoContent, (await raw.PostAsync("/api/v1/auth-test/change", null)).StatusCode);
    }

    [PostgresFact]
    public async Task Public_openapi_describes_five_auth_endpoints_and_bounded_credentials_in_development_only()
    {
        var h = new AuthenticationHarness(fixture);
        using var factory = new AuthenticationApiFactory(h, environment: "Development"); using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths");
        foreach (var path in new[] { "/api/v1/auth/csrf", "/api/v1/auth/login", "/api/v1/auth/mobile/login", "/api/v1/auth/logout", "/api/v1/me" })
            Assert.True(paths.TryGetProperty(path, out _));
        Assert.True(paths.GetProperty("/api/v1/auth/mobile/login").GetProperty("post").GetProperty("responses").TryGetProperty("503", out _));
        using var otherFactory = new AuthenticationApiFactory(h); using var other = otherFactory.Client();
        Assert.NotEqual(HttpStatusCode.OK, (await other.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/v1/health/database")).StatusCode);
    }

    [PostgresFact]
    public async Task Passwords_session_secrets_and_query_credentials_do_not_appear_in_application_logs()
    {
        var h = new AuthenticationHarness(fixture); await h.SeedAsync();
        using var factory = new AuthenticationApiFactory(h); using var client = factory.Client();
        var login = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", Credentials());
        var response = await login.Content.ReadFromJsonAsync<JsonElement>();
        var secret = response.GetProperty("sessionToken").GetString()!;
        factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AuthenticationVerification")
            .LogInformation("Safe authentication verification marker");
        var markerCaptured = factory.Logs.Messages.Any(x => x.Contains("Safe authentication verification marker", StringComparison.Ordinal));
        Assert.True(markerCaptured);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/me?sessionToken=" + secret)).StatusCode);
        var leakedPassword = factory.Logs.Messages.Any(x => x.Contains(AuthenticationHarness.Password, StringComparison.Ordinal));
        var leakedSecret = factory.Logs.Messages.Any(x => x.Contains(secret, StringComparison.Ordinal));
        Assert.False(leakedPassword); Assert.False(leakedSecret);
    }

    private async Task<User> SeedDualRoleAsync(AuthenticationHarness harness)
    {
        var user = await harness.SeedAsync();
        await using var db = fixture.CreateContext();
        var stored = await db.Users.Include(x => x.Roles).SingleAsync(x => x.Id == user.Id);
        stored.AssignRole(Role.Create(RoleCodes.Manager, "Manager fixture"), TimeProvider.System);
        await db.SaveChangesAsync();
        return user;
    }

    private static object Credentials(string email = "auth@example.test", string password = AuthenticationHarness.Password) => new { email, password };
    private static async Task CsrfAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", response.GetProperty("requestToken").GetString());
    }
}

public sealed class AuthenticationApiFactory(AuthenticationHarness harness, bool unavailable = false, string environment = "Testing")
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextFactory<BuildProDbContext>>();
            services.AddSingleton<IDbContextFactory<BuildProDbContext>>(harness.Factory);
            services.RemoveAll<IAuthenticationStore>();
            if (unavailable) services.AddScoped<IAuthenticationStore, UnavailableAuthenticationStore>();
            else services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();
            services.RemoveAll<ISessionClock>(); services.AddSingleton<ISessionClock>(harness.Clock);
            services.RemoveAll<SessionPolicy>(); services.AddSingleton(harness.Policy);
            services.AddControllers().AddApplicationPart(typeof(AuthenticationProbeController).Assembly);
            services.AddLogging(logging => { logging.ClearProviders(); logging.AddProvider(Logs); });
        });
    }

    public CapturedAuthenticationLogs Logs { get; } = new();

    public HttpClient Client(bool cookies = true) => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), HandleCookies = cookies, AllowAutoRedirect = false
    });
}

public sealed class AuthenticationBoundaryApiTests
{
    private const string WebLogin = "/api/v1/auth/login";
    private const string MobileLogin = "/api/v1/auth/mobile/login";
    private const string Email = "boundary@example.test";
    private const string Marker = "fixture-body-marker";
    private static readonly object Credentials = new { email = Email, password = AuthenticationHarness.Password };

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"password":"fixture-body-marker"}""")]
    [InlineData("""{"email":"fixture-body-marker"}""")]
    [InlineData("""{"email":" ","password":"fixture-body-marker"}""")]
    [InlineData("""{"email":"fixture-body-marker","password":""}""")]
    [InlineData("""{"email":null,"password":"fixture-body-marker"}""")]
    [InlineData("""{"email":"fixture-body-marker","password":123}""")]
    [InlineData("""{"email":"a","email":"b","password":"fixture-body-marker"}""")]
    [InlineData("""{"email":"a","password":"fixture-body-marker","role":"Manager"}""")]
    [InlineData("""{"email":"fixture-body-marker\u0000@example.test","password":"p"}""")]
    [InlineData("""{"email":"fixture-body-marker","password":"\uD800"}""")]
    [InlineData("""{"emailÿ":"a","password":"fixture-body-marker"}""")]
    [InlineData("""{"email":"a","password":"fixture-body-markerÿ"}""")]
    public async Task Invalid_login_returns_a_sanitized_problem_without_store_access(string payload)
    {
        using var factory = new BoundaryFactory();
        using var client = factory.Client();
        await AddCsrfAsync(client);
        foreach (var route in new[] { WebLogin, MobileLogin })
        {
            // Latin-1 lets these fixtures send a raw invalid UTF-8 byte alongside ASCII JSON.
            using var body = new ByteArrayContent(Encoding.Latin1.GetBytes(payload));
            body.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await client.PostAsync(route, body);
            var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "AUTH_INVALID_REQUEST");
            Assert.False(problem.GetRawText().Contains(Marker, StringComparison.Ordinal));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
        Assert.Equal(0, factory.Store.Calls);
        var leakedRequestContent = factory.Logs.Messages.Any(x => x.Contains(Marker, StringComparison.Ordinal));
        Assert.False(leakedRequestContent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Valid_login_preserves_transport_and_invalid_credentials_stay_generic(bool web)
    {
        using var factory = new BoundaryFactory();
        using var client = factory.Client();
        var route = web ? WebLogin : MobileLogin;
        if (web)
        {
            using var noCsrf = await client.PostAsJsonAsync(route, Credentials);
            await AssertProblemAsync(noCsrf, HttpStatusCode.BadRequest, "AUTH_CSRF_INVALID");
            Assert.Equal(0, factory.Store.Calls);
            await AddCsrfAsync(client);
        }

        using var wrong = await client.PostAsJsonAsync(route, new { email = Email, password = Marker });
        await AssertProblemAsync(wrong, HttpStatusCode.Unauthorized, "AUTH_INVALID_CREDENTIALS");
        using var login = await client.PostAsJsonAsync(route, Credentials);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True(login.Headers.CacheControl?.NoStore);
        Assert.Equal(web ? SessionTransport.WebCookie : SessionTransport.MobileBearer, factory.Store.IssuedTransport);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        if (web)
        {
            var cookie = login.Headers.GetValues("Set-Cookie").Single();
            Assert.True(cookie.StartsWith(AuthenticationHttp.Cookie + "=", StringComparison.Ordinal)
                && cookie.Contains("secure", StringComparison.OrdinalIgnoreCase)
                && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase)
                && cookie.Contains("samesite=lax", StringComparison.OrdinalIgnoreCase));
            Assert.False(body.TryGetProperty("sessionToken", out _));

            var calls = factory.Store.Calls;
            using var malformed = await client.PostAsync(route, new StringContent("{", Encoding.UTF8, "application/json"));
            await AssertProblemAsync(malformed, HttpStatusCode.BadRequest, "AUTH_INVALID_REQUEST");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", SessionSecret.Generate());
            using var mixed = await client.GetAsync("/api/v1/me");
            await AssertProblemAsync(mixed, HttpStatusCode.BadRequest, "AUTH_TRANSPORT_CONFLICT");
            client.DefaultRequestHeaders.Authorization = null;
            Assert.Equal(calls, factory.Store.Calls);
        }
        else
        {
            Assert.False(login.Headers.Contains("Set-Cookie"));
            Assert.Equal("Bearer", body.GetProperty("tokenType").GetString());
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("sessionToken").GetString());
        }

        using var me = await client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Unexpected_exception_details_are_not_returned_or_logged()
    {
        using var factory = new BoundaryFactory();
        factory.Store.CanonicalizationFailure = new InvalidOperationException(Marker);
        using var client = factory.Client();
        using var response = await client.PostAsJsonAsync(MobileLogin, Credentials);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var problem = await response.Content.ReadAsStringAsync();
        Assert.False(problem.Contains(Marker, StringComparison.Ordinal));
        Assert.True(factory.Logs.Messages.Any(message => message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal)));
        Assert.False(factory.Logs.Messages.Any(message => message.Contains(Marker, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Https_and_shared_source_rate_limit_apply_before_the_store()
    {
        using var factory = new BoundaryFactory(sourceAttempts: 2);
        using var insecure = factory.Client("http://localhost");
        using var httpLogin = await insecure.PostAsJsonAsync(MobileLogin, Credentials);
        await AssertProblemAsync(httpLogin, HttpStatusCode.BadRequest, "AUTH_INVALID_REQUEST");

        using var secure = factory.Client();
        using var malformed = await secure.PostAsync(WebLogin, new StringContent("{", Encoding.UTF8, "application/json"));
        await AssertProblemAsync(malformed, HttpStatusCode.BadRequest, "AUTH_INVALID_REQUEST");
        using var limited = await secure.PostAsJsonAsync(MobileLogin, Credentials);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "AUTH_RATE_LIMITED");
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(0, factory.Store.Calls);
    }

    private static async Task AddCsrfAsync(HttpClient client)
    {
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RequestToken);
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("requestId").GetString()));
        return problem;
    }

    private sealed class BoundaryFactory(int sourceAttempts = 20) : WebApplicationFactory<Program>
    {
        public BoundaryStore Store { get; } = new();
        public CapturedAuthenticationLogs Logs { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthenticationStore>();
                services.AddSingleton<IAuthenticationStore>(Store);
                services.RemoveAll<SessionPolicy>();
                services.AddSingleton(new SessionPolicy { SourceAttempts = sourceAttempts });
                services.AddLogging(logging => { logging.ClearProviders(); logging.AddProvider(Logs); });
            });
        }

        public HttpClient Client(string address = "https://localhost") => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(address), AllowAutoRedirect = false
        });
    }

    private sealed class BoundaryStore : IAuthenticationStore
    {
        private static readonly LoginAccount Account = new()
        {
            User = new(Guid.NewGuid(), "Boundary fixture", Guid.NewGuid(), [RoleCodes.ProcurementOfficer]),
            PasswordHash = new PasswordHashingService().Hash(AuthenticationHarness.Password).Encoded,
            Status = UserStatus.Active, OrganizationStatus = OrganizationStatus.Active
        };
        private static readonly CurrentSession Session = new(Account.User, new(DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddMinutes(30)));
        private byte[]? _issuedDigest;
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public SessionTransport? IssuedTransport { get; private set; }

        public Exception? CanonicalizationFailure { get; set; }

        public Task<string> CanonicalizeEmailAsync(string email, CancellationToken ct)
            => CanonicalizationFailure is { } failure ? Task.FromException<string>(failure) : Record(email);
        public Task<LoginAccount?> FindAccountAsync(string email, CancellationToken ct) => Record(email == Email ? Account : null);

        public Task<CurrentSession?> CreateAsync(LoginAccount account, byte[] digest, SessionTransport transport,
            byte[]? replacedWebDigest, CancellationToken ct)
        {
            _issuedDigest = digest;
            IssuedTransport = transport;
            return Record<CurrentSession?>(Session);
        }

        public Task<CurrentSession?> ValidateAsync(byte[] digest, SessionTransport transport, bool activity, CancellationToken ct)
            => Record(transport == IssuedTransport && digest.AsSpan().SequenceEqual(_issuedDigest) ? Session : null);

        public Task RevokeAsync(byte[] digest, SessionTransport transport, CancellationToken ct) => Record(false);

        private Task<T> Record<T>(T result)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(result);
        }
    }
}

// These probes exist in the test assembly only; no procurement routes/policies are introduced.
[ApiController, Route("api/v1/auth-test")]
public sealed class AuthenticationProbeController : ControllerBase
{
    [Authorize(Roles = RoleCodes.ProcurementOfficer), HttpGet("buyer")]
    public IActionResult Buyer() => NoContent();
    [Authorize, SessionActivity, HttpGet("activity")]
    public IActionResult Activity() => NoContent();
    [Authorize, HttpPost("change")]
    public IActionResult Change() => NoContent();
}

public sealed class CapturedAuthenticationLogs : ILoggerProvider
{
    public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Capture(Messages);
    public void Dispose() { }
    private sealed class Capture(System.Collections.Concurrent.ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => messages.Enqueue(formatter(state, exception) + (exception is null ? "" : exception.ToString()));
    }
}
