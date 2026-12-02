using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Dashboards;
using BuildPro.Application.Deliveries;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildPro.IntegrationTests.Quotations;

public sealed partial class QuotationPostgresTests
{
    [PostgresFact]
    public async Task Dashboard_HTTP_uses_current_role_and_does_not_leak_unassigned_or_foreign_projects()
    {
        var data = await SeedAsync();
        var multi = await data.Harness.UserAsync("Manager and procurement", [RoleCodes.Manager, RoleCodes.ProcurementOfficer]);
        var foreignOrganization = await data.Harness.OrganizationAsync();
        var foreignManager = await data.Harness.UserAsync("Foreign manager", [RoleCodes.Manager], foreignOrganization);

        Guid pendingId;
        await using (var db = fixture.CreateContext())
        {
            var original = data.Issued.Detail.ProjectId;
            var material = await db.Materials.FirstAsync(Ct);
            var pending = Pending(original, data.Engineer.Id, material);
            pendingId = pending.Id;
            var self = Pending(original, data.Manager.Id, material);
            var completed = Project.Create(data.Harness.Organization, data.Manager, "Completed project", Clock);
            completed.AddMember(data.Engineer, Clock);
            var completedRequest = Pending(completed.Id, data.Engineer.Id, material);
            completed.Complete();
            var foreign = Project.Create(foreignOrganization, foreignManager, "Foreign project", Clock);
            var foreignRequest = Pending(foreign.Id, foreignManager.Id, material);
            db.AddRange(pending, self, completed, completedRequest, foreign, foreignRequest);
            await db.SaveChangesAsync(Ct);
        }

        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var manager = factory.Client();
        using var engineer = factory.Client();
        using var procurement = factory.Client();
        using var foreignClient = factory.Client();
        using var multiClient = factory.Client();
        using var admin = factory.Client();
        using var anonymous = await manager.GetAsync(DashboardPath(RoleCodes.Manager), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.True(anonymous.Headers.CacheControl?.NoStore);
        await ProjectApiHarness.CsrfAsync(manager);
        using var login = await manager.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Manager.Email, password = AuthenticationHarness.Password }, Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        manager.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await data.Harness.BearerAsync(engineer, data.Engineer.Email);
        await data.Harness.BearerAsync(procurement, data.Buyer.Email);
        await data.Harness.BearerAsync(foreignClient, foreignManager.Email);
        await data.Harness.BearerAsync(multiClient, multi.Email);
        var administrator = await data.Harness.Auth.SeedAsync("dashboard-admin@example.test", platform: true);
        await data.Harness.BearerAsync(admin, administrator.Email);

        using var malformed = await manager.GetAsync(DashboardPath(RoleCodes.Manager) + "&role=MANAGER", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        using var injectedScope = await manager.GetAsync(DashboardPath(RoleCodes.Manager) + "&projectId=" + data.Issued.Detail.ProjectId, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, injectedScope.StatusCode);
        using var wrongRole = await engineer.GetAsync(DashboardPath(RoleCodes.Manager), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
        using var adminDenied = await admin.GetAsync(DashboardPath(RoleCodes.Manager), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, adminDenied.StatusCode);

        var company = await ReadDashboard(manager, RoleCodes.Manager);
        Assert.Equal(1, company.Counts["activeProjects"]);
        Assert.Equal(1, company.Counts["completedProjects"]);
        Assert.Equal(1, company.Counts["pendingApprovals"]);
        Assert.Equal(pendingId, Assert.Single(company.Preview).Id);
        Assert.Equal(1, company.Counts["approvedRequests"]);
        Assert.Equal(0, (await ReadDashboard(foreignClient, RoleCodes.Manager)).Counts["approvedRequests"]);
        Assert.Equal(1, (await ReadDashboard(multiClient, RoleCodes.Manager)).Counts["approvedRequests"]);
        var assignedOnly = await ReadDashboard(multiClient, RoleCodes.ProcurementOfficer);
        Assert.All(assignedOnly.Counts.Values, count => Assert.Equal(0, count));
        Assert.Empty(assignedOnly.Preview);

        var site = await ReadDashboard(engineer, RoleCodes.SiteEngineer);
        Assert.Equal(1, site.Counts["completedProjects"]);
        Assert.Equal(3, site.Counts["pendingRequests"]);
        Assert.Equal(1, site.Counts["approvedRequests"]);
        var buyer = await ReadDashboard(procurement, RoleCodes.ProcurementOfficer);
        Assert.Equal(1, buyer.Counts["approvedRequests"]);
        Assert.Equal(1, buyer.Counts["draftRfqs"]);
        Assert.Equal(data.RfqId, Assert.Single(buyer.Preview).Id);

        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.Include(p => p.Members).SingleAsync(p => p.Id == data.Issued.Detail.ProjectId, Ct);
            db.Remove(project.RemoveMember(data.Buyer.Id));
            db.Remove(project.RemoveMember(data.Engineer.Id));
            await db.SaveChangesAsync(Ct);
        }
        var revoked = await ReadDashboard(procurement, RoleCodes.ProcurementOfficer);
        Assert.All(revoked.Counts.Values, count => Assert.Equal(0, count));
        Assert.Empty(revoked.Preview);
        var stillAssigned = await ReadDashboard(engineer, RoleCodes.SiteEngineer);
        Assert.Equal(1, stillAssigned.Counts["completedProjects"]);
        Assert.Equal(1, stillAssigned.Counts["pendingRequests"]);
        Assert.Equal(0, stillAssigned.Counts["approvedRequests"]);

        await using (var db = fixture.CreateContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == data.Buyer.Id, Ct);
            user.ChangeStatus(UserStatus.Inactive);
            await db.SaveChangesAsync(Ct);
        }
        using var deactivated = await procurement.GetAsync(DashboardPath(RoleCodes.ProcurementOfficer), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, deactivated.StatusCode);
    }

