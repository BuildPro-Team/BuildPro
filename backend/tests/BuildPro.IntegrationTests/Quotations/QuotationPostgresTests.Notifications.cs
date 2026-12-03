using System.Net;
using System.Net.Http.Json;
using BuildPro.Application.Deliveries;
using BuildPro.Application.Notifications;
using BuildPro.Application.Messaging;
using BuildPro.Domain.Notifications;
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
    private const string Inbox = "/api/v1/notifications";

    [PostgresFact]
    public async Task Notification_recipients_follow_invitation_quotation_order_and_receipt_scope()
    {
        var (data, order) = await SeedDeliveryAsync();
        var seller = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var plan = await Shipments.FulfillmentAsync(seller, true, orderId, Ct);
        var shipment = await Shipments.CreateAsync(seller, orderId, Tag(plan), Ship(order.Items[0].PurchaseOrderItemId, "1"), Ct);
        var deliveryId = shipment.Detail.Shipment.DeliveryId;
        await DeliveryErrorAsync(409, () => Shipments.UpdateAsync(seller, deliveryId, Tag(shipment), LogisticsAction.Arrival, null, Ct));
        Assert.Empty(await Recipients(NotificationType.DeliveryArrived));
        var delivered = await MarkDeliveredAsync(seller, deliveryId);
        var lineId = Assert.Single(delivered.Detail.Items).DeliveryItemId;
        var receiving = await Shipments.DetailAsync(engineer, false, deliveryId, Ct);
        var receipt = await Shipments.ReceiveAsync(engineer, deliveryId, lineId, Tag(receiving), new("1", "1", []), Ct);
        await DeliveryErrorAsync(409, () => Shipments.ReceiveAsync(engineer, deliveryId, lineId, Tag(receipt), new("1", "1", []), Ct));

        Assert.Equal(Sorted(data.Seller.Id, data.Other.Id), await Recipients(NotificationType.RfqInvitation));
        Assert.Equal([data.Buyer.Id], await Recipients(NotificationType.QuotationSubmitted));
        Assert.Equal([data.Seller.Id], await Recipients(NotificationType.PurchaseOrderIssued));
        var shipmentRecipients = Sorted(data.Buyer.Id, data.Manager.Id, data.Engineer.Id);
        Assert.Equal(shipmentRecipients, await Recipients(NotificationType.DeliveryDispatched));
        Assert.Equal(shipmentRecipients, await Recipients(NotificationType.DeliveryArrived));
        Assert.Equal(Sorted(data.Buyer.Id, data.Manager.Id, data.Seller.Id), await Recipients(NotificationType.DeliveryReceiptConfirmed));
    }

    [PostgresFact]
    public async Task Notification_http_ownership_count_cursor_csrf_and_revoked_destination()
    {
        var data = await SeedAsync();
        using var factory = new ProjectApiFactory(data.Harness.Auth, "Development");
        using var browser = factory.Client();
        using var other = factory.Client();
        using var anonymous = factory.Client();
        using var denied = await anonymous.GetAsync(Inbox, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.True(denied.Headers.CacheControl?.NoStore);
        await data.Harness.BearerAsync(other, data.Other.Email);
        await ProjectApiHarness.CsrfAsync(browser);
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Seller.Email, password = AuthenticationHarness.Password }, Ct)).StatusCode);
        browser.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        var thread = await Chats.CreateAsync(Actor(data.Buyer), new("RFQ", data.RfqId, [data.Seller.Id]), Ct);
        await Chats.SendAsync(Actor(data.Buyer), thread.ConversationId, "Private message contents", Ct);
        var page = await browser.GetFromJsonAsync<NotificationPage>(Inbox + "?limit=1&isRead=false", Ct);
        var item = Assert.Single(page!.Data);
        Assert.Equal("NewMessage", item.NotificationType);
        Assert.Equal("You received a new message.", item.Content);
        Assert.False(item.IsRead);
        Assert.Equal(item.NotificationId, page.NextCursor);
        Assert.Equal(2, (await browser.GetFromJsonAsync<UnreadNotifications>(Inbox + "/unread-count", Ct))!.Count);
        var open = Inbox + $"/{item.NotificationId}/destination";
        var read = Inbox + $"/{item.NotificationId}/mark-read";
        Assert.Equal(new NotificationDestination("CONVERSATION", thread.ConversationId),
            await browser.GetFromJsonAsync<NotificationDestination>(open, Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(open, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync(read, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync(Inbox + $"?cursor={page.NextCursor}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await other.PostAsJsonAsync(Inbox, new { recipientUserId = data.Seller.Id }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync(read, null, Ct)).StatusCode);
        await ProjectApiHarness.CsrfAsync(browser);
        for (var i = 0; i < 2; i++)
        {
            using var marked = await browser.PostAsync(read, null, Ct);
            Assert.Equal(HttpStatusCode.NoContent, marked.StatusCode);
            Assert.True(marked.Headers.CacheControl?.NoStore);
        }
        Assert.Equal(1, (await browser.GetFromJsonAsync<UnreadNotifications>(Inbox + "/unread-count", Ct))!.Count);
        var older = await browser.GetFromJsonAsync<NotificationPage>(Inbox + $"?cursor={page.NextCursor}&isRead=false", Ct);
        Assert.Equal("RfqInvitation", Assert.Single(older!.Data).NotificationType);
        Assert.Null(older.NextCursor);

        await Rfqs.CancelAsync(Actor(data.Buyer), data.RfqId, Tag(data.Issued), Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync(open, Ct)).StatusCode);
        var retained = await browser.GetFromJsonAsync<NotificationPage>(Inbox + "?isRead=true", Ct);
        Assert.Equal(item.NotificationId, Assert.Single(retained!.Data).NotificationId);
        var rfqOpen = Inbox + $"/{older.Data[0].NotificationId}/destination";
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync(rfqOpen, Ct)).StatusCode);
    }

    [PostgresFact]
    public async Task Notification_message_retry_is_concurrent_safe_and_notification_failure_rolls_back_send()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var seller = Actor(data.Seller);
        var thread = await Chats.CreateAsync(buyer, new("RFQ", data.RfqId, [data.Seller.Id]), Ct);
        var id = thread.ConversationId;
        var retry = Guid.NewGuid();

        await using (var db = fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE notification_links ADD CONSTRAINT ck_test_notification_rollback
                CHECK (resource_type <> 'CONVERSATION')
                """, Ct);
            try
            {
                var error = await Assert.ThrowsAsync<DbUpdateException>(() => Chats.SendAsync(buyer, id, "Try once", Ct, retry));
                var postgres = Assert.IsType<PostgresException>(error.InnerException);
                Assert.Equal(PostgresErrorCodes.CheckViolation, postgres.SqlState);
                Assert.Equal("ck_test_notification_rollback", postgres.ConstraintName);
                Assert.Empty((await Chats.HistoryAsync(buyer, id, null, 25, Ct)).Messages);
                Assert.Empty(await Recipients(NotificationType.NewMessage));
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE notification_links DROP CONSTRAINT ck_test_notification_rollback", Ct);
            }
        }

        var responses = await Task.WhenAll(Chats.SendAsync(buyer, id, "Try once", Ct, retry),
            Chats.SendAsync(buyer, id, " Try once ", Ct, retry));
        Assert.Equal(responses[0], responses[1]);
        await ChatErrorAsync(409, () => Chats.SendAsync(buyer, id, "Changed", Ct, retry));
        Assert.Single((await Chats.HistoryAsync(buyer, id, null, 25, Ct)).Messages);
        Assert.Equal([data.Seller.Id], await Recipients(NotificationType.NewMessage));
        var reply = await Chats.SendAsync(seller, id, "Reply", Ct, retry);
        Assert.NotEqual(responses[0].MessageId, reply.MessageId);
        Assert.Equal(Sorted(data.Buyer.Id, data.Seller.Id), await Recipients(NotificationType.NewMessage));
    }

    [PostgresFact]
    public async Task Notification_send_skips_a_fixed_participant_who_lost_current_project_access()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var projectId = data.Issued.Detail.ProjectId;
        var thread = await Chats.CreateAsync(buyer, new("PROJECT", projectId, [data.Engineer.Id]), Ct);
        await Chats.SendAsync(buyer, thread.ConversationId, "Before reassignment", Ct);
        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.Include(p => p.Members).SingleAsync(p => p.Id == projectId, Ct);
            db.ProjectMembers.Remove(project.RemoveMember(data.Engineer.Id));
            await db.SaveChangesAsync(Ct);
        }
        await Chats.SendAsync(buyer, thread.ConversationId, "After reassignment", Ct);
        Assert.Equal([data.Engineer.Id], await Recipients(NotificationType.NewMessage));
        await ChatErrorAsync(404, () => Chats.HistoryAsync(Actor(data.Engineer), thread.ConversationId, null, 25, Ct));
    }

    [PostgresFact]
    public async Task Notification_migration_preserves_messaging_history_and_refuses_retained_inbox_rollback()
    {
        const string predecessor = "20261128150016_AddMessaging";
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var thread = await Chats.CreateAsync(buyer, new("PROJECT", data.Issued.Detail.ProjectId, [data.Engineer.Id]), Ct);
        var earlier = await Chats.SendAsync(buyer, thread.ConversationId, "Preserve this", Ct);

        await using var db = fixture.CreateContext();
        var migrations = db.Database.GetMigrations();
        Assert.Contains(predecessor, migrations);
        var migrator = db.GetService<IMigrator>();
        await fixture.ClearNotificationsAsync();
        await migrator.MigrateAsync(predecessor, Ct);
        Assert.Equal(earlier, Assert.Single((await Chats.HistoryAsync(buyer, thread.ConversationId, null, 25, Ct)).Messages));
        await migrator.MigrateAsync(cancellationToken: Ct);
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await Recipients(NotificationType.NewMessage));
        await Chats.SendAsync(buyer, thread.ConversationId, "After upgrade", Ct);
        try
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(predecessor, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
            Assert.Contains("retained notification history", error.MessageText);
            Assert.Equal([data.Engineer.Id], await Recipients(NotificationType.NewMessage));
        }
        finally { await migrator.MigrateAsync(cancellationToken: Ct); }
    }

    private async Task<Guid[]> Recipients(NotificationType type)
    {
        await using var db = fixture.CreateContext();
        var ids = await db.Set<Notification>().Where(n => n.Type == type).Select(n => n.RecipientUserId).ToArrayAsync(Ct);
        return Sorted(ids);
    }

    private static Guid[] Sorted(params Guid[] ids) => ids.Order().ToArray();
}
