using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Api.Authentication;
using BuildPro.Application.Authentication;
using BuildPro.Application.Materials;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Materials;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildPro.IntegrationTests.Materials;

[Collection("PostgreSQL")]
public sealed class MaterialCatalogApiTests(PostgresFixture fixture)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Sec08_role_matrix_is_enforced_for_mobile_bearer_requests()
    {
        var harness = new AuthenticationHarness(fixture);
        var actors = new[]
        {
            (RoleCodes.Manager, "manager@example.test", true, false, false),
            (RoleCodes.SiteEngineer, "engineer@example.test", true, false, false),
            (RoleCodes.ProcurementOfficer, "procurement@example.test", true, true, false),
            (RoleCodes.Supplier, "supplier@example.test", true, false, false),
            (RoleCodes.SystemAdministrator, "administrator@example.test", false, false, true)
        };
        foreach (var actor in actors)
        {
            await harness.SeedAsync(actor.Item2, actor.Item1, platform: actor.Item5);
        }

        using var factory = new MaterialCatalogApiFactory(harness);
        using (var anonymous = factory.Client())
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.GetAsync("/api/v1/material-categories")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.PostAsJsonAsync("/api/v1/material-categories", new { name = "Anonymous" })).StatusCode);
        }

        foreach (var (role, email, canRead, canManage, _) in actors)
        {
            using var client = factory.Client();
            await UseBearerAsync(client, harness, email);
            Assert.Equal(canRead ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
                (await client.GetAsync("/api/v1/material-categories")).StatusCode);
            Assert.Equal(canManage ? HttpStatusCode.Created : HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync("/api/v1/material-categories", new { name = role })).StatusCode);
        }
    }

    [PostgresFact]
    public async Task Cookie_writes_require_csrf_while_mobile_bearer_writes_do_not()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);

        using (var web = factory.Client())
        {
            await CsrfAsync(web);
            Assert.Equal(HttpStatusCode.OK,
                (await web.PostAsJsonAsync("/api/v1/auth/login", Credentials())).StatusCode);
            web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            Assert.Equal(HttpStatusCode.BadRequest,
                (await web.PostAsJsonAsync("/api/v1/material-categories", new { name = "Blocked" })).StatusCode);
            await CsrfAsync(web);
            Assert.Equal(HttpStatusCode.Created,
                (await web.PostAsJsonAsync("/api/v1/material-categories", new { name = "Cookie category" })).StatusCode);
        }

        using var mobile = factory.Client();
        await UseBearerAsync(mobile, harness);
        Assert.Equal(HttpStatusCode.Created,
            (await mobile.PostAsJsonAsync("/api/v1/material-categories", new { name = "Bearer category" })).StatusCode);
    }

    [PostgresFact]
    public async Task Create_contract_maps_validation_conflict_missing_category_and_json_failures()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var categoryResponse = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Cement" });
        Assert.Equal(HttpStatusCode.Created, categoryResponse.StatusCode);
        var category = await categoryResponse.Content.ReadFromJsonAsync<JsonElement>();
        var categoryId = category.GetProperty("materialCategoryId").GetGuid();
        Assert.Null(categoryResponse.Headers.Location);

        var duplicate = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "cement" });
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, MaterialCatalogErrorCodes.CategoryNameConflict);
        var invalidUnit = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Portland", defaultUnit = "bag\n" });
        await AssertProblemAsync(invalidUnit, HttpStatusCode.UnprocessableEntity,
            MaterialCatalogErrorCodes.ValidationFailed, "defaultUnit");
        var missingCategory = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = Guid.CreateVersion7(), name = "Portland", defaultUnit = "bag" });
        await AssertProblemAsync(missingCategory, HttpStatusCode.UnprocessableEntity,
            MaterialCatalogErrorCodes.CategoryInvalid, "materialCategoryId");

        foreach (var json in new[]
        {
            "{",
            "[]",
            "{\"name\":\"A\",\"name\":\"B\"}",
            "{\"name\":\"A\",\"organizationId\":\"" + Guid.CreateVersion7() + "\"}"
        })
        {
            var response = await client.PostAsync("/api/v1/material-categories",
                new StringContent(json, Encoding.UTF8, "application/json"));
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest);
        }

        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await client.PostAsync("/api/v1/material-categories", new StringContent("name=Cement"))).StatusCode);

        var oversized = await client.PostAsync("/api/v1/material-categories",
            new StringContent("{\"name\":\"" + new string('a', 16_385) + "\"}", Encoding.UTF8,
                "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
    }

    [PostgresFact]
    public async Task Material_reads_support_literal_search_filter_pagination_and_stable_sorting()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var percentCategory = await CreateCategoryAsync(client, "50% Mixes");
        var steelCategory = await CreateCategoryAsync(client, "Steel");
        await CreateMaterialAsync(client, percentCategory, "10% Blend", "bag", null);
        var rebarId = await CreateMaterialAsync(client, steelCategory, "Rebar", "ton", "Grade 60");
        await CreateMaterialAsync(client, steelCategory, "Angle", "m", null);

        var literal = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/materials?search=%25&page=1&pageSize=25&sort=name&direction=asc");
        Assert.Single(literal.GetProperty("data").EnumerateArray());
        Assert.Equal("10% Blend", literal.GetProperty("data")[0].GetProperty("name").GetString());

        var firstPage = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/materials?materialCategoryId={steelCategory}&page=1&pageSize=1&sort=categoryName&direction=asc");
        Assert.Equal(2, firstPage.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Equal(2, firstPage.GetProperty("page").GetProperty("totalPages").GetInt64());
        Assert.Equal("Angle", firstPage.GetProperty("data")[0].GetProperty("name").GetString());

        var detail = await client.GetAsync($"/api/v1/materials/{rebarId}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var material = await detail.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Grade 60", material.GetProperty("specification").GetString());
        await AssertProblemAsync(await client.GetAsync($"/api/v1/materials/{Guid.CreateVersion7()}"),
            HttpStatusCode.NotFound, MaterialCatalogErrorCodes.ResourceNotFound);
        await AssertProblemAsync(await client.GetAsync("/api/v1/materials/not-a-guid"),
            HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest);
        await AssertProblemAsync(await client.GetAsync("/api/v1/materials?pageSize=101"),
            HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest, "pageSize");
    }

    [PostgresFact]
    public async Task Concurrent_normalized_create_returns_one_created_and_one_conflict()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        var first = factory.Client();
        var second = factory.Client();
        await UseBearerAsync(first, harness);
        await UseBearerAsync(second, harness);
        var categoryId = await CreateCategoryAsync(first, "Concrete");

        var responses = await Task.WhenAll(
            first.PostAsJsonAsync("/api/v1/materials",
                new { materialCategoryId = categoryId, name = "Ready Mix", defaultUnit = "m³" }),
            second.PostAsJsonAsync("/api/v1/materials",
                new { materialCategoryId = categoryId, name = "ready mix", defaultUnit = "m³" }));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        await AssertProblemAsync(conflict, HttpStatusCode.Conflict, MaterialCatalogErrorCodes.MaterialNameConflict);
        first.Dispose();
        second.Dispose();
    }

    [PostgresFact]
    public async Task Creation_waiting_on_concurrent_role_revocation_is_denied_without_a_write()
    {
        var harness = new AuthenticationHarness(fixture);
        var user = await harness.SeedAsync();
        var session = await harness.LoginAsync();
        var observer = new MaterialCatalogCommandObserver();
        var observedFactory = new MaterialCatalogContextFactory(fixture, observer);
        using var factory = new MaterialCatalogApiFactory(harness, contextFactory: observedFactory);
        using var client = factory.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Secret);

        await using var identityWriter = fixture.CreateContext();
        await using var transaction = await identityWriter.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        _ = await identityWriter.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value"
            FROM organizations
            WHERE organization_id = {user.OrganizationId!.Value}
            FOR SHARE
            """).ToListAsync();
        _ = await identityWriter.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value"
            FROM users
            WHERE user_id = {user.Id}
            FOR UPDATE
            """).ToListAsync();
        var tracked = await identityWriter.Users
            .Include(candidate => candidate.Roles)
            .ThenInclude(assignment => assignment.Role)
            .SingleAsync(candidate => candidate.Id == user.Id);
        tracked.RemoveRole(tracked.Roles.Single(assignment =>
            assignment.Role.Code == RoleCodes.ProcurementOfficer).RoleId);

        var create = client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Must not commit" });
        await observer.UserAuthorizationLockAttempted.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(create.IsCompleted);

        await identityWriter.SaveChangesAsync();
        await transaction.CommitAsync();

        await AssertProblemAsync(await create, HttpStatusCode.Forbidden,
            MaterialCatalogErrorCodes.AccessDenied);
        await using var verification = fixture.CreateContext();
        Assert.Empty(await verification.MaterialCategories.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task Catalog_outage_returns_sanitized_503_without_storage_details()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness, unavailableCatalog: true);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var response = await client.GetAsync("/api/v1/material-categories");
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, MaterialCatalogErrorCodes.Unavailable);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Npgsql", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("connection", body, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task Openapi_publishes_only_the_approved_material_catalog_operations()
    {
        var harness = new AuthenticationHarness(fixture);
        using var factory = new MaterialCatalogApiFactory(harness, environment: "Development");
        using var client = factory.Client();

        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths");
        var catalogPaths = paths.EnumerateObject()
            .Where(path => path.Name.StartsWith("/api/v1/material", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(3, catalogPaths.Length);

        var categories = paths.GetProperty("/api/v1/material-categories");
        AssertResponses(categories.GetProperty("get"), "200", "400", "401", "403", "503");
        AssertResponses(categories.GetProperty("post"), "201", "400", "401", "403", "409", "413", "415",
            "422", "503");
        var materials = paths.GetProperty("/api/v1/materials");
        AssertResponses(materials.GetProperty("get"), "200", "400", "401", "403", "503");
        AssertResponses(materials.GetProperty("post"), "201", "400", "401", "403", "409", "413", "415",
            "422", "503");
        AssertResponses(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("get"),
            "200", "400", "401", "403", "404", "503");
        Assert.Equal(5, catalogPaths.Sum(path => path.Value.EnumerateObject().Count(operation =>
            operation.Name is "get" or "post" or "patch" or "delete")));
        Assert.DoesNotContain(catalogPaths, path =>
            path.Value.TryGetProperty("patch", out _) || path.Value.TryGetProperty("delete", out _));

        var schemes = document.GetProperty("components").GetProperty("securitySchemes");
        AssertSecurityScheme(schemes.GetProperty("WebCookie"), "apiKey", "cookie", "__Host-buildpro-session");
        AssertSecurityScheme(schemes.GetProperty("MobileBearer"), "http", null, null, "bearer");
        AssertSecurityScheme(schemes.GetProperty("CsrfToken"), "apiKey", "header", "X-CSRF-TOKEN");

        AssertSecurityAlternatives(categories.GetProperty("get"), csrfRequired: false);
        AssertSecurityAlternatives(categories.GetProperty("post"), csrfRequired: true);
        AssertSecurityAlternatives(materials.GetProperty("get"), csrfRequired: false);
        AssertSecurityAlternatives(materials.GetProperty("post"), csrfRequired: true);
        AssertSecurityAlternatives(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("get"),
            csrfRequired: false);
    }

    private static async Task UseBearerAsync(HttpClient client, AuthenticationHarness harness,
        string email = "auth@example.test")
    {
        var session = await harness.LoginAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Secret);
    }

    private static async Task CsrfAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", response.GetProperty("requestToken").GetString());
    }

    private static object Credentials() => new
    {
        email = "auth@example.test",
        password = AuthenticationHarness.Password
    };

    private static async Task<Guid> CreateCategoryAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/material-categories", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
    }

    private static async Task<Guid> CreateMaterialAsync(HttpClient client, Guid categoryId, string name,
        string defaultUnit, string? specification)
    {
        var response = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name, defaultUnit, specification });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status,
        string code, string? field = null)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("requestId").GetString()));
        if (field is not null) Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    private static void AssertResponses(JsonElement operation, params string[] expected)
    {
        var actual = operation.GetProperty("responses").EnumerateObject()
            .Select(response => response.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual);
    }

    private static void AssertSecurityScheme(JsonElement scheme, string type, string? location, string? name,
        string? httpScheme = null)
    {
        Assert.Equal(type, scheme.GetProperty("type").GetString());
        if (location is not null) Assert.Equal(location, scheme.GetProperty("in").GetString());
        if (name is not null) Assert.Equal(name, scheme.GetProperty("name").GetString());
        if (httpScheme is not null) Assert.Equal(httpScheme, scheme.GetProperty("scheme").GetString());
    }

    private static void AssertSecurityAlternatives(JsonElement operation, bool csrfRequired)
    {
        var requirements = operation.GetProperty("security").EnumerateArray().ToArray();
        Assert.Equal(2, requirements.Length);

        var web = Assert.Single(requirements, requirement => requirement.TryGetProperty("WebCookie", out _));
        Assert.Equal(csrfRequired, web.TryGetProperty("CsrfToken", out _));
        Assert.Equal(csrfRequired ? 2 : 1, web.EnumerateObject().Count());

        var mobile = Assert.Single(requirements, requirement => requirement.TryGetProperty("MobileBearer", out _));
        Assert.Single(mobile.EnumerateObject());
    }
}

