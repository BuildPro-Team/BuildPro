using BuildPro.Application.Admin;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Admin;
using BuildPro.IntegrationTests.Identity;

namespace BuildPro.IntegrationTests.Admin;

// Projection tests against the verified disposable PostgreSQL 18 cluster only (skipped without its proof).
[Collection("PostgreSQL")]
public sealed class AdminPostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(Guid Admin, Guid Inactive, Guid Organization, Guid Manager)> Seed()
    {
        await using var db = fixture.CreateContext();
        var adminRole = Role.Create(RoleCodes.SystemAdministrator, "System Administrator");
        var managerRole = Role.Create(RoleCodes.Manager, "Manager");
        var supplierRole = Role.Create(RoleCodes.Supplier, "Supplier");
        var builder = Organization.Create("Synthetic Builder", OrganizationType.ConstructionCompany, OrganizationStatus.Active, PostgresFixture.Clock);
        var supplier = Organization.Create("Synthetic Supplier", OrganizationType.Supplier, OrganizationStatus.Inactive, PostgresFixture.Clock);
        var admin = User.CreatePlatformAdministrator("Synthetic Admin", "admin@example.test", PostgresFixture.Hash, UserStatus.Active, adminRole, PostgresFixture.Clock);
        var inactiveAdmin = User.CreatePlatformAdministrator("Retired Admin", "retired@example.test", PostgresFixture.Hash, UserStatus.Inactive, adminRole, PostgresFixture.Clock);
        var manager = User.CreateBusinessUser(builder, "Synthetic 100% Manager", "manager@example.test", PostgresFixture.Hash, UserStatus.Active, PostgresFixture.Clock);
        manager.AssignRole(managerRole, PostgresFixture.Clock);
        var vendor = User.CreateBusinessUser(supplier, "Synthetic Vendor", "vendor@example.test", PostgresFixture.Hash, UserStatus.Suspended, PostgresFixture.Clock);
        vendor.AssignRole(supplierRole, PostgresFixture.Clock);
        db.AddRange(adminRole, managerRole, supplierRole, builder, supplier, admin, inactiveAdmin, manager, vendor);
        await db.SaveChangesAsync();
        return (admin.Id, inactiveAdmin.Id, builder.Id, manager.Id);
    }

    [PostgresFact]
    public async Task Only_active_platform_administrators_read_projected_identity_metadata()
    {
        var (admin, inactive, organization, manager) = await Seed();
        var queries = new PostgresAdminQueries(fixture);
        Assert.Null(await queries.DashboardAsync(new AdminActor(manager, organization), default));
        Assert.Null(await queries.DashboardAsync(new AdminActor(manager, null), default));
        Assert.Null(await queries.DashboardAsync(new AdminActor(inactive, null), default));

        var dashboard = await queries.DashboardAsync(new AdminActor(admin, null), default);
        Assert.NotNull(dashboard);
        Assert.Equal(4, dashboard.TotalAccounts);
        Assert.Equal(2, dashboard.AccountStatuses["ACTIVE"]);
        Assert.Equal(1, dashboard.AccountStatuses["SUSPENDED"]);
        Assert.Equal(1, dashboard.OrganizationTypes["SUPPLIER"]);
        Assert.Equal(1, dashboard.OrganizationStatuses["INACTIVE"]);
        Assert.Equal(2, dashboard.RoleAssignments[RoleCodes.SystemAdministrator]);
        Assert.Equal(1, dashboard.ActiveAdministrators);

        var platform = await queries.UsersAsync(new AdminActor(admin, null), new AdminUserQuery(1, 25, null, null, true, null, null), default);
        Assert.Equal(2, platform!.Page.TotalItems);
        Assert.All(platform.Data, user => Assert.Null(user.Organization));
        var literal = await queries.UsersAsync(new AdminActor(admin, null), new AdminUserQuery(1, 25, "100%", null, false, null, null), default);
        Assert.Equal(manager, Assert.Single(literal!.Data).UserId);
        var paged = await queries.UsersAsync(new AdminActor(admin, null), new AdminUserQuery(2, 3, null, null, false, null, null), default);
        Assert.Single(paged!.Data); Assert.Equal(2, paged.Page.TotalPages);

        var detail = await queries.OrganizationAsync(new AdminActor(admin, null), organization, default);
        Assert.Equal(1, detail!.Value!.Organization.MemberCount);
        Assert.Equal(1, detail.Value.RoleAssignments[RoleCodes.Manager]);
        Assert.True((await queries.UserAsync(new AdminActor(admin, null), Guid.NewGuid(), default))!.NotFound);
    }
}
