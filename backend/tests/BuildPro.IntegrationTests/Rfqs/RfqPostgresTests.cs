using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Notifications;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Rfqs;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BuildPro.IntegrationTests.Rfqs;

[Collection("PostgreSQL")]
public sealed class RfqPostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly TimeProvider Clock = TimeProvider.System;
    private PostgresRfqStore Store => new(Clock, new ProjectTestContextFactory(fixture));
    private static CancellationToken Ct => CancellationToken.None;

    [PostgresFact]
    public async Task Draft_consolidates_sources_without_claiming_then_issue_and_cancel_preserve_provenance()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var first = await Store.CreateAsync(buyer, data.Project.Id,
            Draft(data, [new(data.Line1, "2.500"), new(data.Line2, "3.250")]), Ct);
        Assert.Equal("DRAFT", first.Detail.Status);
        Assert.Equal("5.750", Assert.Single(first.Detail.Items).RequestedQuantity);
        Assert.Equal(2, first.Detail.Sources.Select(x => x.MaterialRequestId).Distinct().Count());
        Assert.Equal("PENDING", Assert.Single(first.Detail.Suppliers).Status);
        Assert.Equal("10.000", (await Store.ListDemandAsync(buyer, data.Project.Id, new(), Ct))
            .Data.Single(x => x.MaterialRequestItemId == data.Line1).AvailableQuantity);
        Assert.Empty((await Store.ListInvitedAsync(Actor(data.Invited), new(), Ct)).Data);

        var issued = await Store.IssueAsync(buyer, first.Detail.RfqId, Tag(first), Ct);
        Assert.Equal("ISSUED", issued.Detail.Status);
        Assert.Equal("INVITED", Assert.Single(issued.Detail.Suppliers).Status);
        Assert.Equal("7.500", (await Store.ListDemandAsync(buyer, data.Project.Id, new(), Ct))
            .Data.Single(x => x.MaterialRequestItemId == data.Line1).AvailableQuantity);
        Assert.Single((await Store.ListInvitedAsync(Actor(data.Invited), new(), Ct)).Data);
        await Error(404, () => Store.InvitedDetailAsync(Actor(data.OtherSupplier), first.Detail.RfqId, Ct));
        Assert.Equal("5.750", Assert.Single((await Store.InvitedDetailAsync(Actor(data.Invited), first.Detail.RfqId, Ct)).Items).RequestedQuantity);
        await Error(409, () => Store.ReplaceAsync(buyer, first.Detail.RfqId, Tag(issued), Draft(data, [], currency: "EUR"), Ct));

        var cancelled = await Store.CancelAsync(buyer, first.Detail.RfqId, Tag(issued), Ct);
        Assert.Equal("CANCELLED", cancelled.Detail.Status);
        Assert.Equal("ILS", cancelled.Detail.CurrencyCode);
        Assert.Equal(first.Detail.Sources, cancelled.Detail.Sources);
        Assert.Equal("REVOKED", Assert.Single(cancelled.Detail.Suppliers).Status);
        Assert.Empty((await Store.ListInvitedAsync(Actor(data.Invited), new(), Ct)).Data);
        await Error(404, () => Store.InvitedDetailAsync(Actor(data.Invited), first.Detail.RfqId, Ct));
        Assert.Equal("10.000", (await Store.ListDemandAsync(buyer, data.Project.Id, new(), Ct))
            .Data.Single(x => x.MaterialRequestItemId == data.Line1).AvailableQuantity);
    }

    [PostgresFact]
    public async Task Scope_validation_stale_revision_and_inactive_supplier_leave_the_draft_intact()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        await Error(422, () => Store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.OtherProjectLine, "1")]), Ct));
        await Error(422, () => Store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.DraftLine, "1")]), Ct));
        await Error(422, () => Store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.Line1, "10.001")]), Ct));
        await Error(403, () => Store.CreateAsync(Actor(data.Manager), data.Project.Id, Draft(data, []), Ct));
        await Error(404, () => Store.ListBuyerAsync(Actor(data.ForeignBuyer), data.Project.Id, new(), Ct));
        await Error(404, () => Store.ListBuyerAsync(Actor(data.NonMember), data.Project.Id, new(), Ct));

        Assert.True((await Store.ListBuyerAsync(buyer, data.Project.Id, new(), Ct)).CanCreate);
        Assert.False((await Store.ListBuyerAsync(Actor(data.Manager), data.Project.Id, new(), Ct)).CanCreate);
        var draft = await Store.CreateAsync(buyer, data.Project.Id, Draft(data, []), Ct);
        await Error(409, () => Store.IssueAsync(buyer, draft.Detail.RfqId, Tag(draft), Ct), "RFQ_INCOMPLETE");
        await Error(428, () => Store.CancelAsync(buyer, draft.Detail.RfqId, null, Ct));
        var updated = await Store.ReplaceAsync(buyer, draft.Detail.RfqId, Tag(draft), Draft(data, [new(data.Line2, "3")]), Ct);
        Assert.NotEqual(draft.Revision, updated.Revision);
        await Error(412, () => Store.IssueAsync(buyer, draft.Detail.RfqId, Tag(draft), Ct));
        await Error(404, () => Store.IssueAsync(Actor(data.NonMember), draft.Detail.RfqId, Tag(updated), Ct));
        var manager = await Store.BuyerDetailAsync(Actor(data.Manager), draft.Detail.RfqId, Ct);
        Assert.False(manager.Detail.CanIssue);
        Assert.False(manager.Detail.CanEdit);
        Assert.False(manager.Detail.CanCancel);

        await using (var db = fixture.CreateContext())
        {
            var supplier = await db.Suppliers.SingleAsync(s => s.Id == data.SupplierId, Ct);
            supplier.Deactivate();
            await db.SaveChangesAsync(Ct);
        }

        await Error(409, () => Store.IssueAsync(buyer, draft.Detail.RfqId, Tag(updated), Ct), "RFQ_SUPPLIER_INACTIVE");
        Assert.Equal(updated.Revision, (await Store.BuyerDetailAsync(buyer, draft.Detail.RfqId, Ct)).Revision);
    }

    [PostgresFact]
    public async Task Dual_role_rfq_issuance_requires_current_membership_and_same_project_sources()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var draft = await Store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.Line1, "2")]), Ct);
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

        var path = $"/api/v1/rfqs/{draft.Detail.RfqId}";
        foreach (var client in new[] { member, outsider })
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", Tag(draft));
            using var response = await client.PostAsync(path + "/issue", null, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("RESOURCE_NOT_FOUND", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        using var added = await manager.PostAsJsonAsync($"/api/v1/projects/{data.Project.Id}/members", new { userId = dual.Id }, Ct);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        using var invalid = await member.PutAsJsonAsync(path, new
        {
            title = "Do not replace this draft", currencyCode = "ILS", submissionDeadline = draft.Detail.SubmissionDeadline,
            sources = new[]
            {
                new { materialRequestItemId = data.Line1, allocatedQuantity = "1" },
                new { materialRequestItemId = data.OtherProjectLine, allocatedQuantity = "1" }
            },
            supplierIds = new[] { data.SupplierId }
        }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("RFQ_VALIDATION_FAILED", problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("sources", out _));

        var retained = await Store.BuyerDetailAsync(buyer, draft.Detail.RfqId, Ct);
        Assert.Equal(draft.Revision, retained.Revision);
        Assert.Equal("DRAFT", retained.Detail.Status);
        Assert.Equal(draft.Detail.Items, retained.Detail.Items);
        Assert.Equal(draft.Detail.Sources, retained.Detail.Sources);
        Assert.Equal(draft.Detail.Suppliers, retained.Detail.Suppliers);
        await using var db = fixture.CreateContext();
        Assert.False(await db.RfqItemSources.AnyAsync(x => x.MaterialRequestItemId == data.OtherProjectLine, Ct));
        Assert.False(await db.Set<Notification>().AnyAsync(x => x.Type == NotificationType.RfqInvitation, Ct));
        Assert.Equal("10.000", (await Store.ListDemandAsync(buyer, data.Project.Id, new(), Ct))
            .Data.Single(x => x.MaterialRequestItemId == data.Line1).AvailableQuantity);

        using var issued = await member.PostAsync(path + "/issue", null, Ct);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var result = (await issued.Content.ReadFromJsonAsync<RfqBuyerDetail>(Ct))!;
        Assert.Equal("ISSUED", result.Status);
        Assert.Equal(data.Line1, Assert.Single(result.Sources).MaterialRequestItemId);
        Assert.Equal("INVITED", Assert.Single(result.Suppliers).Status);
        Assert.Equal("8.000", (await Store.ListDemandAsync(buyer, data.Project.Id, new(), Ct))
            .Data.Single(x => x.MaterialRequestItemId == data.Line1).AvailableQuantity);
    }

    [PostgresFact]
    public async Task Competing_issues_and_reallocation_after_cancel_serialize_on_approved_demand()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var input = Draft(data, [new(data.Line1, "10.000")]);
        var left = await Store.CreateAsync(buyer, data.Project.Id, input, Ct);
        var right = await Store.CreateAsync(buyer, data.Project.Id, input, Ct);
        // Hold the shared source row until both commands are waiting on it.
        await using var holder = fixture.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
        await holder.Database.SqlQuery<Guid>($"""
            SELECT material_request_item_id AS "Value" FROM public.material_request_items
            WHERE material_request_item_id = {data.Line1} FOR UPDATE
            """).ToListAsync(Ct);
        var attempts = Task.WhenAll(AttemptIssue(left), AttemptIssue(right));
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await using var observer = fixture.CreateContext();
            while (await observer.Database.SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock'
                    AND query LIKE '%FOR UPDATE OF i%'
                """).SingleAsync(limit.Token) != 2)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25), limit.Token);
            }
        }
        finally
        {
            await transaction.CommitAsync(Ct);
        }
        var competing = await attempts;
        var issued = Assert.Single(competing, x => x.Value is not null).Value!;
        var loser = Assert.Single(competing, x => x.Code == "RFQ_ALLOCATION_CONFLICT").Candidate;
        Assert.Equal("ISSUED", issued.Detail.Status);

        var cancel = Store.CancelAsync(buyer, issued.Detail.RfqId, Tag(issued), Ct);
        var reallocate = AttemptIssue(loser);
        await Task.WhenAll(cancel, reallocate);
        Assert.Equal("CANCELLED", (await cancel).Detail.Status);
        var reused = (await reallocate).Value ?? await Store.IssueAsync(buyer, loser.Detail.RfqId, Tag(loser), Ct);
        Assert.Equal("ISSUED", reused.Detail.Status);

        await using var db = fixture.CreateContext();
        Assert.Equal(2, await db.RfqItemSources.CountAsync(x => x.MaterialRequestItemId == data.Line1, Ct));
        Assert.Equal("0.000", (await Store.ListDemandAsync(buyer, data.Project.Id, new(), Ct))
            .Data.Single(x => x.MaterialRequestItemId == data.Line1).AvailableQuantity);

        async Task<(VersionedRfq Candidate, VersionedRfq? Value, string? Code)> AttemptIssue(VersionedRfq candidate)
        {
            try { return (candidate, await Store.IssueAsync(buyer, candidate.Detail.RfqId, Tag(candidate), Ct), null); }
            catch (RfqError error) { return (candidate, null, error.Code); }
        }
    }

    [PostgresFact]
    public async Task Can_cancel_a_completed_projects_rfq_and_expiry_does_not_revoke_an_issued_invitation()
    {
        var data = await SeedAsync();
        var clock = new RfqTestClock(Clock.GetUtcNow());
        var store = new PostgresRfqStore(clock, new ProjectTestContextFactory(fixture));
        var buyer = Actor(data.Buyer);
        var rfq = await store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.Line1, "1")]), Ct);
        var expiredCandidate = await store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.Line2, "1")]), Ct);
        var issued = await store.IssueAsync(buyer, rfq.Detail.RfqId, Tag(rfq), Ct);
        clock.Now = new DateTimeOffset(issued.Detail.SubmissionDeadline).AddHours(1);
        Assert.Equal("ISSUED", (await store.InvitedDetailAsync(Actor(data.Invited), rfq.Detail.RfqId, Ct)).Status);
        await Error(409, () => store.IssueAsync(buyer, expiredCandidate.Detail.RfqId, Tag(expiredCandidate), Ct), "RFQ_DEADLINE_PASSED");

        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.SingleAsync(p => p.Id == data.Project.Id, Ct);
            project.Complete();
            await db.SaveChangesAsync(Ct);
        }
        var completed = await store.BuyerDetailAsync(buyer, rfq.Detail.RfqId, Ct);
        Assert.True(completed.Detail.CanCancel);
        Assert.False((await store.ListBuyerAsync(buyer, data.Project.Id, new(), Ct)).CanCreate);
        Assert.Equal("CANCELLED", (await store.CancelAsync(buyer, rfq.Detail.RfqId, Tag(completed), Ct)).Detail.Status);
    }

    [PostgresFact]
    public async Task Https_api_scopes_bearer_reads_and_cookie_writes_and_returns_safe_supplier_projection()
    {
        var data = await SeedAsync();
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var buyer = factory.Client();
        using var invited = factory.Client();
        using var other = factory.Client();
        const string buyerRoute = "/api/v1/rfqs/";
        var projectRoute = $"/api/v1/projects/{data.Project.Id}/rfqs";
        Assert.Equal(HttpStatusCode.Unauthorized, (await buyer.GetAsync(projectRoute, Ct)).StatusCode);
        await data.Harness.BearerAsync(invited, data.Invited.Email);
        await data.Harness.BearerAsync(other, data.OtherSupplier.Email);
        Assert.Equal(HttpStatusCode.Forbidden, (await invited.GetAsync(projectRoute, Ct)).StatusCode);

        await ProjectApiHarness.CsrfAsync(buyer);
        var login = await buyer.PostAsJsonAsync("/api/v1/auth/login",
            new { email = data.Buyer.Email, password = AuthenticationHarness.Password }, Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        buyer.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var body = new
        {
            title = "Cement supply", currencyCode = "ILS", submissionDeadline = Clock.GetUtcNow().AddDays(1),
            sources = new[] { new { materialRequestItemId = data.Line1, allocatedQuantity = "2.500" } },
            supplierIds = new[] { data.SupplierId }
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync(projectRoute, body, Ct)).StatusCode);
        await ProjectApiHarness.CsrfAsync(buyer);
        using var created = await buyer.PostAsJsonAsync(projectRoute, body, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Contains("no-store", created.Headers.CacheControl!.ToString());
        var tag = created.Headers.ETag!.Tag;
        var detail = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = detail.GetProperty("rfqId").GetGuid();
        var read = await buyer.GetAsync(buyerRoute + id, Ct);
        Assert.Equal(tag, read.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NotFound, (await invited.GetAsync("/api/v1/supplier/rfqs/" + id, Ct)).StatusCode);

        using var issue = new HttpRequestMessage(HttpMethod.Post, buyerRoute + id + "/issue");
        issue.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(tag));
        Assert.Equal(HttpStatusCode.OK, (await buyer.SendAsync(issue, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/v1/supplier/rfqs/" + id, Ct)).StatusCode);
        var view = await invited.GetFromJsonAsync<JsonElement>("/api/v1/supplier/rfqs/" + id, Ct);
        Assert.Equal("ILS", view.GetProperty("currencyCode").GetString());
        Assert.Single(view.GetProperty("items").EnumerateArray());
        Assert.False(view.TryGetProperty("projectId", out _));
        Assert.False(view.TryGetProperty("sources", out _));
        Assert.False(view.TryGetProperty("suppliers", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await invited.GetAsync($"/api/v1/projects/{data.Project.Id}", Ct)).StatusCode);
    }

    [PostgresFact]
    public async Task Retained_rfq_history_prevents_migration_rollback()
    {
        var data = await SeedAsync();
        var buyer = Actor(data.Buyer);
        var draft = await Store.CreateAsync(buyer, data.Project.Id, Draft(data, [new(data.Line1, "1")]), Ct);
        var cancelled = await Store.CancelAsync(buyer, draft.Detail.RfqId, Tag(draft), Ct);
        await using var db = fixture.CreateContext();

        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261127142303_AddRfqs", Ct);
        try
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                migrator.MigrateAsync("20261123165723_AddMaterialRequestDecisions", Ct));
            Assert.Equal("P0001", error.SqlState);
            Assert.Contains("retained RFQ history", error.MessageText);
            Assert.Single(await db.RfqItemSources.ToArrayAsync(Ct));
            Assert.Equal(cancelled.Revision, (await Store.BuyerDetailAsync(buyer, draft.Detail.RfqId, Ct)).Revision);
        }
        finally
        {
            await migrator.MigrateAsync(cancellationToken: Ct);
        }
    }

    private static RfqActor Actor(User user) => new(user.Id, user.OrganizationId);
    private static string Tag(VersionedRfq value) => $"\"{value.Revision}\"";
    private static RfqDraft Draft(Scenario data, RfqSourceInput[] sources, string currency = "ILS") =>
        RfqDraftValidation.Parse("Cement supply", currency, Clock.GetUtcNow().AddDays(2).ToString("O"), sources, [data.SupplierId]);

    private static async Task Error(int status, Func<Task> action, string? code = null)
    {
        var error = await Assert.ThrowsAsync<RfqError>(action);
        Assert.Equal(status, error.Status);
        if (code is not null) Assert.Equal(code, error.Code);
    }

    private async Task<Scenario> SeedAsync()
    {
        await fixture.ResetAsync();
        var harness = new ProjectApiHarness(fixture);
        await harness.SeedAsync();
        var buyer = await harness.UserAsync("Procurement", [RoleCodes.ProcurementOfficer]);
        var nonMember = await harness.UserAsync("Unassigned procurement", [RoleCodes.ProcurementOfficer]);
        var engineer = await harness.UserAsync("Engineer", [RoleCodes.SiteEngineer]);
        var foreign = await harness.OrganizationAsync();
        var foreignBuyer = await harness.UserAsync("Other company procurement", [RoleCodes.ProcurementOfficer], foreign);
        var supplierOrg = await harness.OrganizationAsync(OrganizationType.Supplier);
        var otherSupplierOrg = await harness.OrganizationAsync(OrganizationType.Supplier);
        var invited = await harness.UserAsync("Invited supplier", [RoleCodes.Supplier], supplierOrg);
        var otherSupplier = await harness.UserAsync("Uninvited supplier", [RoleCodes.Supplier], otherSupplierOrg);

        var project = Project.Create(harness.Organization, harness.Manager, "RFQ fixture Project", Clock);
        project.AddMember(buyer, Clock);
        project.AddMember(engineer, Clock);
        var other = Project.Create(harness.Organization, harness.Manager, "Other RFQ fixture Project", Clock);
        other.AddMember(buyer, Clock);
        other.AddMember(engineer, Clock);
        var supplier = Supplier.Create(supplierOrg.Id, "Invited Supplier Co.");
        var category = MaterialCategory.Create("RFQ fixture materials");
        var cement = Material.Create(category.Id, "Cement", "bag", null);

        await using var db = fixture.CreateContext();
        db.AddRange(project, other, supplier, Supplier.Create(otherSupplierOrg.Id, "Uninvited Supplier Co."), category, cement);
        var first = AddRequest(project, true);
        var second = AddRequest(project, true);
        var pending = AddRequest(project, false);
        var otherSource = AddRequest(other, true);
        await db.SaveChangesAsync(Ct);
        return new(harness, project, buyer, harness.Manager, foreignBuyer, nonMember, invited, otherSupplier,
            supplier.Id, first, second, pending, otherSource);

        Guid AddRequest(Project owner, bool approved)
        {
            var request = MaterialRequest.Create(owner.Id, engineer.Id, null, Clock);
            var line = request.AddItem(cement, RequestedQuantity.FromStored(10.000m), "Grade 42");
            request.Submit();
            if (approved) db.Add(request.RecordDecision(MaterialRequestDecisionKind.Approved, harness.Manager.Id, null, Clock));
            db.Add(request);
            return line.Id;
        }
    }

    private sealed record Scenario(ProjectApiHarness Harness, Project Project, User Buyer, User Manager,
        User ForeignBuyer, User NonMember, User Invited, User OtherSupplier, Guid SupplierId,
        Guid Line1, Guid Line2, Guid DraftLine, Guid OtherProjectLine);

    private sealed class RfqTestClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