    [PostgresFact]
    public async Task Dashboard_tracks_fulfillment_receipts_and_supplier_ownership_after_profile_deactivation()
    {
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var orderLine = Assert.Single(order.Items).PurchaseOrderItemId;
        var now = Clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var workspace = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var partial = await Shipments.CreateAsync(supplier, orderId, Tag(workspace),
            new(today.AddDays(-1), [new(orderLine, "2")]), Ct);
        var partialId = partial.Detail.Shipment.DeliveryId;
        await Shipments.UpdateAsync(supplier, partialId, Tag(partial), LogisticsAction.Dispatch, null, Ct);
        workspace = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var remainder = await Shipments.CreateAsync(supplier, orderId, Tag(workspace),
            new(today, [new(orderLine, "3")]), Ct);
        var finalId = remainder.Detail.Shipment.DeliveryId;
        await Store.CreateAsync(Actor(data.Other), data.RfqId, new("ILS", null, []), Ct);

        using var services = new ServiceCollection().AddInfrastructure(fixture.ConnectionString)
            .Replace(ServiceDescriptor.Singleton<IDbContextFactory<BuildProDbContext>>(fixture))
            .AddSingleton<TimeProvider>(new QuoteClock(now)).BuildServiceProvider();
        using var scope = services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IDashboardQueries>();
        async Task<DashboardSummary> Read(User user, string role) =>
            (await queries.ReadAsync(new(user.Id, user.OrganizationId), role, Ct))!;

        var manager = await Read(data.Manager, RoleCodes.Manager);
        Assert.Equal(1, manager.Counts["inTransitShipments"]);
        Assert.Equal(1, manager.Counts["overdueShipments"]);
        Assert.Equal(1, manager.Counts["ordersAwaitingFulfillment"]);
        var buyer = await Read(data.Buyer, RoleCodes.ProcurementOfficer);
        Assert.Equal(1, buyer.Counts["submittedQuotations"]);
        Assert.Equal(1, buyer.Counts["issuedOrders"]);
        Assert.Equal(1, buyer.Counts["ordersAwaitingFulfillment"]);
        var ours = await Read(data.Seller, RoleCodes.Supplier);
        Assert.Equal(1, ours.Counts["issuedInvitations"]);
        Assert.Equal(1, ours.Counts["submittedQuotations"]);
        Assert.Equal(0, ours.Counts["draftQuotations"]);
        Assert.Equal(1, ours.Counts["preparingShipments"]);
        Assert.Equal(1, ours.Counts["inTransitShipments"]);
        var other = await Read(data.Other, RoleCodes.Supplier);
        Assert.Equal(1, other.Counts["draftQuotations"]);
        Assert.Equal(0, other.Counts["submittedQuotations"]);
        Assert.Equal(0, other.Counts["issuedOrders"]);
        Assert.Equal(0, other.Counts["inTransitShipments"]);
        Assert.All((await Read(data.Outsider, RoleCodes.Supplier)).Counts.Values, count => Assert.Equal(0, count));

        var transit = await Shipments.DetailAsync(supplier, true, partialId, Ct);
        await Shipments.UpdateAsync(supplier, partialId, Tag(transit), LogisticsAction.Arrival, null, Ct);
        var arrival = await Shipments.DetailAsync(engineer, false, partialId, Ct);
        var receive = await Read(data.Engineer, RoleCodes.SiteEngineer);
        Assert.Equal(1, receive.Counts["pendingReceivingLines"]);
        Assert.Equal(partialId, Assert.Single(receive.Preview).Id);
        await Shipments.ReceiveAsync(engineer, partialId, Assert.Single(arrival.Detail.Items).DeliveryItemId,
            Tag(arrival), new("2", "2", []), Ct);
        Assert.Equal(0, (await Read(data.Engineer, RoleCodes.SiteEngineer)).Counts["pendingReceivingLines"]);
        Assert.Equal(1, (await Read(data.Buyer, RoleCodes.ProcurementOfficer)).Counts["ordersAwaitingFulfillment"]);
        await MarkDeliveredAsync(supplier, finalId);
        var finalArrival = await Shipments.DetailAsync(engineer, false, finalId, Ct);
        await Shipments.ReceiveAsync(engineer, finalId, Assert.Single(finalArrival.Detail.Items).DeliveryItemId,
            Tag(finalArrival), new("3", "3", []), Ct);
        Assert.Equal(0, (await Read(data.Buyer, RoleCodes.ProcurementOfficer)).Counts["ordersAwaitingFulfillment"]);
        Assert.Equal(0, (await Read(data.Manager, RoleCodes.Manager)).Counts["overdueShipments"]);

        await using (var db = fixture.CreateContext())
        {
            var supplierProfile = await db.Suppliers.SingleAsync(s => s.OrganizationId == data.Seller.OrganizationId, Ct);
            supplierProfile.Deactivate();
            await db.SaveChangesAsync(Ct);
        }
        ours = await Read(data.Seller, RoleCodes.Supplier);
        Assert.Equal(0, ours.Counts["issuedInvitations"]);
        Assert.Equal(0, ours.Counts["submittedQuotations"]);
        Assert.Equal(1, ours.Counts["issuedOrders"]);
        Assert.Equal(2, ours.Counts["deliveredShipments"]);
        Assert.Empty(ours.Preview);
    }

