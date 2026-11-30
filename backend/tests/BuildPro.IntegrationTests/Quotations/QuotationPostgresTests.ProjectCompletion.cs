using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Deliveries;
using BuildPro.Application.Projects;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Deliveries;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.PurchaseOrders;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BuildPro.IntegrationTests.Quotations;

public sealed partial class QuotationPostgresTests
{
    private const string UnfulfilledOrders = "PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS";

    [PostgresFact]
    public async Task Project_completion_requires_confirmed_accepted_receipts_and_preserves_rejected_state()
    {
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var orderId = order.Order.PurchaseOrderId;
        var itemId = Assert.Single(order.Items).PurchaseOrderItemId;
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var manager = factory.Client();
        using var wrongRole = factory.Client();
        using var foreignManager = factory.Client();
        var foreign = await data.Harness.UserAsync("Foreign manager", [RoleCodes.Manager],
            await data.Harness.OrganizationAsync());
        await data.Harness.BearerAsync(manager, data.Manager.Email);
        await data.Harness.BearerAsync(wrongRole, data.Engineer.Email);
        await data.Harness.BearerAsync(foreignManager, foreign.Email);
        var path = $"/api/v1/projects/{data.Issued.Detail.ProjectId}";
        using var before = await manager.GetAsync(path, Ct);
        var tag = before.Headers.ETag!.Tag;
        var body = new { expectedProjectRevision = tag.Trim('"') };

        await AssertCompletionErrorAsync(wrongRole, path, body, HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await AssertCompletionErrorAsync(foreignManager, path, body, HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
        await AssertCompletionErrorAsync(manager, path, new { expectedProjectRevision = "p-v1." + new string('A', 43) },
            HttpStatusCode.Conflict, "PROJECT_VERSION_CONFLICT");
        await AssertStillActiveAsync(); // Issued without a receipt.

        using var createdTask = await manager.PostAsJsonAsync(path + "/tasks",
            new { title = "Inspect materials", assignedToUserId = data.Engineer.Id }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdTask.StatusCode);
        var task = await createdTask.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var taskPath = $"/api/v1/tasks/{task.GetProperty("taskId").GetGuid()}";
        await AssertCompletionErrorAsync(manager, path, body, HttpStatusCode.Conflict, "PROJECT_HAS_UNFINISHED_TASKS");
        using var start = new HttpRequestMessage(HttpMethod.Post, taskPath + "/start");
        start.Headers.IfMatch.Add(createdTask.Headers.ETag!);
        using var started = await manager.SendAsync(start, Ct);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var finish = new HttpRequestMessage(HttpMethod.Post, taskPath + "/complete");
        finish.Headers.IfMatch.Add(started.Headers.ETag!);
        using var finished = await manager.SendAsync(finish, Ct);
        Assert.Equal(HttpStatusCode.OK, finished.StatusCode);

        var workspace = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var first = await Shipments.CreateAsync(supplier, orderId, Tag(workspace), Ship(itemId, "5"), Ct);
        var shipmentId = first.Detail.Shipment.DeliveryId;
        var dispatched = await Shipments.UpdateAsync(supplier, shipmentId, Tag(first), LogisticsAction.Dispatch, null, Ct);
        await AssertStillActiveAsync();
        await Shipments.UpdateAsync(supplier, shipmentId, Tag(dispatched), LogisticsAction.Arrival, null, Ct);
        await AssertStillActiveAsync();

        var receiving = await Shipments.DetailAsync(engineer, false, shipmentId, Ct);
        var partial = await Shipments.ReceiveAsync(engineer, shipmentId, Assert.Single(receiving.Detail.Items).DeliveryItemId,
            Tag(receiving), new("5", "2.001", [new("DAMAGED", "1.001", null), new("REJECTED", "1.998", null)]), Ct);
        Assert.Equal("2.999", Assert.Single(partial.Detail.Fulfillment).RemainingQuantity);
        await using var db = fixture.CreateContext();
        var writesBefore = await CompletionSideEffectsAsync(db);
        await AssertStillActiveAsync();
        Assert.Equal(writesBefore, await CompletionSideEffectsAsync(db));
        using var taskAfter = await manager.GetAsync(taskPath, Ct);
        Assert.Equal(finished.Headers.ETag, taskAfter.Headers.ETag);
        Assert.Equal(partial.Revision, (await Shipments.DetailAsync(engineer, false, shipmentId, Ct)).Revision);

        await ReceiveProjectOrderItemAsync(supplier, engineer, orderId, itemId, "2.999");
        using var completed = await manager.PostAsJsonAsync(path + "/complete", body, Ct);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.NotEqual(tag, completed.Headers.ETag!.Tag);
        Assert.Equal("COMPLETED", (await completed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("status").GetString());
        var closed = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        await DeliveryErrorAsync(409, () => Shipments.CreateAsync(supplier, orderId, Tag(closed), Ship(itemId, "0.001"), Ct),
            "DELIVERY_PROJECT_INACTIVE");

        async Task AssertStillActiveAsync()
        {
            await AssertCompletionErrorAsync(manager, path, body, HttpStatusCode.Conflict, UnfulfilledOrders);
            using var current = await manager.GetAsync(path, Ct);
            Assert.Equal(tag, current.Headers.ETag!.Tag);
            Assert.Equal("ACTIVE", (await current.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("status").GetString());
        }
    }

    [PostgresFact]
    public async Task Project_completion_checks_each_item_in_each_order_and_only_the_target_project()
    {
        var data = await SeedAsync();
        var supplier = Actor(data.Seller);
        var buyer = Actor(data.Buyer);
        var draft = await Store.CreateAsync(supplier, data.RfqId, new("ILS", null, data.Issued.Detail.Items
            .Select(item => new QuotationLineInput(item.RfqItemId, "2", "1", null)).ToArray()), Ct);
        await Store.SubmitAsync(supplier, draft.Detail.QuotationId, Tag(draft), Ct);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var offer = Assert.Single(comparison.Detail.Offers);
        var first = await Orders.IssueAsync(buyer, data.RfqId, Tag(comparison), new(offer.QuotationId,
            offer.Items.Select(item => new OrderLineInput(item.QuotationItemId, "1")).ToArray()), Ct);
        Assert.Equal(2, first.Items.Count);
        var otherSupplier = Actor(data.Other);
        await SubmitOfferAsync(data, otherSupplier, "1", "1", null);
        comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var second = await Orders.IssueAsync(buyer, data.RfqId, Tag(comparison),
            Selection(Assert.Single(comparison.Detail.Offers), "1"), Ct);

        var actor = new ProjectActor(data.Manager.Id, data.Manager.OrganizationId);
        var projectId = data.Issued.Detail.ProjectId;
        var revision = await CompletionRevisionAsync(actor, projectId);
        var projects = new PostgresProjectStore(new ProjectTestContextFactory(fixture), Clock);
        var unrelated = (await projects.CreateAsync(actor, "Project with no procurement", Ct)).Value!.Project;
        Assert.True((await projects.CompleteAsync(actor, unrelated.Value.ProjectId, unrelated.Revision, Ct)).IsSuccess);

        // One pending item in the first order still blocks after the second order is fulfilled.
        await ReceiveProjectOrderItemAsync(otherSupplier, Actor(data.Engineer), second.Order.PurchaseOrderId,
            Assert.Single(second.Items).PurchaseOrderItemId, "1");
        await ReceiveProjectOrderItemAsync(supplier, Actor(data.Engineer), first.Order.PurchaseOrderId, first.Items[0].PurchaseOrderItemId, "1");
        Assert.Equal(ProjectFailure.UnfulfilledPurchaseOrders, (await projects.CompleteAsync(actor, projectId, revision, Ct)).Failure);
        await ReceiveProjectOrderItemAsync(supplier, Actor(data.Engineer), first.Order.PurchaseOrderId, first.Items[1].PurchaseOrderItemId, "1");
        Assert.True((await projects.CompleteAsync(actor, projectId, revision, Ct)).IsSuccess);
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Project_completion_serializes_with_purchase_order_issuance(bool issuanceFirst)
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "2", "1", null);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var input = Selection(Assert.Single(comparison.Detail.Offers), "2");
        var actor = new ProjectActor(data.Manager.Id, data.Manager.OrganizationId);
        var id = data.Issued.Detail.ProjectId;
        var revision = await CompletionRevisionAsync(actor, id);
        var gate = new ProjectLockGate();
        var held = new ProjectTestContextFactory(fixture, gate);
        var ordinary = new ProjectTestContextFactory(fixture);
        var orders = new PostgresPurchaseOrderStore(Clock, issuanceFirst ? held : ordinary);
        var projects = new PostgresProjectStore(issuanceFirst ? ordinary : held, Clock);

        Task<OrderDetail> Issue() => orders.IssueAsync(buyer, data.RfqId, Tag(comparison), input, Ct);
        Task<ProjectResult> Complete() => projects.CompleteAsync(actor, id, revision, Ct);
        var (issue, completion) = await RaceProjectWritersAsync(gate, issuanceFirst, Issue, Complete);

        if (issuanceFirst)
        {
            Assert.Equal("ISSUED", (await issue).Order.Status);
            Assert.Equal(ProjectFailure.UnfulfilledPurchaseOrders, (await completion).Failure);
        }
        else
        {
            Assert.True((await completion).IsSuccess);
            await OrderError(409, () => issue, "PO_STATE_CONFLICT");
        }
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Project_completion_serializes_with_final_receipt_confirmation(bool receiptFirst)
    {
        var (data, order) = await SeedDeliveryAsync();
        var supplier = Actor(data.Seller);
        var engineer = Actor(data.Engineer);
        var actor = new ProjectActor(data.Manager.Id, data.Manager.OrganizationId);
        var id = data.Issued.Detail.ProjectId;
        var orderId = order.Order.PurchaseOrderId;
        var revision = await CompletionRevisionAsync(actor, id);
        var workspace = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var shipment = await Shipments.CreateAsync(supplier, orderId, Tag(workspace),
            Ship(Assert.Single(order.Items).PurchaseOrderItemId, "5"), Ct);
        var shipmentId = shipment.Detail.Shipment.DeliveryId;
        await MarkDeliveredAsync(supplier, shipmentId);
        var unconfirmed = await Shipments.DetailAsync(engineer, false, shipmentId, Ct);
        var gate = new ProjectLockGate();
        var held = new ProjectTestContextFactory(fixture, gate);
        var ordinary = new ProjectTestContextFactory(fixture);
        var delivery = new PostgresDeliveryStore(Clock, receiptFirst ? held : ordinary);
        var projects = new PostgresProjectStore(receiptFirst ? ordinary : held, Clock);

        Task<VersionedDelivery<ShipmentDetail>> Receive() => delivery.ReceiveAsync(engineer, shipmentId,
            Assert.Single(unconfirmed.Detail.Items).DeliveryItemId, Tag(unconfirmed), new("5", "5", []), Ct);
        Task<ProjectResult> Complete() => projects.CompleteAsync(actor, id, revision, Ct);
        var (receipt, completion) = await RaceProjectWritersAsync(gate, receiptFirst, Receive, Complete);

        Assert.Equal(0m, ExactQuantity(Assert.Single((await receipt).Detail.Fulfillment).RemainingQuantity));
        var result = await completion;
        if (receiptFirst) Assert.True(result.IsSuccess);
        else
        {
            Assert.Equal(ProjectFailure.UnfulfilledPurchaseOrders, result.Failure);
            Assert.True((await Complete()).IsSuccess);
        }
    }

    private async Task<string> CompletionRevisionAsync(ProjectActor actor, Guid projectId) =>
        (await new PostgresProjectQueries(new ProjectTestContextFactory(fixture)).DetailAsync(actor, projectId, Ct)).Value!.Revision;

    private async Task ReceiveProjectOrderItemAsync(RfqActor supplier, RfqActor engineer, Guid orderId, Guid itemId, string amount)
    {
        var workspace = await Shipments.FulfillmentAsync(supplier, true, orderId, Ct);
        var shipment = await Shipments.CreateAsync(supplier, orderId, Tag(workspace), Ship(itemId, amount), Ct);
        var id = shipment.Detail.Shipment.DeliveryId;
        await MarkDeliveredAsync(supplier, id);
        var receiving = await Shipments.DetailAsync(engineer, false, id, Ct);
        await Shipments.ReceiveAsync(engineer, id, Assert.Single(receiving.Detail.Items).DeliveryItemId,
            Tag(receiving), new(amount, amount, []), Ct);
    }

    private static async Task AssertCompletionErrorAsync(HttpClient client, string projectPath, object body,
        HttpStatusCode status, string code)
    {
        using var response = await client.PostAsJsonAsync(projectPath + "/complete", body, Ct);
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(problem.TryGetProperty("detail", out _));
    }

    private static async Task<(int Orders, int Items, int Shipments, int Receipts, int Notifications)> CompletionSideEffectsAsync(
        BuildProDbContext db) =>
        (await db.PurchaseOrders.CountAsync(Ct), await db.PurchaseOrderItems.CountAsync(Ct),
            await db.Deliveries.CountAsync(Ct), await db.DeliveryItems.CountAsync(item => item.ReceivedAt != null, Ct),
            await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM notifications").SingleAsync(Ct));

    private async Task<(Task<T> Writer, Task<ProjectResult> Completion)> RaceProjectWritersAsync<T>(
        ProjectLockGate gate, bool writerFirst, Func<Task<T>> write, Func<Task<ProjectResult>> complete)
    {
        Task<T>? writer = writerFirst ? write() : null;
        var completion = writerFirst ? null : complete();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            var blocker = await gate.Locked.Task.WaitAsync(timeout.Token);
            writer ??= write();
            completion ??= complete();
            await using var observer = fixture.CreateContext();
            while (!await observer.Database.SqlQuery<bool>($"""
                SELECT EXISTS (
                    SELECT 1 FROM pg_stat_activity
                    WHERE datname = current_database() AND query LIKE '%SELECT project_id AS%FROM%projects%'
                      AND {blocker} = ANY(pg_blocking_pids(pid))
                ) AS "Value"
                """).SingleAsync(timeout.Token))
                await Task.Delay(25, timeout.Token);
        }
        finally { gate.Continue.TrySetResult(); }
        return (writer, completion);
    }

    private sealed class ProjectLockGate : DbCommandInterceptor
    {
        public TaskCompletionSource<int> Locked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken ct = default)
        {
            if (command.CommandText.Contains("SELECT project_id AS", StringComparison.Ordinal)
                && Locked.TrySetResult(((NpgsqlConnection)command.Connection!).ProcessID))
                await Continue.Task.WaitAsync(ct);
            return result;
        }
    }
}
