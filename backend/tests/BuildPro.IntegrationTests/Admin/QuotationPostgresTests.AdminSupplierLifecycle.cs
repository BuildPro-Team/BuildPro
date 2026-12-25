using System.Globalization;
using BuildPro.Application.Admin;
using BuildPro.Domain.Deliveries;
using BuildPro.Infrastructure.Admin;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;

namespace BuildPro.IntegrationTests.Quotations;

public sealed partial class QuotationPostgresTests
{
    [PostgresFact]
    public async Task Admin_supplier_lifecycle_blocks_deactivation_until_orders_are_fulfilled()
    {
        var (data, order) = await SeedDeliveryAsync();
        var administrator = await new AuthenticationHarness(fixture).SeedAsync("admin@example.test", platform: true);
        var actor = new AdminActor(administrator.Id, null);
        var organization = data.Seller.OrganizationId!.Value;
        var commands = new PostgresAdminCommands(fixture, Clock);
        var queries = new PostgresAdminQueries(fixture);
        var current = await queries.OrganizationAsync(actor, organization, Ct);

        var blocked = await commands.SetOrganizationStatusAsync(actor, organization, current!.Revision!, new("INACTIVE"), Ct);
        Assert.Equal(AdminCommandStatus.SupplierOrdersInProgress, blocked.Status);

        var line = Assert.Single(order.Items);
        // Arrange a confirmed receipt through the domain so this test isolates the Admin lifecycle guard.
        await using (var db = fixture.CreateContext())
        {
            var quantity = decimal.Parse(line.OrderedQuantity, CultureInfo.InvariantCulture);
            var now = Clock.GetUtcNow().UtcDateTime;
            var delivery = new Delivery(order.Order.PurchaseOrderId, null);
            var item = new DeliveryItem(delivery, line.PurchaseOrderItemId, quantity);
            delivery.Dispatch(now);
            delivery.RecordArrival(now);
            item.Confirm(delivery, quantity, quantity, data.Engineer.Id, now);
            db.AddRange(delivery, item);
            await db.SaveChangesAsync(Ct);
        }
        var deactivated = await commands.SetOrganizationStatusAsync(actor, organization, current.Revision!, new("INACTIVE"), Ct);
        Assert.Equal(AdminCommandStatus.Success, deactivated.Status);
        Assert.Equal("INACTIVE", deactivated.Value!.Status);
    }
}
