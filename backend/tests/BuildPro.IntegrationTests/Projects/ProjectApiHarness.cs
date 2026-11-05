using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Authentication;
using BuildPro.Application.Projects;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Projects;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildPro.IntegrationTests.Projects;

public sealed class ProjectApiFactory(AuthenticationHarness harness, string environment = "Testing",
    IDbContextFactory<BuildProDbContext>? projectFactory = null, bool unavailable = false) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextFactory<BuildProDbContext>>();
            services.AddSingleton<IDbContextFactory<BuildProDbContext>>(harness.Factory);
            services.RemoveAll<IAuthenticationStore>();
            services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();
            services.RemoveAll<ISessionClock>(); services.AddSingleton<ISessionClock>(harness.Clock);
            services.RemoveAll<SessionPolicy>(); services.AddSingleton(harness.Policy);
            services.RemoveAll<IProjectStore>(); services.RemoveAll<IProjectQueries>();
            if (unavailable)
            {
                services.AddScoped<IProjectStore, UnavailableProjectStore>();
                services.AddScoped<IProjectQueries, UnavailableProjectStore>();
            }
            else
            {
                services.AddScoped<IProjectStore>(_ => new PostgresProjectStore(projectFactory ?? harness.Factory, TimeProvider.System));
                services.AddScoped<IProjectQueries>(_ => new PostgresProjectQueries(projectFactory ?? harness.Factory));
            }
        });
    }

    public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
    { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
}

internal sealed class ProjectApiHarness(PostgresFixture fixture)
{
    private static readonly PasswordHash Hash = new PasswordHashingService().Hash(AuthenticationHarness.Password);
    public const string ManagerEmail = "project-manager@example.test";
    public AuthenticationHarness Auth { get; } = new(fixture);
    public User Manager { get; private set; } = null!;
    public Organization Organization { get; private set; } = null!;

    public async Task SeedAsync()
    {
        Manager = await Auth.SeedAsync(ManagerEmail, RoleCodes.Manager);
        await using var db = fixture.CreateContext();
        Organization = await db.Organizations.AsNoTracking().SingleAsync(x => x.Id == Manager.OrganizationId);
    }

    public async Task<User> UserAsync(string name, string[] roles, Organization? organization = null, UserStatus status = UserStatus.Active)
    {
        await using var db = fixture.CreateContext();
        var user = User.CreateBusinessUser(organization ?? Organization, name, Guid.NewGuid().ToString("N") + "@example.test",
            Hash, status, TimeProvider.System);
        foreach (var code in roles)
        {
            var role = await db.Roles.SingleOrDefaultAsync(x => x.Code == code) ?? Role.Create(code, code);
            user.AssignRole(role, TimeProvider.System);
        }
        db.Add(user); await db.SaveChangesAsync(); return user;
    }

    public async Task<Organization> OrganizationAsync(OrganizationType type = OrganizationType.ConstructionCompany)
    {
        var organization = Organization.Create("Other fixture tenant", type, OrganizationStatus.Active, TimeProvider.System);
        await using var db = fixture.CreateContext(); db.Add(organization); await db.SaveChangesAsync(); return organization;
    }

    public async Task BearerAsync(HttpClient client, string? email = null)
    {
        var session = await Auth.LoginAsync(email ?? ManagerEmail);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Secret);
    }

    public static async Task CsrfAsync(HttpClient client)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
    }
}

internal sealed class ProjectTestContextFactory(PostgresFixture fixture, params IInterceptor[] interceptors) : IDbContextFactory<BuildProDbContext>
{
    public BuildProDbContext CreateDbContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
        .UseNpgsql(fixture.ConnectionString).AddInterceptors(interceptors).Options);
    public Task<BuildProDbContext> CreateDbContextAsync(CancellationToken ct = default) => Task.FromResult(CreateDbContext());
}