public sealed class MaterialCatalogApiFactory(
    AuthenticationHarness harness,
    bool unavailableCatalog = false,
    string environment = "Testing",
    IDbContextFactory<BuildProDbContext>? contextFactory = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextFactory<BuildProDbContext>>();
            services.AddSingleton(contextFactory ?? harness.Factory);
            services.RemoveAll<IAuthenticationStore>();
            services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();
            services.RemoveAll<ISessionClock>();
            services.AddSingleton<ISessionClock>(harness.Clock);
            services.RemoveAll<SessionPolicy>();
            services.AddSingleton(harness.Policy);
            services.RemoveAll<IMaterialCatalogStore>();
            if (unavailableCatalog)
            {
                services.AddScoped<IMaterialCatalogStore, UnavailableMaterialCatalogStore>();
            }
            else
            {
                services.AddScoped<IMaterialCatalogStore, PostgresMaterialCatalogStore>();
            }
        });
    }

    public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false
    });
}

public sealed class MaterialCatalogContextFactory(
    PostgresFixture fixture,
    MaterialCatalogCommandObserver observer) : IDbContextFactory<BuildProDbContext>
{
    public BuildProDbContext CreateDbContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
        .UseNpgsql(fixture.ConnectionString)
        .AddInterceptors(observer)
        .Options);

    public Task<BuildProDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateDbContext());
}

public sealed class MaterialCatalogCommandObserver : DbCommandInterceptor
{
    private readonly TaskCompletionSource _userAuthorizationLockAttempted = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    public Task UserAuthorizationLockAttempted => _userAuthorizationLockAttempted.Task;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("FROM users", StringComparison.Ordinal)
            && command.CommandText.Contains("FOR SHARE", StringComparison.Ordinal))
        {
            _userAuthorizationLockAttempted.TrySetResult();
        }

        return ValueTask.FromResult(result);
    }
}