    [PostgresFact]
    public async Task Dashboard_treats_deadline_as_exclusive_and_removes_cancelled_supplier_invitations()
    {
        var data = await SeedAsync();
        var supplier = Actor(data.Seller);
        await Store.CreateAsync(supplier, data.RfqId, new("ILS", null, []), Ct);
        var deadline = data.Issued.Detail.SubmissionDeadline;
        var clock = new QuoteClock(deadline.AddMilliseconds(-1));
        using var services = new ServiceCollection().AddInfrastructure(fixture.ConnectionString)
            .Replace(ServiceDescriptor.Singleton<IDbContextFactory<BuildProDbContext>>(fixture))
            .AddSingleton<TimeProvider>(clock).BuildServiceProvider();
        using var scope = services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IDashboardQueries>();
        Task<DashboardSummary?> Read() => queries.ReadAsync(new(supplier.UserId, supplier.OrganizationId), RoleCodes.Supplier, Ct);
        Assert.Equal(1, (await Read())!.Counts["openInvitations"]);
        clock.Now = deadline;
        var expired = (await Read())!;
        Assert.Equal(0, expired.Counts["openInvitations"]);
        Assert.Equal(1, expired.Counts["issuedInvitations"]);
        Assert.Equal(1, expired.Counts["draftQuotations"]);
        Assert.Empty(expired.Preview);

        await Rfqs.CancelAsync(Actor(data.Buyer), data.RfqId, $"\"{data.Issued.Revision}\"", Ct);
        var cancelled = (await Read())!;
        Assert.All(cancelled.Counts.Values, count => Assert.Equal(0, count));
        Assert.Empty(cancelled.Preview);
    }

    private static async Task<DashboardSummary> ReadDashboard(HttpClient client, string role)
    {
        using var response = await client.GetAsync(DashboardPath(role), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var summary = await response.Content.ReadFromJsonAsync<DashboardSummary>(Ct);
        Assert.NotNull(summary);
        Assert.Equal(role, summary.Role);
        return summary;
    }

    private static string DashboardPath(string role) => "/api/v1/dashboard?role=" + role;

    private static MaterialRequest Pending(Guid projectId, Guid userId, BuildPro.Domain.Materials.Material material)
    {
        var request = MaterialRequest.Create(projectId, userId, null, Clock);
        request.AddItem(material, RequestedQuantity.FromStored(1m), null);
        request.Submit();
        return request;
    }
}

[Collection("PostgreSQL")]
public sealed class DashboardOpenApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Dashboard_advertises_read_only_role_query_and_both_session_transports()
    {
        using var factory = new ProjectApiFactory(new AuthenticationHarness(fixture), "Development");
        using var client = factory.Client();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var route = document.GetProperty("paths").GetProperty("/api/v1/dashboard");
        var operation = Assert.Single(route.EnumerateObject());
        Assert.Equal("get", operation.Name);
        var role = Assert.Single(operation.Value.GetProperty("parameters").EnumerateArray());
        Assert.Equal("role", role.GetProperty("name").GetString());
        Assert.True(role.GetProperty("required").GetBoolean());
        var security = operation.Value.GetProperty("security").EnumerateArray().ToArray();
        Assert.Single(security, item => item.TryGetProperty("MobileBearer", out _));
        var cookie = Assert.Single(security, item => item.TryGetProperty("WebCookie", out _));
        Assert.False(cookie.TryGetProperty("CsrfToken", out _));
        foreach (var response in operation.Value.GetProperty("responses").EnumerateObject())
            Assert.True(response.Value.GetProperty("headers").TryGetProperty("Cache-Control", out _));
    }
}
