using System.Security.Claims;
using BuildPro.Api.Authentication;
using BuildPro.Api.Materials;
using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace BuildPro.UnitTests.Materials;

public sealed class MaterialCatalogSecurityTests
{
    [Fact]
    public void Policies_preserve_sec08_role_matrix()
    {
        var options = new AuthorizationOptions();
        MaterialCatalogAuthorization.AddMaterialCatalogPolicies(options);
        var read = Assert.Single(options.GetPolicy(MaterialCatalogAuthorization.ReadPolicy)!.Requirements
            .OfType<RolesAuthorizationRequirement>());
        Assert.Equal(new[] { RoleCodes.Manager, RoleCodes.ProcurementOfficer, RoleCodes.SiteEngineer, RoleCodes.Supplier },
            read.AllowedRoles.Order(StringComparer.Ordinal));
        var manage = Assert.Single(options.GetPolicy(MaterialCatalogAuthorization.ManagePolicy)!.Requirements
            .OfType<RolesAuthorizationRequirement>());
        Assert.Equal([RoleCodes.ProcurementOfficer], manage.AllowedRoles);
        Assert.DoesNotContain(RoleCodes.SystemAdministrator, read.AllowedRoles);
    }

    [Theory]
    [InlineData(RoleCodes.ProcurementOfficer, true)]
    [InlineData(RoleCodes.Manager, false)]
    [InlineData(RoleCodes.SiteEngineer, false)]
    [InlineData(RoleCodes.Supplier, false)]
    [InlineData(RoleCodes.SystemAdministrator, false)]
    public async Task Manage_policy_allows_only_procurement_officer(string role, bool allowed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore(MaterialCatalogAuthorization.AddMaterialCatalogPolicies);
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.CreateVersion7().ToString()), new Claim(ClaimTypes.Role, role)],
            "test"));

        Assert.Equal(allowed, (await authorization.AuthorizeAsync(principal, null,
            MaterialCatalogAuthorization.ManagePolicy)).Succeeded);
    }

    [Theory]
    [InlineData(SessionTransport.WebCookie, 1)]
    [InlineData(SessionTransport.MobileBearer, 0)]
    public async Task Patch_requires_csrf_for_cookie_but_not_bearer(SessionTransport transport, int validations)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Patch;
        context.Items[typeof(SessionCarrier)] = new SessionCarrier { Present = true, Transport = transport };
        var antiforgery = new AntiforgerySpy();
        var nextCalls = 0;
        var middleware = new SessionCsrfMiddleware(_ => { nextCalls++; return Task.CompletedTask; });

        await middleware.InvokeAsync(context, antiforgery);

        Assert.Equal(validations, antiforgery.Validations);
        Assert.Equal(1, nextCalls);
    }

    private sealed class AntiforgerySpy : IAntiforgery
    {
        public int Validations { get; private set; }
        public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext) => Tokens();
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => Tokens();
        public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(true);
        public void SetCookieTokenAndHeader(HttpContext httpContext) { }
        public Task ValidateRequestAsync(HttpContext httpContext) { Validations++; return Task.CompletedTask; }
        private static AntiforgeryTokenSet Tokens() => new("request", "cookie", "header", "form");
    }
}
