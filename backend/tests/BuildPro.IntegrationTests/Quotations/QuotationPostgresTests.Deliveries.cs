using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Deliveries;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Deliveries;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.Quotations;

public sealed partial class QuotationPostgresTests
{
    private PostgresDeliveryStore Shipments => new(Clock, new ProjectTestContextFactory(fixture));

    [PostgresFact]
    public async Task Delivery_reconciles_partial_short_and_excess_receipts_without_overwriting_order()
    {
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var itemId = Assert.Single(order.Items).PurchaseOrderItemId;
        var workspace = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        Assert.True(workspace.Detail.CanCreate);
        await DeliveryErrorAsync(428, () => Shipments.CreateAsync(supplier, orderId, null, Ship(itemId, "3"), Ct));
        await DeliveryErrorAsync(422, () => Shipments.CreateAsync(supplier, orderId, Tag(workspace), Ship(Guid.NewGuid(), "3"), Ct));
        await DeliveryErrorAsync(409, () => Shipments.CreateAsync(supplier, orderId, Tag(workspace), Ship(itemId, "5.001"), Ct),
            "DELIVERY_SHIPMENT_CAPACITY");

        var first = await Shipments.CreateAsync(supplier, orderId, Tag(workspace), Ship(itemId, "3.000"), Ct);
        Assert.Equal("PREPARING", first.Detail.Shipment.Status);
        Assert.Equal(0m, ExactQuantity(Assert.Single(first.Detail.Fulfillment).ShippedQuantity));
        Assert.Equal(2m, ExactQuantity(first.Detail.Fulfillment[0].AvailableToShip));
        var firstId = first.Detail.Shipment.DeliveryId;
        await DeliveryErrorAsync(409, () => Shipments.UpdateAsync(supplier, firstId, Tag(first), LogisticsAction.Arrival, null, Ct),
            "DELIVERY_STATE_CONFLICT");
        var dated = await Shipments.UpdateAsync(supplier, firstId, Tag(first), LogisticsAction.ExpectedDate, new DateOnly(2026, 12, 1), Ct);
        Assert.Equal(new DateOnly(2026, 12, 1), dated.Detail.Shipment.ExpectedDeliveryDate);

        var full = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var second = await Shipments.CreateAsync(supplier, orderId, Tag(full), Ship(itemId, "2.000"), Ct);
        var committed = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        Assert.Equal(0m, ExactQuantity(Assert.Single(committed.Detail.Lines).AvailableToShip));
        await DeliveryErrorAsync(409, () => Shipments.CreateAsync(supplier, orderId, Tag(committed), Ship(itemId, "0.001"), Ct),
            "DELIVERY_SHIPMENT_CAPACITY");

        first = await MarkDeliveredAsync(supplier, firstId);
        Assert.NotNull(first.Detail.Shipment.DispatchedAt);
        Assert.True(first.Detail.Shipment.DeliveredAt >= first.Detail.Shipment.DispatchedAt);
        var receiving = await Shipments.DetailAsync(engineer, false, firstId, Ct);
        Assert.True(receiving.Detail.CanReceive);
        var firstItem = Assert.Single(receiving.Detail.Items).DeliveryItemId;
        await DeliveryErrorAsync(422, () => Shipments.ReceiveAsync(engineer, firstId, firstItem, Tag(receiving), new("4.250", "3.001", []), Ct));
        await DeliveryErrorAsync(422, () => Shipments.ReceiveAsync(engineer, firstId, firstItem, Tag(receiving), new("4.250", "2.000", []), Ct),
            "DELIVERY_UNRECONCILED");
        var receipt = await Shipments.ReceiveAsync(engineer, firstId, firstItem, Tag(receiving),
            new("4.250", "2.000", [new("DAMAGED", "1.000", "Private site observation")]), Ct);
        var result = Assert.Single(receipt.Detail.Items);
        Assert.Equal("4.250", result.ReceivedQuantity);
        Assert.Equal("2.000", result.AcceptedQuantity);
        Assert.Equal(data.Engineer.Id, result.ReceivedByUserId);
        Assert.Equal(data.Engineer.FullName, result.ReceiverName);
        Assert.NotNull(result.ReceivedAt);
        Assert.Contains(result.Discrepancies, x => x.Type == "EXCESS" && x.AffectedQuantity == "1.250");
        Assert.Contains(result.Discrepancies, x => x.Type == "DAMAGED" && x.Description == "Private site observation");
        Assert.Equal(1m, ExactQuantity(Assert.Single(receipt.Detail.Fulfillment).AvailableToShip));
        Assert.False(receipt.Detail.CanReceive);
        await DeliveryErrorAsync(409, () => Shipments.ReceiveAsync(engineer, firstId, firstItem, Tag(receipt),
            new("1", "1", []), Ct), "DELIVERY_ALREADY_RECEIVED");

        var supplierView = await Shipments.DetailAsync(supplier, true, firstId, Ct);
        var supplierLine = Assert.Single(supplierView.Detail.Items);
        Assert.Null(supplierLine.ReceivedByUserId);
        Assert.Null(supplierLine.ReceiverName);
        Assert.All(supplierLine.Discrepancies, x => Assert.Null(x.Description));
        Assert.Equal(result.ReceivedQuantity, supplierLine.ReceivedQuantity);
        await DeliveryErrorAsync(404, () => Shipments.DetailAsync(Actor(data.Other), true, firstId, Ct));
        await DeliveryErrorAsync(404, () => Shipments.FulfillmentAsync(Actor(data.ForeignBuyer), false, orderId, Ct));
        await DeliveryErrorAsync(404, () => Shipments.DetailAsync(Actor(data.NonMember), false, firstId, Ct));
        Assert.False((await Shipments.DetailAsync(Actor(data.Manager), false, firstId, Ct)).Detail.CanReceive);
        Assert.Single((await Shipments.ListAsync(Actor(data.Buyer), false, 1, 1, Ct)).Data);
        Assert.Empty((await Shipments.ListAsync(Actor(data.Other), true, 1, 25, Ct)).Data);

        var secondId = second.Detail.Shipment.DeliveryId;
        await MarkDeliveredAsync(supplier, secondId);
        var secondRead = await Shipments.DetailAsync(engineer, false, secondId, Ct);
        var secondReceipt = await Shipments.ReceiveAsync(engineer, secondId, Assert.Single(secondRead.Detail.Items).DeliveryItemId,
            Tag(secondRead), new("0.500", "0.000", [new("REJECTED", "0.500", null)]), Ct);
        Assert.Contains(secondReceipt.Detail.Items[0].Discrepancies, x => x.Type == "SHORTAGE" && x.AffectedQuantity == "1.500");
        Assert.Contains(secondReceipt.Detail.Items[0].Discrepancies, x => x.Type == "REJECTED" && x.AffectedQuantity == "0.500");
        var reconciled = Assert.Single(secondReceipt.Detail.Fulfillment);
        Assert.Equal(5m, ExactQuantity(reconciled.OrderedQuantity));
        Assert.Equal(5m, ExactQuantity(reconciled.ShippedQuantity));
        Assert.Equal(4.750m, ExactQuantity(reconciled.ReceivedQuantity));
        Assert.Equal(2m, ExactQuantity(reconciled.AcceptedQuantity));
        Assert.Equal(3m, ExactQuantity(reconciled.RemainingQuantity));
        Assert.Equal(3m, ExactQuantity(reconciled.AvailableToShip));

        var open = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var replacement = await Shipments.CreateAsync(supplier, orderId, Tag(open), Ship(itemId, "3.000"), Ct);
        Assert.Equal(0m, ExactQuantity(replacement.Detail.Fulfillment[0].AvailableToShip));
        Assert.Equal("5.000", (await Orders.DetailAsync(Actor(data.Buyer), false, orderId, Ct)).Items[0].OrderedQuantity);
        Assert.Equal("4.250", (await Shipments.DetailAsync(engineer, false, firstId, Ct)).Detail.Items[0].ReceivedQuantity);
    }

