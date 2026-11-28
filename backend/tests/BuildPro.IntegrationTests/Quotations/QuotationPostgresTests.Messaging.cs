using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Messaging;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Messaging;
using BuildPro.Infrastructure.Messaging;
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
    private PostgresMessagingStore Chats => new(Clock, new ProjectTestContextFactory(fixture));

    [PostgresFact]
    public async Task Messaging_creates_fixed_project_threads_and_pages_literal_history_for_members_only()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var engineer = Actor(data.Engineer);
        var manager = Actor(data.Manager);
        var project = data.Issued.Detail.ProjectId;
        var context = new ContextInput("PROJECT", project);
        var eligible = await Chats.RecipientsAsync(buyer, context, 1, 1, Ct);
        Assert.Equal(2, eligible.Page.TotalItems);
        Assert.Single(eligible.Data);
        Assert.DoesNotContain((await Chats.RecipientsAsync(buyer, context, 1, 25, Ct)).Data, p => p.SupplierOrganizationId != null);
        await ChatErrorAsync(403, () => Chats.RecipientsAsync(Actor(data.Seller), context, 1, 25, Ct));
        await ChatErrorAsync(404, () => Chats.RecipientsAsync(Actor(data.ForeignBuyer), context, 1, 25, Ct));
        await ChatErrorAsync(404, () => Chats.RecipientsAsync(Actor(data.NonMember), context, 1, 25, Ct));
        await ChatErrorAsync(422, () => Chats.CreateAsync(buyer, new("PROJECT", project, [data.Seller.Id]), Ct));
        await ChatErrorAsync(422, () => Chats.CreateAsync(buyer, new("PROJECT", project, [data.Engineer.Id, data.Engineer.Id]), Ct));
        await ChatErrorAsync(422, () => Chats.CreateAsync(buyer, new("PROJECT", project, [data.Buyer.Id]), Ct));
        await ChatErrorAsync(404, () => Chats.CreateAsync(buyer, new("RFQ", project, [data.Manager.Id]), Ct));

        var created = await Chats.CreateAsync(buyer, new("PROJECT", project, [data.Engineer.Id]), Ct);
        var id = created.ConversationId;
        Assert.Equal(project, created.Context.ResourceId);
        Assert.Equal(2, created.Participants.Count);
        Assert.Equal(id, Assert.Single((await Chats.ListAsync(engineer, 1, 1, Ct)).Data).ConversationId);
        Assert.Empty((await Chats.ListAsync(manager, 1, 25, Ct)).Data); // Manager can open the Project.
        await ChatErrorAsync(404, () => Chats.HistoryAsync(manager, id, null, 25, Ct));
        await ChatErrorAsync(404, () => Chats.SendAsync(manager, id, "uninvited manager", Ct));
        await ChatErrorAsync(422, () => Chats.SendAsync(buyer, id, new string('x', 2001), Ct));
        await ChatErrorAsync(422, () => Chats.SendAsync(buyer, id, " \n ", Ct));

        var first = await Chats.SendAsync(buyer, id, "  <b>literal</b>\nLine two  ", Ct);
        var second = await Chats.SendAsync(engineer, id, "Received.", Ct);
        Assert.Equal("<b>literal</b>\nLine two", first.Content);
        Assert.Equal(data.Engineer.Id, second.SenderUserId);
        Assert.Equal(DateTimeKind.Utc, second.SentAt.Kind);
        var page = await Chats.HistoryAsync(buyer, id, null, 1, Ct);
        Assert.Equal(second.MessageId, Assert.Single(page.Messages).MessageId);
        Assert.Equal(second.MessageId, page.BeforeMessageId);
        var older = await Chats.HistoryAsync(buyer, id, page.BeforeMessageId, 1, Ct);
        Assert.Equal(first.MessageId, Assert.Single(older.Messages).MessageId);
        Assert.Null(older.BeforeMessageId);

        var another = await Chats.CreateAsync(buyer, new("PROJECT", project, [data.Manager.Id]), Ct);
        await ChatErrorAsync(404, () => Chats.HistoryAsync(buyer, another.ConversationId, first.MessageId, 25, Ct));
        Assert.Equal(2, (await Chats.ListAsync(buyer, 1, 1, Ct)).Page.TotalItems);
    }

    [PostgresFact]
    public async Task Messaging_Rfq_invitation_revocation_hides_history_and_rechecks_waiting_sender()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var supplier = Actor(data.Seller);
        var other = Actor(data.Other);
        var context = new ContextInput("RFQ", data.RfqId);
        var recipients = await Chats.RecipientsAsync(buyer, context, 1, 25, Ct);
        Assert.Contains(recipients.Data, user => user.UserId == data.Seller.Id);
        Assert.Contains(recipients.Data, user => user.UserId == data.Other.Id);
        Assert.DoesNotContain(recipients.Data, user => user.UserId == data.Engineer.Id || user.UserId == data.Outsider.Id);
        await ChatErrorAsync(422, () => Chats.CreateAsync(buyer, new("RFQ", data.RfqId, [data.Seller.Id, data.Other.Id]), Ct));
        await ChatErrorAsync(403, () => Chats.CreateAsync(supplier, new("RFQ", data.RfqId, [data.Buyer.Id]), Ct));

        var thread = await Chats.CreateAsync(buyer, new("RFQ", data.RfqId, [data.Seller.Id]), Ct);
        await Chats.SendAsync(supplier, thread.ConversationId, "Authorized reply", Ct);
        await ChatErrorAsync(404, () => Chats.HistoryAsync(other, thread.ConversationId, null, 25, Ct));
        Assert.Single((await Chats.HistoryAsync(supplier, thread.ConversationId, null, 25, Ct)).Messages);

        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await HoldAsync(holder, data.RfqId);
        var cancel = Rfqs.CancelAsync(buyer, data.RfqId, Tag(data.Issued), Ct);
        Task<MessageView>? waiting = null;
        try
        {
            await WaitersAsync(1);
            waiting = Chats.SendAsync(supplier, thread.ConversationId, "After revocation", Ct);
            await WaitersAsync(2);
        }
        finally { await transaction.CommitAsync(Ct); }
        Assert.Equal("CANCELLED", (await cancel).Detail.Status);
        await ChatErrorAsync(404, () => waiting!);
        await ChatErrorAsync(404, () => Chats.HistoryAsync(supplier, thread.ConversationId, null, 25, Ct));
        Assert.Empty((await Chats.ListAsync(supplier, 1, 25, Ct)).Data);
        Assert.Equal("Authorized reply", Assert.Single((await Chats.HistoryAsync(buyer, thread.ConversationId, null, 25, Ct)).Messages).Content);
    }

    [PostgresFact]
    public async Task Messaging_PO_and_delivery_contexts_follow_owner_and_assigned_roles()
    {
        var (data, order) = await SeedDeliveryAsync();
        var buyer = Actor(data.Buyer);
        var engineer = Actor(data.Engineer);
        var supplier = Actor(data.Seller);
        var orderId = order.Order.PurchaseOrderId;
        var fulfillment = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var shipment = await Shipments.CreateAsync(supplier, orderId, Tag(fulfillment), Ship(order.Items[0].PurchaseOrderItemId, "1"), Ct);
        var shipmentId = shipment.Detail.Shipment.DeliveryId;
        await ChatErrorAsync(403, () => Chats.RecipientsAsync(engineer, new("PO", orderId), 1, 25, Ct));
        var recipients = await Chats.RecipientsAsync(buyer, new("PO", orderId), 1, 25, Ct);
        Assert.Contains(recipients.Data, x => x.UserId == data.Seller.Id);
        Assert.DoesNotContain(recipients.Data, x => x.UserId == data.Engineer.Id || x.UserId == data.Other.Id);
        await ChatErrorAsync(422, () => Chats.CreateAsync(buyer, new("PO", orderId, [data.Other.Id]), Ct));
        var po = await Chats.CreateAsync(buyer, new("PO", orderId, [data.Seller.Id]), Ct);
        var delivery = await Chats.CreateAsync(engineer, new("DELIVERY", shipmentId, [data.Seller.Id, data.Manager.Id]), Ct);
        await using (var db = fixture.CreateContext())
        {
            var profile = await db.Suppliers.SingleAsync(x => x.OrganizationId == supplier.OrganizationId, Ct);
            profile.Deactivate();
            await db.SaveChangesAsync(Ct);
        }
        Assert.Equal(2, (await Chats.ListAsync(supplier, 1, 25, Ct)).Data.Count);
        Assert.Equal(po.Context.Title, delivery.Context.Title);
        await Chats.SendAsync(supplier, delivery.ConversationId, "Dispatch update", Ct);
        Assert.Equal("Dispatch update", Assert.Single((await Chats.HistoryAsync(engineer, delivery.ConversationId, null, 25, Ct)).Messages).Content);
        await ChatErrorAsync(404, () => Chats.HistoryAsync(Actor(data.Other), delivery.ConversationId, null, 25, Ct));
        await ChatErrorAsync(404, () => Chats.HistoryAsync(engineer, po.ConversationId, null, 25, Ct));
    }

    [PostgresFact]
    public async Task Messaging_HTTP_guards_CSRF_sender_spoofing_nonparticipants_and_logged_out_sessions()
    {
        var data = await SeedAsync();
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var buyer = factory.Client();
        using var seller = factory.Client();
        using var other = factory.Client();
        using var anonymous = factory.Client();
        await data.Harness.BearerAsync(seller, data.Seller.Email);
        await data.Harness.BearerAsync(other, data.Other.Email);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/conversations", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await seller.GetAsync($"/api/v1/conversation-contexts/RFQ/{data.RfqId}/recipients", Ct)).StatusCode);

        await ProjectApiHarness.CsrfAsync(buyer);
        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Buyer.Email, password = AuthenticationHarness.Password }, Ct)).StatusCode);
        buyer.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var input = new NewConversationInput("RFQ", data.RfqId, [data.Seller.Id]);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync("/api/v1/conversations", input, Ct)).StatusCode);
        await ProjectApiHarness.CsrfAsync(buyer);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync("/api/v1/conversations",
            new { input.ContextType, input.ResourceId, input.ParticipantIds, projectId = Guid.NewGuid() }, Ct)).StatusCode);
        using var response = await buyer.PostAsJsonAsync("/api/v1/conversations", input, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var location = response.Headers.Location!.OriginalString;
        var send = location + "/messages";

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(location, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(send, new { content = "denied" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await seller.PostAsJsonAsync(send,
            new { content = "spoof", senderUserId = data.Manager.Id }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsJsonAsync(send, new { content = "Reply" }, Ct)).StatusCode);
        using var history = await buyer.GetAsync(location, Ct);
        Assert.True(history.Headers.CacheControl?.NoStore);
        var json = await history.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var message = Assert.Single(json.GetProperty("messages").EnumerateArray());
        Assert.Equal(data.Seller.Id, message.GetProperty("senderUserId").GetGuid());
        Assert.Equal("Reply", message.GetProperty("content").GetString());
        using var logout = await seller.PostAsync("/api/v1/auth/logout", null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await seller.GetAsync(location, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await seller.PostAsJsonAsync(send, new { content = "after logout" }, Ct)).StatusCode);
    }

    [PostgresFact]
    public async Task Messaging_migration_upgrades_existing_delivery_and_guards_history_on_downgrade()
    {
        const string predecessor = "20261128142336_AddDeliveryReceiving";
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var plan = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var shipment = await Shipments.CreateAsync(supplier, orderId, Tag(plan), Ship(order.Items[0].PurchaseOrderItemId, "1"), Ct);
        var id = shipment.Detail.Shipment.DeliveryId;
        await using var db = fixture.CreateContext();
        var migrator = db.GetService<IMigrator>();
        await fixture.ClearNotificationsAsync();
        await migrator.MigrateAsync(predecessor, Ct);
        try
        {
            Assert.Equal(shipment.Revision, (await Shipments.DetailAsync(supplier, true, id, Ct)).Revision);
            await migrator.MigrateAsync(cancellationToken: Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
            Assert.False(db.Database.HasPendingModelChanges());
            var created = await Chats.CreateAsync(engineer, new("DELIVERY", id, [data.Seller.Id]), Ct);
            var message = await Chats.SendAsync(supplier, created.ConversationId, "History guard", Ct);
            await fixture.ClearNotificationsAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(predecessor, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
            Assert.Contains("retained conversation history", error.MessageText);
            Assert.Equal(message, Assert.Single((await Chats.HistoryAsync(engineer, created.ConversationId, null, 25, Ct)).Messages));
        }
        finally { await migrator.MigrateAsync(cancellationToken: Ct); }
    }

    private static async Task ChatErrorAsync(int status, Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<MessagingError>(action);
        Assert.Equal(status, error.Status);
    }
}
