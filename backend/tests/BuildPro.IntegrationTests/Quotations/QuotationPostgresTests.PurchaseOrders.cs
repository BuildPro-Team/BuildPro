using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.PurchaseOrders;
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
    private PostgresPurchaseOrderStore Orders => new(Clock, new ProjectTestContextFactory(fixture));

    [PostgresFact]
    public async Task Comparison_and_orders_enforce_selection_quantities_tenant_scope_and_immutable_terms()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var manager = Actor(data.Manager);
        var seller = Actor(data.Seller);
        var other = Actor(data.Other);
        var first = await SubmitOfferAsync(data, seller, "4.000", "0.0101", "Net 30");
        var competingDraft = await Store.CreateAsync(other, data.RfqId,
            new("ILS", "Private draft terms", [new(data.ItemId, "4", "1", null)]), Ct);
        var single = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        Assert.Equal(first.Detail.QuotationId, Assert.Single(single.Detail.Offers).QuotationId);
        Assert.True(single.Detail.CanIssue);
        var readOnly = await Orders.CompareAsync(manager, data.RfqId, Ct);
        Assert.False(readOnly.Detail.CanIssue);
        await OrderError(403, () => Orders.CompareAsync(seller, data.RfqId, Ct));
        await OrderError(404, () => Orders.CompareAsync(Actor(data.ForeignBuyer), data.RfqId, Ct));
        await OrderError(404, () => Orders.CompareAsync(Actor(data.NonMember), data.RfqId, Ct));

        var second = await Store.SubmitAsync(other, competingDraft.Detail.QuotationId, Tag(competingDraft), Ct);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        Assert.Equal(2, comparison.Detail.Offers.Count);
        var offer = comparison.Detail.Offers.Single(x => x.QuotationId == first.Detail.QuotationId);
        Assert.Equal("Net 30", offer.PaymentTerms);
        Assert.Equal("0.0101", Assert.Single(offer.Items).UnitPrice);
        Assert.Equal(0, offer.Items[0].EstimatedDeliveryDays);
        var input = Selection(offer, "3.333");
        var version = Tag(comparison);
        await OrderError(403, () => Orders.IssueAsync(manager, data.RfqId, version, input, Ct));
        await OrderError(404, () => Orders.IssueAsync(Actor(data.NonMember), data.RfqId, version, input, Ct));
        await OrderError(428, () => Orders.IssueAsync(buyer, data.RfqId, null, input, Ct));
        await OrderError(400, () => Orders.IssueAsync(buyer, data.RfqId, "W/" + version, input, Ct));
        await OrderError(412, () => Orders.IssueAsync(buyer, data.RfqId, Tag(single), input, Ct));
        await OrderError(409, () => Orders.IssueAsync(buyer, data.RfqId, version, Selection(offer, "4.001"), Ct),
            "PO_ALLOCATION_CONFLICT");
        foreach (var lines in new OrderLineInput?[][]
        {
            [], [input.Items![0], input.Items[0]], [new(second.Detail.Items[0].QuotationItemId, "1")],
            [new(offer.Items[0].QuotationItemId, "0")], [new(offer.Items[0].QuotationItemId, "1.0000")],
        })
            await OrderError(422, () => Orders.IssueAsync(buyer, data.RfqId, version, input with { Items = lines }, Ct));
        Assert.Empty((await Orders.ListAsync(buyer, false, 1, 25, Ct)).Data);

        var afterDeadline = new PostgresPurchaseOrderStore(new QuoteClock(
            new DateTimeOffset(data.Issued.Detail.SubmissionDeadline).AddDays(1)), new ProjectTestContextFactory(fixture));
        var issued = await afterDeadline.IssueAsync(buyer, data.RfqId, version, input, Ct);
        Assert.Equal("ILS", issued.Order.CurrencyCode);
        Assert.Equal("ISSUED", issued.Order.Status);
        Assert.Matches("^PO-[0-9A-F]{32}$", issued.Order.PoNumber);
        Assert.Equal("Net 30", issued.PaymentTerms);
        Assert.Equal("3.333", Assert.Single(issued.Items).OrderedQuantity);
        Assert.Equal("0.0101", issued.Items[0].UnitPrice);
        Assert.Equal("0.0336633", issued.Total);

        var next = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        Assert.Equal("1.667", next.Detail.Demand.Single(x => x.RfqItemId == data.ItemId).RemainingQuantity);
        var nextOffer = Assert.Single(next.Detail.Offers);
        Assert.Equal(second.Detail.QuotationId, nextOffer.QuotationId);
        await OrderError(409, () => Orders.IssueAsync(buyer, data.RfqId, Tag(next), input, Ct), "PO_OFFER_INELIGIBLE");
        await OrderError(409, () => Orders.IssueAsync(buyer, data.RfqId, Tag(next), Selection(nextOffer, "1.668"), Ct),
            "PO_ALLOCATION_CONFLICT");
        var otherOrder = await Orders.IssueAsync(buyer, data.RfqId, Tag(next), Selection(nextOffer, "1.667"), Ct);
        Assert.NotEqual(issued.Order.PoNumber, otherOrder.Order.PoNumber);
        Assert.Equal(2, (await Orders.ListAsync(manager, false, 1, 25, Ct)).Data.Count);
        Assert.Equal(issued.Order, Assert.Single((await Orders.ListAsync(seller, true, 1, 25, Ct)).Data));
        Assert.Equal(otherOrder.Order, Assert.Single((await Orders.ListAsync(other, true, 1, 25, Ct)).Data));
        await OrderError(404, () => Orders.DetailAsync(other, true, issued.Order.PurchaseOrderId, Ct));
        await OrderError(404, () => Orders.DetailAsync(Actor(data.NonMember), false, issued.Order.PurchaseOrderId, Ct));
        await OrderError(404, () => Orders.DetailAsync(Actor(data.ForeignBuyer), false, issued.Order.PurchaseOrderId, Ct));
        await OrderError(403, () => Orders.DetailAsync(seller, false, issued.Order.PurchaseOrderId, Ct));

        await using var db = fixture.CreateContext();
        var profile = await db.Suppliers.SingleAsync(x => x.OrganizationId == seller.OrganizationId, Ct);
        profile.Deactivate();
        await db.SaveChangesAsync(Ct);
        var retained = await Orders.DetailAsync(seller, true, issued.Order.PurchaseOrderId, Ct);
        Assert.Equal(issued with { Items = retained.Items }, retained);
        Assert.Equal(issued.Items, retained.Items);

        var rfq = await Rfqs.BuyerDetailAsync(buyer, data.RfqId, Ct);
        Assert.False(rfq.Detail.CanCancel);
        var cancellation = await Assert.ThrowsAsync<RfqError>(() => Rfqs.CancelAsync(buyer, data.RfqId, Tag(rfq), Ct));
        Assert.Equal("RFQ_HAS_PURCHASE_ORDERS", cancellation.Code);
        Assert.Equal(2, await db.PurchaseOrderItems.CountAsync(Ct));
        Assert.Equal(2, await db.RfqItemSources.CountAsync(x => db.RfqItems.Any(i => i.RfqId == data.RfqId && i.Id == x.RfqItemId), Ct));
    }

    [PostgresFact]
    public async Task Deactivated_supplier_is_ineligible_and_completed_project_is_read_only()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "2", "2", "Immediate");
        await SubmitOfferAsync(data, Actor(data.Other), "2", "0", "Net 30");
        var active = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        await using var db = fixture.CreateContext();
        var profile = await db.Suppliers.SingleAsync(x => x.OrganizationId == data.Other.OrganizationId, Ct);
        profile.Deactivate();
        await db.SaveChangesAsync(Ct);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var eligible = Assert.Single(comparison.Detail.Offers);
        var inactive = active.Detail.Offers.Single(x => x.QuotationId != eligible.QuotationId);
        await OrderError(409, () => Orders.IssueAsync(buyer, data.RfqId, Tag(comparison), Selection(inactive, "1"), Ct),
            "PO_OFFER_INELIGIBLE");

        var project = await db.Projects.SingleAsync(x => x.Id == data.Issued.Detail.ProjectId, Ct);
        project.Complete();
        await db.SaveChangesAsync(Ct);
        var completed = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        Assert.False(completed.Detail.CanIssue);
        Assert.Single(completed.Detail.Offers);
        await OrderError(409, () => Orders.IssueAsync(buyer, data.RfqId, Tag(completed), Selection(eligible, "1"), Ct),
            "PO_STATE_CONFLICT");
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Issuance_and_cancellation_exclude_each_other_under_the_rfq_lock(bool orderFirst)
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "2", "3", null);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var input = Selection(Assert.Single(comparison.Detail.Offers), "2");

        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await HoldAsync(holder, data.RfqId);
        Task<OrderDetail>? issue = null;
        Task<VersionedRfq>? cancel = null;
        try
        {
            if (orderFirst) issue = Orders.IssueAsync(buyer, data.RfqId, Tag(comparison), input, Ct);
            else cancel = Rfqs.CancelAsync(buyer, data.RfqId, Tag(data.Issued), Ct);
            await WaitersAsync(1);
            issue ??= Orders.IssueAsync(buyer, data.RfqId, Tag(comparison), input, Ct);
            cancel ??= Rfqs.CancelAsync(buyer, data.RfqId, Tag(data.Issued), Ct);
            await WaitersAsync(2);
        }
        finally { await transaction.CommitAsync(Ct); }

        if (orderFirst)
        {
            Assert.Equal("ISSUED", (await issue!).Order.Status);
            var stale = await Assert.ThrowsAsync<RfqError>(() => cancel!);
            Assert.Equal(412, stale.Status);
            Assert.Equal(1, await holder.PurchaseOrders.CountAsync(Ct));
        }
        else
        {
            Assert.Equal("CANCELLED", (await cancel!).Detail.Status);
            await OrderError(409, () => issue!, "PO_STATE_CONFLICT");
            Assert.Empty(await holder.PurchaseOrders.ToArrayAsync(Ct));
            var cancelled = await Orders.CompareAsync(buyer, data.RfqId, Ct);
            Assert.False(cancelled.Detail.CanIssue);
            Assert.Empty(cancelled.Detail.Offers);
            Assert.Equal(1, await holder.Quotations.CountAsync(Ct));
        }
    }

    [PostgresFact]
    public async Task Concurrent_orders_with_the_same_remaining_demand_commit_only_once()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "4", "3", null);
        await SubmitOfferAsync(data, Actor(data.Other), "4", "4", null);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await HoldAsync(holder, data.RfqId);

        var attempts = comparison.Detail.Offers.Select(offer =>
            Orders.IssueAsync(buyer, data.RfqId, Tag(comparison), Selection(offer, "4"), Ct)).ToArray();
        try { await WaitersAsync(2); }
        finally { await transaction.CommitAsync(Ct); }

        var winners = 0;
        foreach (var attempt in attempts)
        {
            try
            {
                Assert.Equal("ISSUED", (await attempt).Order.Status);
                winners++;
            }
            catch (PurchaseOrderError error) { Assert.Equal(412, error.Status); }
        }
        Assert.Equal(1, winners);
        var latest = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var remainingOffer = Assert.Single(latest.Detail.Offers);
        await OrderError(409, () => Orders.IssueAsync(buyer, data.RfqId, Tag(latest), Selection(remainingOffer, "4"), Ct),
            "PO_ALLOCATION_CONFLICT");
        Assert.Equal(1, await holder.PurchaseOrders.CountAsync(Ct));
    }

    [PostgresFact]
    public async Task Purchase_order_HTTP_requires_scope_and_conditional_cookie_or_bearer_write()
    {
        var data = await SeedAsync();
        var buyerActor = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "4", "0", "Net 30");
        var second = await SubmitOfferAsync(data, Actor(data.Other), "3", "2", "Net 45");
        var terms = await Orders.CompareAsync(buyerActor, data.RfqId, Ct);
        var input = Selection(terms.Detail.Offers.Single(x => x.QuotationId != second.Detail.QuotationId), "2.500");
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var buyer = factory.Client();
        using var manager = factory.Client();
        using var supplier = factory.Client();
        using var wrongSupplier = factory.Client();
        var compare = $"/api/v1/rfqs/{data.RfqId}/quotation-comparison";
        var issue = $"/api/v1/rfqs/{data.RfqId}/purchase-orders";
        Assert.Equal(HttpStatusCode.Unauthorized, (await buyer.GetAsync(compare, Ct)).StatusCode);

        await data.Harness.BearerAsync(manager, data.Manager.Email);
        await data.Harness.BearerAsync(supplier, data.Seller.Email);
        await data.Harness.BearerAsync(wrongSupplier, data.Other.Email);
        Assert.Equal(HttpStatusCode.Forbidden, (await supplier.GetAsync(compare, Ct)).StatusCode);
        Assert.False((await manager.GetFromJsonAsync<JsonElement>(compare, Ct)).GetProperty("canIssue").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(issue, input, Ct)).StatusCode);

        await ProjectApiHarness.CsrfAsync(buyer);
        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Buyer.Email, password = AuthenticationHarness.Password }, Ct)).StatusCode);
        buyer.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var get = await buyer.GetAsync(compare, Ct);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal(Tag(terms), get.Headers.ETag?.Tag);
        Assert.True(get.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync(issue, input, Ct)).StatusCode);

        await ProjectApiHarness.CsrfAsync(buyer);
        Assert.Equal((HttpStatusCode)428, (await buyer.PostAsJsonAsync(issue, input, Ct)).StatusCode);
        buyer.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", get.Headers.ETag!.Tag);
        var wrongShape = new { input.QuotationId, input.Items, currencyCode = "USD" };
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync(issue, wrongShape, Ct)).StatusCode);
        using var created = await buyer.PostAsJsonAsync(issue, input, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        var result = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = result.GetProperty("order").GetProperty("purchaseOrderId").GetGuid();
        Assert.Equal($"/api/v1/purchase-orders/{id}", created.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync(created.Headers.Location, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supplier.GetAsync(created.Headers.Location, Ct)).StatusCode);
        var ownPath = $"/api/v1/supplier/purchase-orders/{id}";
        Assert.Equal(HttpStatusCode.NotFound, (await wrongSupplier.GetAsync(ownPath, Ct)).StatusCode);
        var own = await supplier.GetFromJsonAsync<JsonElement>(ownPath, Ct);
        Assert.Equal("0", own.GetProperty("total").GetString());
        var summary = own.GetProperty("order");
        Assert.False(summary.TryGetProperty("supplierId", out _));
        Assert.False(summary.TryGetProperty("projectId", out _));
        Assert.False(summary.TryGetProperty("quotationId", out _));
        Assert.False(summary.TryGetProperty("createdByUserId", out _));

        using var mobileBuyer = factory.Client();
        await data.Harness.BearerAsync(mobileBuyer, data.Buyer.Email);
        var remaining = await Orders.CompareAsync(buyerActor, data.RfqId, Ct);
        mobileBuyer.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", Tag(remaining));
        using var mobileOrder = await mobileBuyer.PostAsJsonAsync(issue, Selection(Assert.Single(remaining.Detail.Offers), "1"), Ct);
        Assert.Equal(HttpStatusCode.Created, mobileOrder.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await supplier.GetAsync(
            "/api/v1/supplier" + mobileOrder.Headers.Location!.OriginalString["/api/v1".Length..], Ct)).StatusCode);
    }

    [PostgresFact]
    public async Task Dual_role_purchase_order_issuance_requires_current_membership_and_preserves_rejected_state()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await SubmitOfferAsync(data, Actor(data.Seller), "4", "2", null);
        var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        var input = Selection(Assert.Single(comparison.Detail.Offers), "2");
        var dual = await data.Harness.UserAsync("Manager and procurement", [RoleCodes.Manager, RoleCodes.ProcurementOfficer]);
        var foreign = await data.Harness.UserAsync("Other company manager and procurement",
            [RoleCodes.Manager, RoleCodes.ProcurementOfficer], await data.Harness.OrganizationAsync());
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var member = factory.Client();
        using var outsider = factory.Client();
        using var manager = factory.Client();
        await data.Harness.BearerAsync(member, dual.Email);
        await data.Harness.BearerAsync(outsider, foreign.Email);
        await data.Harness.BearerAsync(manager, data.Manager.Email);

        var route = $"/api/v1/rfqs/{data.RfqId}/purchase-orders";
        foreach (var client in new[] { member, outsider })
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", Tag(comparison));
            using var response = await client.PostAsJsonAsync(route, input, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("RESOURCE_NOT_FOUND", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        await using var db = fixture.CreateContext();
        Assert.Equal(0, await db.PurchaseOrders.CountAsync(Ct));
        Assert.Equal(0, await db.PurchaseOrderItems.CountAsync(Ct));
        Assert.Empty(await Recipients(NotificationType.PurchaseOrderIssued));
        var retained = await Orders.CompareAsync(buyer, data.RfqId, Ct);
        Assert.Equal(comparison.Revision, retained.Revision);
        Assert.Equal(comparison.Detail.Demand, retained.Detail.Demand);
        Assert.Equal(comparison.Detail.Offers[0].Items, Assert.Single(retained.Detail.Offers).Items);

        var members = $"/api/v1/projects/{data.Issued.Detail.ProjectId}/members";
        using var added = await manager.PostAsJsonAsync(members, new { userId = dual.Id }, Ct);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        using var issued = await member.PostAsJsonAsync(route, input, Ct);
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var order = (await issued.Content.ReadFromJsonAsync<OrderDetail>(Ct))!;
        Assert.Equal("ISSUED", order.Order.Status);
        var persisted = await db.PurchaseOrders.SingleAsync(Ct);
        Assert.Equal(order.Order.PurchaseOrderId, persisted.Id);
        Assert.Equal(dual.Id, persisted.CreatedByUserId);
        Assert.Equal(2m, (await db.PurchaseOrderItems.SingleAsync(Ct)).OrderedQuantity);
        Assert.Equal([data.Seller.Id], await Recipients(NotificationType.PurchaseOrderIssued));
    }

    [PostgresFact]
    public async Task Purchase_order_migration_upgrades_populated_quotations_and_refuses_retained_order_rollback()
    {
        const string beforeOrders = "20261127173933_AddSupplierQuotations";
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var seller = Actor(data.Seller);
        var submitted = await SubmitOfferAsync(data, seller, "1.010", "0.0001", "Net 45");
        await using var db = fixture.CreateContext();
        var migrator = db.GetService<IMigrator>();
        await fixture.ClearNotificationsAsync();
        await migrator.MigrateAsync(beforeOrders, Ct);
        try
        {
            Assert.Equal(submitted.Revision, (await Store.SupplierDetailAsync(seller, submitted.Detail.QuotationId, Ct)).Revision);
            await migrator.MigrateAsync(cancellationToken: Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Equal(submitted.Revision, (await Store.SupplierDetailAsync(seller, submitted.Detail.QuotationId, Ct)).Revision);
            var comparison = await Orders.CompareAsync(buyer, data.RfqId, Ct);
            var order = await Orders.IssueAsync(buyer, data.RfqId, Tag(comparison),
                Selection(Assert.Single(comparison.Detail.Offers), "1.010"), Ct);
            Assert.Equal("0.000101", order.Total);
            await fixture.ClearNotificationsAsync();
            var rollback = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(beforeOrders, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, rollback.SqlState);
            Assert.Contains("retained order history", rollback.MessageText);
            Assert.Equal(order.Total, (await Orders.DetailAsync(buyer, false, order.Order.PurchaseOrderId, Ct)).Total);
        }
        finally { await migrator.MigrateAsync(cancellationToken: Ct); }
    }

    private async Task<VersionedQuotation> SubmitOfferAsync(Scenario data, RfqActor supplier, string quantity, string price, string? terms)
    {
        var draft = await Store.CreateAsync(supplier, data.RfqId, new("ILS", terms, [new(data.ItemId, quantity, price, 0)]), Ct);
        return await Store.SubmitAsync(supplier, draft.Detail.QuotationId, Tag(draft), Ct);
    }

    private static IssueOrderInput Selection(ComparisonOffer offer, string quantity) =>
        new(offer.QuotationId, [new(offer.Items[0].QuotationItemId, quantity)]);
    private static string Tag(VersionedComparison quote) => $"\"{quote.Revision}\"";
    private static string Tag(VersionedRfq rfq) => $"\"{rfq.Revision}\"";

    private static async Task OrderError(int status, Func<Task> action, string? code = null)
    {
        var error = await Assert.ThrowsAsync<PurchaseOrderError>(action);
        Assert.Equal(status, error.Status);
        if (code is not null) Assert.Equal(code, error.Code);
    }
}