    [PostgresFact]
    public async Task Concurrent_shipment_reservations_and_duplicate_delivered_receipts_serialize_on_PO()
    {
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var itemId = Assert.Single(order.Items).PurchaseOrderItemId;
        var open = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var winner = await RaceOnOrderAsync(orderId,
            () => Shipments.CreateAsync(supplier, orderId, Tag(open), Ship(itemId, "4"), Ct),
            () => Shipments.CreateAsync(supplier, orderId, Tag(open), Ship(itemId, "4"), Ct));
        Assert.Single((await Shipments.ListAsync(supplier, true, 1, 25, Ct)).Data);
        var deliveryId = winner.Detail.Shipment.DeliveryId;
        await MarkDeliveredAsync(supplier, deliveryId);

        var receive = await Shipments.DetailAsync(engineer, false, deliveryId, Ct);
        var lineId = Assert.Single(receive.Detail.Items).DeliveryItemId;
        var confirmed = await RaceOnOrderAsync(orderId,
            () => Shipments.ReceiveAsync(engineer, deliveryId, lineId, Tag(receive), new("5", "4", []), Ct),
            () => Shipments.ReceiveAsync(engineer, deliveryId, lineId, Tag(receive), new("0", "0", []), Ct));
        Assert.NotNull(Assert.Single(confirmed.Detail.Items).ReceivedAt);
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.DeliveryItems.CountAsync(x => x.ReceivedAt != null, Ct));
        Assert.Equal(1, await db.DeliveryDiscrepancies.CountAsync(Ct));
        Assert.Equal(confirmed.Detail.Items[0].ReceivedQuantity,
            (await Shipments.DetailAsync(engineer, false, deliveryId, Ct)).Detail.Items[0].ReceivedQuantity);
    }

    [PostgresFact]
    public async Task Delivery_permissions_use_current_project_members_and_allow_existing_work_after_completion()
    {
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var unassigned = Actor(await data.Harness.UserAsync("Unassigned engineer", [RoleCodes.SiteEngineer]));
        var itemId = Assert.Single(order.Items).PurchaseOrderItemId;
        var current = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var prepared = await Shipments.CreateAsync(supplier, orderId, Tag(current), Ship(itemId, "1"), Ct);
        var id = prepared.Detail.Shipment.DeliveryId;
        var lineId = Assert.Single(prepared.Detail.Items).DeliveryItemId;

        await DeliveryErrorAsync(403, () => Shipments.ReceiveAsync(Actor(data.Manager), id, lineId, Tag(prepared), new("0", "0", []), Ct));
        await DeliveryErrorAsync(403, () => Shipments.ReceiveAsync(supplier, id, lineId, Tag(prepared), new("0", "0", []), Ct));
        await DeliveryErrorAsync(404, () => Shipments.ReceiveAsync(unassigned, id, lineId, Tag(prepared), new("0", "0", []), Ct));
        await DeliveryErrorAsync(404, () => Shipments.CreateAsync(Actor(data.Other), orderId, null, Ship(itemId, "1"), Ct));
        var tooEarly = await Shipments.DetailAsync(engineer, false, id, Ct);
        await DeliveryErrorAsync(409, () => Shipments.ReceiveAsync(engineer, id, lineId, Tag(tooEarly), new("1", "1", []), Ct),
            "DELIVERY_STATE_CONFLICT");

        await using var db = fixture.CreateContext();
        var project = await db.Projects.SingleAsync(x => x.Id == data.Issued.Detail.ProjectId, Ct);
        project.Complete();
        var profile = await db.Suppliers.SingleAsync(x => x.OrganizationId == supplier.OrganizationId, Ct);
        profile.Deactivate();
        await db.SaveChangesAsync(Ct);

        var closed = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        Assert.False(closed.Detail.CanCreate);
        await DeliveryErrorAsync(409, () => Shipments.CreateAsync(supplier, orderId, Tag(closed), Ship(itemId, "1"), Ct),
            "DELIVERY_PROJECT_INACTIVE");
        await MarkDeliveredAsync(supplier, id);
        var ready = await Shipments.DetailAsync(engineer, false, id, Ct);
        var recorded = await Shipments.ReceiveAsync(engineer, id, lineId, Tag(ready), new("1", "1", []), Ct);
        Assert.Equal("1", recorded.Detail.Items[0].AcceptedQuantity);
    }

    [PostgresFact]
    public async Task Delivery_HTTP_requires_auth_strong_versions_and_role_safe_projections()
    {
        var (data, order) = await SeedDeliveryAsync();
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var seller = factory.Client();
        using var engineer = factory.Client();
        using var manager = factory.Client();
        using var other = factory.Client();
        var orderId = order.Order.PurchaseOrderId;
        var itemId = Assert.Single(order.Items).PurchaseOrderItemId;
        var workspace = $"/api/v1/supplier/purchase-orders/{orderId}/deliveries";
        Assert.Equal(HttpStatusCode.Unauthorized, (await seller.GetAsync(workspace, Ct)).StatusCode);
        await data.Harness.BearerAsync(engineer, data.Engineer.Email);
        await data.Harness.BearerAsync(manager, data.Manager.Email);
        await data.Harness.BearerAsync(other, data.Other.Email);
        await ProjectApiHarness.CsrfAsync(seller);
        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Seller.Email, password = AuthenticationHarness.Password }, Ct)).StatusCode);
        seller.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var read = await seller.GetAsync(workspace, Ct);
        Assert.True(read.Headers.CacheControl?.NoStore);
        Assert.NotNull(read.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(workspace, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync(workspace, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await seller.PostAsJsonAsync(workspace, Ship(itemId, "2"), Ct)).StatusCode);
        await ProjectApiHarness.CsrfAsync(seller);
        Assert.Equal((HttpStatusCode)428, (await seller.PostAsJsonAsync(workspace, Ship(itemId, "2"), Ct)).StatusCode);

        seller.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", read.Headers.ETag!.Tag);
        using var created = await seller.PostAsJsonAsync(workspace, Ship(itemId, "2"), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        var body = await created.Content.ReadFromJsonAsync<ShipmentDetail>(Ct) ?? throw new InvalidOperationException();
        var id = body.Shipment.DeliveryId;
        var lineId = Assert.Single(body.Items).DeliveryItemId;
        var buyerPath = $"/api/v1/deliveries/{id}";
        Assert.Equal($"/api/v1/supplier/deliveries/{id}", created.Headers.Location!.OriginalString);
        await MarkDeliveredAsync(Actor(data.Seller), id);
        var receivePath = buyerPath + $"/items/{lineId}/receive";
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(receivePath, new ReceiptInput("2", "2", []), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seller.PostAsJsonAsync(receivePath, new ReceiptInput("2", "2", []), Ct)).StatusCode);
        using var allowed = await engineer.GetAsync(buyerPath, Ct);
        engineer.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", allowed.Headers.ETag!.Tag);
        using var receipt = await engineer.PostAsJsonAsync(receivePath,
            new ReceiptInput("3", "1", [new("DAMAGED", "1", "Internal photo description")]), Ct);
        Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
        var own = await seller.GetFromJsonAsync<JsonElement>(created.Headers.Location, Ct);
        var visible = Assert.Single(own.GetProperty("items").EnumerateArray());
        Assert.Equal("3", visible.GetProperty("receivedQuantity").GetString());
        Assert.Equal(JsonValueKind.Null, visible.GetProperty("receivedByUserId").ValueKind);
        Assert.Equal(JsonValueKind.Null, visible.GetProperty("receiverName").ValueKind);
        Assert.All(visible.GetProperty("discrepancies").EnumerateArray(), x => Assert.Equal(JsonValueKind.Null, x.GetProperty("description").ValueKind));
    }

    [PostgresFact]
    public async Task Delivery_migration_upgrades_populated_orders_and_refuses_to_drop_retained_shipments()
    {
        const string purchaseOrders = "20261128114642_AddPurchaseOrders";
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var id = order.Order.PurchaseOrderId;
        await using var db = fixture.CreateContext();
        var migrator = db.GetService<IMigrator>();
        await fixture.ClearNotificationsAsync();
        await migrator.MigrateAsync(purchaseOrders, Ct);
        try
        {
            Assert.Equal(order.Order, (await Orders.DetailAsync(supplier, true, id, Ct)).Order);
            await migrator.MigrateAsync(cancellationToken: Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
            Assert.False(db.Database.HasPendingModelChanges());
            var open = await Shipments.FulfillmentAsync(supplier, true, id, Ct);
            Assert.Empty(open.Detail.Shipments);
            var retained = await Shipments.CreateAsync(supplier, id, Tag(open), Ship(order.Items[0].PurchaseOrderItemId, "1"), Ct);
            var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(purchaseOrders, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
            Assert.Contains("retained shipment or receiving history", error.MessageText);
            Assert.Equal(retained.Revision, (await Shipments.DetailAsync(supplier, true, retained.Detail.Shipment.DeliveryId, Ct)).Revision);
        }
        finally { await migrator.MigrateAsync(cancellationToken: Ct); }
    }

    private async Task<(Scenario Data, OrderDetail Order)> SeedDeliveryAsync()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "5.000", "1.2345", "Net 30");
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var order = await Orders.IssueAsync(buyer, data.RfqId, Tag(comparison), Selection(Assert.Single(comparison.Detail.Offers), "5.000"), Ct);
        return (data, order);
    }

    private async Task<VersionedDelivery<ShipmentDetail>> MarkDeliveredAsync(RfqActor supplier, Guid deliveryId)
    {
        var detail = await Shipments.DetailAsync(supplier, true, deliveryId, Ct);
        var dispatched = await Shipments.UpdateAsync(supplier, deliveryId, Tag(detail), LogisticsAction.Dispatch, null, Ct);
        return await Shipments.UpdateAsync(supplier, deliveryId, Tag(dispatched), LogisticsAction.Arrival, null, Ct);
    }

    private async Task<T> RaceOnOrderAsync<T>(Guid id, Func<Task<T>> first, Func<Task<T>> second)
    {
        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await holder.Database.SqlQuery<Guid>($"""
            SELECT purchase_order_id AS "Value" FROM public.purchase_orders WHERE purchase_order_id = {id} FOR UPDATE
            """).ToListAsync(Ct);
        var commands = new[] { first(), second() };
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await using var observer = fixture.CreateContext();
            while (await observer.Database.SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock'
                    AND query LIKE '%FROM public.purchase_orders%FOR UPDATE%'
                """).SingleAsync(timeout.Token) != 2)
                await Task.Delay(25, timeout.Token);
        }
        finally { await transaction.CommitAsync(Ct); }

        var results = new List<T>();
        foreach (var command in commands)
        {
            try { results.Add(await command); }
            catch (DeliveryError error) { Assert.Equal(412, error.Status); }
        }
        return Assert.Single(results);
    }

    private static decimal ExactQuantity(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static ShipmentInput Ship(Guid id, string quantity) => new(null, [new(id, quantity)]);
    private static string Tag<T>(VersionedDelivery<T> view) => $"\"{view.Revision}\"";
    private static async Task DeliveryErrorAsync(int status, Func<Task> action, string? code = null)
    {
        var error = await Assert.ThrowsAsync<DeliveryError>(action);
        Assert.Equal(status, error.Status);
        if (code is not null) Assert.Equal(code, error.Code);
    }
}
