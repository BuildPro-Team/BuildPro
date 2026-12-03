using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Quotations;
using BuildPro.Infrastructure.Rfqs;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.Quotations;

[Collection("PostgreSQL")]
public sealed partial class QuotationPostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly TimeProvider Clock = TimeProvider.System;
    private static readonly CancellationToken Ct = CancellationToken.None;
    private PostgresQuotationStore Store => new(Clock, new ProjectTestContextFactory(fixture));
    private PostgresRfqStore Rfqs => new(Clock, new ProjectTestContextFactory(fixture));

    [PostgresFact]
    public async Task Invited_suppliers_submit_exact_partial_terms_and_only_scoped_buyers_see_submissions()
    {
        var data = await SeedAsync();
        var seller = Actor(data.Seller);
        var other = Actor(data.Other);
        var buyer = Actor(data.Buyer);

        var empty = await Store.SupplierWorkspaceAsync(seller, data.RfqId, Ct);
        Assert.True(empty.CanCreate);
        Assert.Equal(2, empty.Items.Count);
        Assert.Null(empty.QuotationId);
        await Error(404, () => Store.SupplierWorkspaceAsync(Actor(data.Outsider), data.RfqId, Ct));
        await Error(404, () => Store.BuyerListAsync(Actor(data.ForeignBuyer), data.RfqId, 1, 25, Ct));
        await Error(404, () => Store.BuyerListAsync(Actor(data.NonMember), data.RfqId, 1, 25, Ct));
        await Error(403, () => Store.BuyerListAsync(seller, data.RfqId, 1, 25, Ct));

        var draft = await Store.CreateAsync(seller, data.RfqId, new("ILS", null, []), Ct);
        var id = draft.Detail.QuotationId;
        await Error(409, () => Store.SubmitAsync(seller, id, Tag(draft), Ct), "QUOTATION_EMPTY");
        await Error(409, () => Store.CreateAsync(seller, data.RfqId, Input(data), Ct), "QUOTATION_ALREADY_EXISTS");
        await Error(404, () => Store.SupplierDetailAsync(other, id, Ct));
        await Error(404, () => Store.ReplaceAsync(other, id, Tag(draft), Input(data), Ct));
        await Error(404, () => Store.BuyerDetailAsync(buyer, id, Ct));

        var updated = await Store.ReplaceAsync(seller, id, Tag(draft), Input(data), Ct);
        Assert.Equal("2.500", Assert.Single(updated.Detail.Items).OfferedQuantity);
        Assert.Equal("0.0101", updated.Detail.Items[0].UnitPrice);
        Assert.Equal(0, updated.Detail.Items[0].EstimatedDeliveryDays);
        Assert.Equal("Net 30", updated.Detail.PaymentTerms);
        await Error(412, () => Store.SubmitAsync(seller, id, Tag(draft), Ct));
        await Error(428, () => Store.SubmitAsync(seller, id, null, Ct));

        var competingDraft = await Store.CreateAsync(other, data.RfqId, new("ILS", "Private other offer", []), Ct);
        var submitted = await Store.SubmitAsync(seller, id, Tag(updated), Ct);
        Assert.Equal("SUBMITTED", submitted.Detail.Status);
        Assert.False(submitted.Detail.CanEdit);
        Assert.NotNull(submitted.Detail.SubmittedAt);
        await Error(409, () => Store.ReplaceAsync(seller, id, Tag(submitted), Input(data), Ct), "QUOTATION_IMMUTABLE");
        Assert.Equal(competingDraft.Detail.QuotationId, (await Store.SupplierWorkspaceAsync(other, data.RfqId, Ct)).QuotationId);
        Assert.Equal(id, Assert.Single((await Store.BuyerListAsync(buyer, data.RfqId, 1, 1, Ct)).Data).QuotationId);
        var view = await Store.BuyerDetailAsync(Actor(data.Manager), id, Ct);
        Assert.Equal("Net 30", view.PaymentTerms);
        Assert.Equal("0.0101", Assert.Single(view.Items).UnitPrice);

        await Rfqs.CancelAsync(buyer, data.RfqId, $"\"{data.Issued.Revision}\"", Ct);
        await Error(404, () => Store.SupplierDetailAsync(seller, id, Ct));
        await Error(404, () => Store.SubmitAsync(other, competingDraft.Detail.QuotationId, Tag(competingDraft), Ct));
        var history = await Store.BuyerDetailAsync(buyer, id, Ct);
        Assert.Equal("CANCELLED", history.RfqStatus);
        Assert.Equal(view with { RfqStatus = "CANCELLED", Items = history.Items }, history);
        Assert.Equal(view.Items, history.Items);
        Assert.Single((await Store.BuyerListAsync(buyer, data.RfqId, 1, 25, Ct)).Data);
    }

    [PostgresFact]
    public async Task Invalid_currency_quantities_duplicates_and_foreign_lines_leave_the_draft_unchanged()
    {
        var data = await SeedAsync();
        var seller = Actor(data.Seller);
        var draft = await Store.CreateAsync(seller, data.RfqId, Input(data), Ct);
        var id = draft.Detail.QuotationId;
        await Error(422, () => Store.ReplaceAsync(seller, id, Tag(draft), Input(data) with { CurrencyCode = "USD" }, Ct),
            "QUOTATION_CURRENCY_MISMATCH");
        foreach (var line in new[]
        {
            new QuotationLineInput(data.ItemId, "5.001", "0", 0),
            new QuotationLineInput(data.ItemId, "0.000", "0", null),
            new QuotationLineInput(data.ItemId, "1", "0.00000", null),
            new QuotationLineInput(data.ItemId, "1", "-1", null),
            new QuotationLineInput(data.ItemId, "1", "0", -1),
            new QuotationLineInput(data.ForeignItemId, "1", "0", null),
        })
            await Error(422, () => Store.ReplaceAsync(seller, id, Tag(draft), new("ILS", null, [line]), Ct));

        var valid = Input(data);
        await Error(422, () => Store.ReplaceAsync(seller, id, Tag(draft), valid with { Items = [valid.Items![0], valid.Items[0]] }, Ct));
        Assert.Equal(draft.Revision, (await Store.SupplierDetailAsync(seller, id, Ct)).Revision);

        var zero = await Store.ReplaceAsync(seller, id, Tag(draft), new("ILS", " ", [new(data.ItemId, "1", "0.0000", null)]), Ct);
        Assert.Equal("0.0000", Assert.Single(zero.Detail.Items).UnitPrice);
        Assert.Null(zero.Detail.PaymentTerms);
        Assert.Equal(draft.Detail.Items[0].QuotationItemId, zero.Detail.Items[0].QuotationItemId);
    }

    [PostgresFact]
    public async Task Deadline_checked_after_waiting_on_the_rfq_lock_and_owner_can_read_after_expiry()
    {
        var data = await SeedAsync();
        var seller = Actor(data.Seller);
        var deadline = new DateTimeOffset(data.Issued.Detail.SubmissionDeadline);
        var clock = new QuoteClock(deadline.AddSeconds(-1));
        var store = new PostgresQuotationStore(clock, new ProjectTestContextFactory(fixture));
        var draft = await store.CreateAsync(seller, data.RfqId, Input(data), Ct);
        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await HoldAsync(holder, data.RfqId);
        var attempt = store.SubmitAsync(seller, draft.Detail.QuotationId, Tag(draft), Ct);
        try
        {
            await WaitersAsync(1);
            clock.Now = deadline;
        }
        finally { await transaction.CommitAsync(Ct); }

        await Error(409, () => attempt, "QUOTATION_DEADLINE_PASSED");
        var retained = await store.SupplierDetailAsync(seller, draft.Detail.QuotationId, Ct);
        Assert.Equal("DRAFT", retained.Detail.Status);
        Assert.False(retained.Detail.CanEdit);
        Assert.False((await store.SupplierWorkspaceAsync(Actor(data.Other), data.RfqId, Ct)).CanCreate);
        await Error(409, () => store.CreateAsync(Actor(data.Other), data.RfqId, Input(data), Ct), "QUOTATION_DEADLINE_PASSED");
    }

    [PostgresFact]
    public async Task Cancellation_and_submission_queue_on_the_same_rfq_row_and_commit_consistently()
    {
        var data = await SeedAsync();
        var seller = Actor(data.Seller);
        var buyer = Actor(data.Buyer);
        var draft = await Store.CreateAsync(seller, data.RfqId, Input(data), Ct);
        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await HoldAsync(holder, data.RfqId);

        var cancel = Rfqs.CancelAsync(buyer, data.RfqId, $"\"{data.Issued.Revision}\"", Ct);
        var submit = Store.SubmitAsync(seller, draft.Detail.QuotationId, Tag(draft), Ct);
        try { await WaitersAsync(2); }
        finally { await transaction.CommitAsync(Ct); }

        Assert.Equal("CANCELLED", (await cancel).Detail.Status);
        bool submitted;
        try { submitted = (await submit).Detail.Status == "SUBMITTED"; }
        catch (QuotationError error)
        {
            Assert.Equal(404, error.Status);
            submitted = false;
        }
        await Error(404, () => Store.SupplierDetailAsync(seller, draft.Detail.QuotationId, Ct));
        var history = await Store.BuyerListAsync(buyer, data.RfqId, 1, 25, Ct);
        Assert.Equal("CANCELLED", history.RfqStatus);
        Assert.Equal(submitted ? 1 : 0, history.Data.Count);
        Assert.Equal(1, await holder.QuotationItems.CountAsync(Ct));
    }

    [PostgresFact]
    public async Task Http_auth_csrf_etags_and_read_only_projections_apply_to_quotes()
    {
        var data = await SeedAsync();
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var seller = factory.Client();
        using var buyer = factory.Client();
        using var other = factory.Client();
        var workspace = $"/api/v1/supplier/rfqs/{data.RfqId}/quotations";
        Assert.Equal(HttpStatusCode.Unauthorized, (await seller.GetAsync(workspace, Ct)).StatusCode);

        await data.Harness.BearerAsync(buyer, data.Buyer.Email);
        await data.Harness.BearerAsync(other, data.Other.Email);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync(workspace, Ct)).StatusCode);
        await ProjectApiHarness.CsrfAsync(seller);
        var login = await seller.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Seller.Email, password = AuthenticationHarness.Password }, Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        seller.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var input = new { currencyCode = "ILS", paymentTerms = "Net 30",
            items = new[] { new { rfqItemId = data.ItemId, offeredQuantity = "2.500", unitPrice = "0.0101" } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await seller.PostAsJsonAsync(workspace, input, Ct)).StatusCode);
        await ProjectApiHarness.CsrfAsync(seller);
        using var created = await seller.PostAsJsonAsync(workspace, input, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Contains("no-store", created.Headers.CacheControl!.ToString());

        var detail = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = detail.GetProperty("quotationId").GetGuid();
        Assert.False(detail.TryGetProperty("supplierId", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/supplier/quotations/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync($"/api/v1/quotations/{id}", Ct)).StatusCode);

        using var submit = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/supplier/quotations/{id}/submit");
        submit.Headers.TryAddWithoutValidation("If-Match", created.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, (await seller.SendAsync(submit, Ct)).StatusCode);
        var visible = await buyer.GetFromJsonAsync<JsonElement>($"/api/v1/quotations/{id}", Ct);
        Assert.Equal("Net 30", visible.GetProperty("paymentTerms").GetString());
        Assert.Equal("Seller profile", visible.GetProperty("supplierName").GetString());
    }

    [PostgresFact]
    public async Task Retained_quotes_block_rollback_and_keep_their_original_terms()
    {
        var data = await SeedAsync();
        var seller = Actor(data.Seller);
        var draft = await Store.CreateAsync(seller, data.RfqId, Input(data), Ct);
        var submitted = await Store.SubmitAsync(seller, draft.Detail.QuotationId, Tag(draft), Ct);
        await using var db = fixture.CreateContext();
        var migrator = db.GetService<IMigrator>();
        try
        {
            await fixture.ClearNotificationsAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("20261127142303_AddRfqs", Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
            Assert.Contains("retained quotes", error.MessageText);
            Assert.Equal(submitted.Revision, (await Store.SupplierDetailAsync(seller, draft.Detail.QuotationId, Ct)).Revision);
        }
        finally { await migrator.MigrateAsync(cancellationToken: Ct); }
    }

    private static Task<List<Guid>> HoldAsync(BuildProDbContext db, Guid rfqId) => db.Database.SqlQuery<Guid>($"""
        SELECT rfq_id AS "Value" FROM public.rfqs WHERE rfq_id = {rfqId} FOR UPDATE
        """).ToListAsync(Ct);

    private async Task WaitersAsync(int expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        await using var observer = fixture.CreateContext();
        while (await observer.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity
            WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%FROM public.rfqs%FOR UPDATE%'
            """).SingleAsync(timeout.Token) != expected)
            await Task.Delay(25, timeout.Token);
    }

    private static RfqActor Actor(User user) => new(user.Id, user.OrganizationId);
    private static string Tag(VersionedQuotation quote) => $"\"{quote.Revision}\"";
    private static QuotationDraftInput Input(Scenario data) => new("ILS", "  Net 30  ", [new(data.ItemId, "2.500", "0.0101", 0)]);

    private static async Task Error(int status, Func<Task> action, string? code = null)
    {
        var error = await Assert.ThrowsAsync<QuotationError>(action);
        Assert.Equal(status, error.Status);
        if (code is not null) Assert.Equal(code, error.Code);
    }

    private async Task<Scenario> SeedAsync()
    {
        await fixture.ResetAsync();
        var harness = new ProjectApiHarness(fixture);
        await harness.SeedAsync();
        var buyer = await harness.UserAsync("Procurement", [RoleCodes.ProcurementOfficer]);
        var nonMember = await harness.UserAsync("Unassigned", [RoleCodes.ProcurementOfficer]);
        var engineer = await harness.UserAsync("Engineer", [RoleCodes.SiteEngineer]);
        var foreign = await harness.OrganizationAsync();
        var foreignBuyer = await harness.UserAsync("Foreign procurement", [RoleCodes.ProcurementOfficer], foreign);
        var sellerOrg = await harness.OrganizationAsync(OrganizationType.Supplier);
        var otherOrg = await harness.OrganizationAsync(OrganizationType.Supplier);
        var outsiderOrg = await harness.OrganizationAsync(OrganizationType.Supplier);
        var seller = await harness.UserAsync("Seller", [RoleCodes.Supplier], sellerOrg);
        var other = await harness.UserAsync("Other seller", [RoleCodes.Supplier], otherOrg);
        var outsider = await harness.UserAsync("Uninvited seller", [RoleCodes.Supplier], outsiderOrg);

        var project = Project.Create(harness.Organization, harness.Manager, "Quote fixture Project", Clock);
        project.AddMember(buyer, Clock);
        project.AddMember(engineer, Clock);
        var supplier = Supplier.Create(sellerOrg.Id, "Seller profile");
        var otherSupplier = Supplier.Create(otherOrg.Id, "Other seller profile");
        var category = MaterialCategory.Create("Quote materials");
        var cement = Material.Create(category.Id, "Cement", "bag", null);
        var rebar = Material.Create(category.Id, "Rebar", "ton", null);
        var request = MaterialRequest.Create(project.Id, engineer.Id, null, Clock);
        var demand = request.AddItem(cement, RequestedQuantity.FromStored(5.000m), "Grade 42");
        var extra = request.AddItem(rebar, RequestedQuantity.FromStored(3m), null);
        request.Submit();
        var approval = request.RecordDecision(MaterialRequestDecisionKind.Approved, harness.Manager.Id, null, Clock);
        await using (var db = fixture.CreateContext())
        {
            db.AddRange(project, supplier, otherSupplier, Supplier.Create(outsiderOrg.Id, "Uninvited profile"),
                category, cement, rebar, request, approval);
            await db.SaveChangesAsync(Ct);
        }

        var actor = Actor(buyer);
        var deadline = Clock.GetUtcNow().UtcDateTime.AddDays(1);
        deadline = deadline.AddTicks(-(deadline.Ticks % TimeSpan.TicksPerMicrosecond));
        var terms = new RfqDraftTerms("Building supply", "ILS", deadline);
        var selected = new[] { supplier.Id, otherSupplier.Id };
        var draft = await Rfqs.CreateAsync(actor, project.Id,
            new(terms, [new(demand.Id, RequestedQuantity.FromStored(5.000m)), new(extra.Id, RequestedQuantity.FromStored(3m))], selected), Ct);
        var issued = await Rfqs.IssueAsync(actor, draft.Detail.RfqId, $"\"{draft.Revision}\"", Ct);
        var foreignRfq = await Rfqs.CreateAsync(actor, project.Id,
            new(terms, [new(demand.Id, RequestedQuantity.FromStored(1m))], selected), Ct);
        return new(harness, buyer, harness.Manager, engineer, nonMember, foreignBuyer, seller, other, outsider, issued,
            issued.Detail.Items.Single(l => l.MaterialId == cement.Id).RfqItemId, foreignRfq.Detail.Items[0].RfqItemId);
    }

    private sealed record Scenario(ProjectApiHarness Harness, User Buyer, User Manager, User Engineer, User NonMember, User ForeignBuyer,
        User Seller, User Other, User Outsider, VersionedRfq Issued, Guid ItemId, Guid ForeignItemId)
    {
        public Guid RfqId => Issued.Detail.RfqId;
    }

    private sealed class QuoteClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
