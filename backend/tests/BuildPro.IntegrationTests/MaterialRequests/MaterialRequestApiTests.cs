using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Application.Authentication;
using BuildPro.Application.MaterialRequests;
using BuildPro.Application.Materials;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.MaterialRequests;
using BuildPro.Infrastructure.Materials;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildPro.IntegrationTests.MaterialRequests;

public sealed class MaterialRequestApiFactory(AuthenticationHarness harness, string environment = "Testing") : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextFactory<BuildProDbContext>>();
            services.AddSingleton<IDbContextFactory<BuildProDbContext>>(harness.Factory);
            services.RemoveAll<IAuthenticationStore>();
            services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();
            services.RemoveAll<ISessionClock>(); services.AddSingleton<ISessionClock>(harness.Clock);
            services.RemoveAll<SessionPolicy>(); services.AddSingleton(harness.Policy);
            services.RemoveAll<IMaterialRequestStore>(); services.RemoveAll<IMaterialRequestQueries>();
            services.AddScoped<IMaterialRequestStore>(_ => new PostgresMaterialRequestStore(harness.Factory, TimeProvider.System));
            services.AddScoped<IMaterialRequestQueries>(_ => new PostgresMaterialRequestQueries(harness.Factory));
            services.RemoveAll<IMaterialCatalogStore>();
            services.AddScoped<IMaterialCatalogStore>(_ => new PostgresMaterialCatalogStore(harness.Factory));
        });
    }

    public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
    { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
}

[Collection("PostgreSQL")]
public sealed partial class MaterialRequestApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ProjectApiHarness _h = null!;
    private MaterialRequestApiFactory _factory = null!;
    private User _engineer = null!, _otherEngineer = null!, _outsiderEngineer = null!, _procurement = null!;
    private Project _project = null!;
    private Material _cement = null!, _steel = null!;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        _h = new ProjectApiHarness(fixture);
        await _h.SeedAsync();
        _engineer = await _h.UserAsync("Owner Engineer", [RoleCodes.SiteEngineer]);
        _otherEngineer = await _h.UserAsync("Other Engineer", [RoleCodes.SiteEngineer]);
        _outsiderEngineer = await _h.UserAsync("Outsider Engineer", [RoleCodes.SiteEngineer]);
        _procurement = await _h.UserAsync("Member Procurement", [RoleCodes.ProcurementOfficer]);
        _project = await ProjectAsync(_engineer, _otherEngineer, _procurement);
        await using var db = fixture.CreateContext();
        var category = MaterialCategory.Create("Structural");
        db.Add(category);
        await db.SaveChangesAsync();
        _cement = Material.Create(category.Id, "Portland cement", "bag", null);
        _steel = Material.Create(category.Id, "Rebar 12 mm", "ton", "Grade 60");
        db.AddRange(_cement, _steel);
        await db.SaveChangesAsync();
        _factory = new MaterialRequestApiFactory(_h.Auth);
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private async Task<Project> ProjectAsync(params User[] members)
    {
        await using var db = fixture.CreateContext();
        var organization = await db.Organizations.SingleAsync(x => x.Id == _h.Organization.Id);
        var manager = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == _h.Manager.Id);
        var project = Project.Create(organization, manager, "Tower " + Guid.NewGuid().ToString("N")[..6], TimeProvider.System);
        foreach (var member in members)
            project.AddMember(await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == member.Id), TimeProvider.System);
        db.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    private async Task<HttpClient> As(User? user)
    {
        var client = _factory.Client();
        await _h.BearerAsync(client, user?.Email);
        return client;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static HttpRequestMessage Send(HttpMethod method, string path, string? json = null, string? etag = null)
    {
        var message = new HttpRequestMessage(method, path);
        if (json is not null) message.Content = Json(json);
        if (etag is not null) message.Headers.TryAddWithoutValidation("If-Match", etag);
        return message;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body, string? ETag)> Call(HttpClient client, HttpRequestMessage message)
    {
        using var response = await client.SendAsync(message);
        var text = await response.Content.ReadAsStringAsync();
        var body = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
        if (response.StatusCode != HttpStatusCode.Created && response.StatusCode != HttpStatusCode.OK && text.Length > 0)
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return (response.StatusCode, body, response.Headers.ETag?.ToString());
    }

    private static string Code(JsonElement problem) => problem.GetProperty("code").GetString()!;

    private string RequestsPath => $"/api/v1/projects/{_project.Id}/material-requests";

    private async Task<(string Id, string ETag)> DraftAsync(HttpClient client)
    {
        var created = await Call(client, Send(HttpMethod.Post, RequestsPath, "{}"));
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return (created.Body.GetProperty("materialRequestId").GetString()!, created.ETag!);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body, string? ETag)> AddAsync(HttpClient client, string id, string etag,
        Guid materialId, string quantity, string? specification = null) =>
        await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/items",
            JsonSerializer.Serialize(new { materialId, requestedQuantity = quantity, specification }), etag));

    [PostgresFact]
    public async Task Owner_engineer_drafts_edits_and_submits_with_exact_quantities_and_unit_snapshot()
    {
        using var client = await As(_engineer);
        var created = await Call(client, Send(HttpMethod.Post, RequestsPath, """{"requiredDate":"2026-12-01","taskId":null}"""));
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Matches("^\"mr-v1\\.[A-Za-z0-9_-]{43}\"$", created.ETag!);
        Assert.Equal("DRAFT", created.Body.GetProperty("status").GetString());
        Assert.Equal("2026-12-01", created.Body.GetProperty("requiredDate").GetString());
        Assert.Equal(_engineer.Id, created.Body.GetProperty("requestedByUserId").GetGuid());
        Assert.Empty(created.Body.GetProperty("items").EnumerateArray());
        var id = created.Body.GetProperty("materialRequestId").GetString()!;

        var added = await AddAsync(client, id, created.ETag!, _cement.Id, "250.500", "  Type I  ");
        Assert.Equal(HttpStatusCode.Created, added.Status);
        var item = Assert.Single(added.Body.GetProperty("items").EnumerateArray());
        Assert.Equal("250.500", item.GetProperty("requestedQuantity").GetString());   // exact scale preserved
        Assert.Equal("bag", item.GetProperty("unit").GetString());                    // server snapshot of DefaultUnit
        Assert.Equal("Type I", item.GetProperty("specification").GetString());        // Catalog trim policy
        Assert.NotEqual(created.ETag, added.ETag);                                      // line change => new aggregate tag

        var duplicate = await AddAsync(client, id, added.ETag!, _cement.Id, "1");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.Status);
        Assert.Equal("MATERIAL_REQUEST_ITEM_EXISTS", Code(duplicate.Body));

        var itemId = item.GetProperty("materialRequestItemId").GetString()!;
        var patched = await Call(client, Send(HttpMethod.Patch, $"/api/v1/material-request-items/{itemId}", """{"requestedQuantity":"999999999999999.999"}""", added.ETag));
        Assert.Equal(HttpStatusCode.OK, patched.Status);
        Assert.Equal("999999999999999.999", patched.Body.GetProperty("items")[0].GetProperty("requestedQuantity").GetString());
        Assert.Equal("Type I", patched.Body.GetProperty("items")[0].GetProperty("specification").GetString()); // omitted => unchanged
        var cleared = await Call(client, Send(HttpMethod.Patch, $"/api/v1/material-request-items/{itemId}", """{"specification":null}""", patched.ETag));
        Assert.Equal(JsonValueKind.Null, cleared.Body.GetProperty("items")[0].GetProperty("specification").ValueKind);

        var detail = await Call(client, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"));
        Assert.Equal(cleared.ETag, detail.ETag);                                         // write and read tags agree

        var submitted = await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: detail.ETag));
        Assert.Equal(HttpStatusCode.OK, submitted.Status);
        Assert.Equal("PENDING_APPROVAL", submitted.Body.GetProperty("status").GetString());

        // Submitted content is frozen.
        foreach (var attempt in new[]
                 {
                     Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/items", JsonSerializer.Serialize(new { materialId = _steel.Id, requestedQuantity = "1" }), submitted.ETag),
                     Send(HttpMethod.Patch, $"/api/v1/material-requests/{id}", """{"requiredDate":null}""", submitted.ETag),
                     Send(HttpMethod.Patch, $"/api/v1/material-request-items/{itemId}", """{"requestedQuantity":"2"}""", submitted.ETag),
                     Send(HttpMethod.Delete, $"/api/v1/material-request-items/{itemId}", etag: submitted.ETag),
                     Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: submitted.ETag)
                 })
        {
            var result = await Call(client, attempt);
            Assert.Equal(HttpStatusCode.Conflict, result.Status);
            Assert.Equal("MATERIAL_REQUEST_INVALID_TRANSITION", Code(result.Body));
        }
    }

    [PostgresFact]
    public async Task Zero_line_draft_is_valid_but_cannot_be_submitted_and_removed_lines_free_the_material()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        var empty = await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: etag));
        Assert.Equal((HttpStatusCode)422, empty.Status);
        Assert.Equal("MATERIAL_REQUEST_EMPTY", Code(empty.Body));

        var added = await AddAsync(client, id, etag, _steel.Id, "3");
        var itemId = added.Body.GetProperty("items")[0].GetProperty("materialRequestItemId").GetString()!;
        var removed = await Call(client, Send(HttpMethod.Delete, $"/api/v1/material-request-items/{itemId}", etag: added.ETag));
        Assert.Equal(HttpStatusCode.OK, removed.Status);
        Assert.Empty(removed.Body.GetProperty("items").EnumerateArray());
        var again = await AddAsync(client, id, removed.ETag!, _steel.Id, "4");
        Assert.Equal(HttpStatusCode.Created, again.Status);
        var gone = await Call(client, Send(HttpMethod.Patch, $"/api/v1/material-request-items/{itemId}", """{"requestedQuantity":"1"}""", again.ETag));
        Assert.Equal(HttpStatusCode.NotFound, gone.Status);
    }

    [PostgresTheory]
    [InlineData("0")] [InlineData("0.000")] [InlineData("01")] [InlineData(".5")] [InlineData("1.")] [InlineData("1.2345")]
    [InlineData("1e3")] [InlineData("-1")] [InlineData("+1")] [InlineData("1234567890123456")] [InlineData(" 1")] [InlineData("")]
    [InlineData("1,5")] [InlineData("NaN")] [InlineData("Infinity")] [InlineData("١")]
    public async Task Invalid_quantity_spellings_are_rejected_without_rounding(string quantity)
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        var result = await AddAsync(client, id, etag, _cement.Id, quantity);
        Assert.Equal((HttpStatusCode)422, result.Status);
        Assert.Equal("MATERIAL_REQUEST_VALIDATION_FAILED", Code(result.Body));
        Assert.True(result.Body.GetProperty("errors").TryGetProperty("requestedQuantity", out _));
    }

    [PostgresFact]
    public async Task Bodies_are_strict_and_deferred_fields_are_not_accepted()
    {
        using var client = await As(_engineer);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, RequestsPath, """{"priority":"HIGH"}"""))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, RequestsPath, """{"status":"APPROVED"}"""))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, RequestsPath, """{"requestedByUserId":"x"}"""))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, RequestsPath, """{"requiredDate":null,"requiredDate":null}"""))).Status);
        var task = await Call(client, Send(HttpMethod.Post, RequestsPath, $$"""{"taskId":"{{Guid.NewGuid()}}"}"""));
        Assert.Equal((HttpStatusCode)422, task.Status);
        Assert.True(task.Body.GetProperty("errors").TryGetProperty("taskId", out _));
        foreach (var date in new[] { "2026-13-01", "2026-02-30", "01/12/2026", "2026-12-01T00:00:00Z", "" })
            Assert.Equal((HttpStatusCode)422, (await Call(client, Send(HttpMethod.Post, RequestsPath, JsonSerializer.Serialize(new { requiredDate = date })))).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Call(client, new HttpRequestMessage(HttpMethod.Post, RequestsPath) { Content = new StringContent("{}", Encoding.UTF8, "text/plain") })).Status);

        var (id, etag) = await DraftAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/items",
            JsonSerializer.Serialize(new { materialId = _cement.Id, requestedQuantity = "1", unit = "kg" }), etag))).Status);   // unit is server-derived
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/items",
            $$"""{"materialId":"{{_cement.Id}}","requestedQuantity":1}""", etag))).Status);                                 // JSON number, not string
        var unknownMaterial = await AddAsync(client, id, etag, Guid.NewGuid(), "1");
        Assert.Equal((HttpStatusCode)422, unknownMaterial.Status);
        Assert.True(unknownMaterial.Body.GetProperty("errors").TryGetProperty("materialId", out _));
        var longSpec = await AddAsync(client, id, etag, _cement.Id, "1", new string('x', 2001));
        Assert.Equal((HttpStatusCode)422, longSpec.Status);
        var nul = await AddAsync(client, id, etag, _cement.Id, "1", "bad\0value");
        Assert.Equal((HttpStatusCode)422, nul.Status);
    }

    [PostgresFact]
    public async Task Every_mutation_after_creation_requires_the_current_strong_parent_etag()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        var missing = await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/items", JsonSerializer.Serialize(new { materialId = _cement.Id, requestedQuantity = "1" })));
        Assert.Equal((HttpStatusCode)428, missing.Status);
        Assert.Equal("MATERIAL_REQUEST_PRECONDITION_REQUIRED", Code(missing.Body));
        foreach (var malformed in new[] { "W/" + etag, "*", etag + ", " + etag, etag.Trim('"'), "\"p-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: malformed))).Status);

        var added = await AddAsync(client, id, etag, _cement.Id, "1");
        var stale = await AddAsync(client, id, etag, _steel.Id, "1");                     // based on the previous item set
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status);
        Assert.Equal("MATERIAL_REQUEST_VERSION_CONFLICT", Code(stale.Body));
        var staleSubmit = await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: etag));
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleSubmit.Status);
        var noOp = await Call(client, Send(HttpMethod.Patch, $"/api/v1/material-request-items/{added.Body.GetProperty("items")[0].GetProperty("materialRequestItemId").GetString()}",
            """{"requestedQuantity":"1.000"}""", added.ETag));                              // numerically equal => unchanged revision
        Assert.Equal(HttpStatusCode.OK, noOp.Status);
        Assert.Equal(added.ETag, noOp.ETag);
    }

    [PostgresFact]
    public async Task Readers_writers_and_concealment_follow_project_scope_and_ownership()
    {
        using var owner = await As(_engineer);
        var (id, etag) = await DraftAsync(owner);
        var path = $"/api/v1/material-requests/{id}";

        using var manager = await As(null);
        Assert.Equal(HttpStatusCode.OK, (await Call(manager, Send(HttpMethod.Get, path))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Call(manager, Send(HttpMethod.Get, RequestsPath))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(manager, Send(HttpMethod.Post, RequestsPath, "{}"))).Status);      // Manager decides in #35, never edits
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(manager, Send(HttpMethod.Post, $"{path}/submit", etag: etag))).Status);

        using var procurement = await As(_procurement);
        Assert.Equal(HttpStatusCode.OK, (await Call(procurement, Send(HttpMethod.Get, path))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(procurement, Send(HttpMethod.Post, RequestsPath, "{}"))).Status);

        using var other = await As(_otherEngineer);
        Assert.Equal(HttpStatusCode.OK, (await Call(other, Send(HttpMethod.Get, path))).Status);
        var foreignEdit = await AddAsync(other, id, etag, _cement.Id, "1");
        Assert.Equal(HttpStatusCode.Forbidden, foreignEdit.Status);                      // in scope, not the originator
        Assert.Equal("ACCESS_DENIED", Code(foreignEdit.Body));

        using var outsider = await As(_outsiderEngineer);                               // same organization, not a member
        Assert.Equal(HttpStatusCode.NotFound, (await Call(outsider, Send(HttpMethod.Get, path))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(outsider, Send(HttpMethod.Get, RequestsPath))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(outsider, Send(HttpMethod.Post, RequestsPath, "{}"))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(outsider, id, etag, _cement.Id, "1")).Status);

        var foreignOrg = await _h.OrganizationAsync();
        var foreignManager = await _h.UserAsync("Foreign Manager", [RoleCodes.Manager], foreignOrg);
        using var foreign = await As(foreignManager);
        var concealed = await Call(foreign, Send(HttpMethod.Get, path));
        Assert.Equal(HttpStatusCode.NotFound, concealed.Status);
        Assert.Equal("RESOURCE_NOT_FOUND", Code(concealed.Body));
        Assert.Equal(HttpStatusCode.NotFound, (await Call(foreign, Send(HttpMethod.Get, RequestsPath))).Status);

        var supplierOrg = await _h.OrganizationAsync(OrganizationType.Supplier);
        var supplier = await _h.UserAsync("Supplier", [RoleCodes.Supplier], supplierOrg);
        using var supplierClient = await As(supplier);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(supplierClient, Send(HttpMethod.Get, path))).Status);
        var admin = await _h.Auth.SeedAsync("mr-admin@example.test", platform: true);
        using var adminClient = await As(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(adminClient, Send(HttpMethod.Get, path))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.Client().GetAsync(path)).StatusCode);
    }

    [PostgresFact]
    public async Task Membership_removal_takes_effect_at_the_time_of_action()
    {
        using var owner = await As(_engineer);
        var (id, etag) = await DraftAsync(owner);
        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.Include(x => x.Members).SingleAsync(x => x.Id == _project.Id);
            db.ProjectMembers.Remove(project.RemoveMember(_engineer.Id));
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(owner, id, etag, _cement.Id, "1")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(owner, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"))).Status);
        await using (var db = fixture.CreateContext())
            Assert.Equal(_engineer.Id, (await db.MaterialRequests.SingleAsync(x => x.Id == Guid.Parse(id))).RequestedByUserId); // history kept
    }

    [PostgresFact]
    public async Task Modification_requested_is_editable_and_resubmittable_while_approved_and_rejected_are_immutable()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        var added = await AddAsync(client, id, etag, _cement.Id, "5");
        await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: added.ETag));

        // Issue #35 owns the decision commands; simulate its state outcome directly in the database.
        await SetStatusAsync(id, "MODIFICATION_REQUESTED");
        var returned = await Call(client, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"));
        var edited = await AddAsync(client, id, returned.ETag!, _steel.Id, "2.5");
        Assert.Equal(HttpStatusCode.Created, edited.Status);
        Assert.Equal("MODIFICATION_REQUESTED", edited.Body.GetProperty("status").GetString());
        var resubmitted = await Call(client, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: edited.ETag));
        Assert.Equal("PENDING_APPROVAL", resubmitted.Body.GetProperty("status").GetString());

        foreach (var terminal in new[] { "APPROVED", "REJECTED" })
        {
            await SetStatusAsync(id, terminal);
            var current = await Call(client, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"));
            var write = await Call(client, Send(HttpMethod.Patch, $"/api/v1/material-requests/{id}", """{"requiredDate":"2027-01-01"}""", current.ETag));
            Assert.Equal(HttpStatusCode.Conflict, write.Status);
            Assert.Equal("MATERIAL_REQUEST_INVALID_TRANSITION", Code(write.Body));
        }
    }

    [PostgresFact]
    public async Task Completed_projects_accept_no_new_material_request_writes()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.SingleAsync(x => x.Id == _project.Id);
            project.Complete();
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Call(client, Send(HttpMethod.Post, RequestsPath, "{}"))).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync(client, id, etag, _cement.Id, "1")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Call(client, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"))).Status);
    }

    [PostgresFact]
    public async Task Listing_is_scoped_paged_filtered_and_never_cached()
    {
        using var client = await As(_engineer);
        for (var i = 0; i < 3; i++) await DraftAsync(client);
        using var response = await client.GetAsync(RequestsPath + "?status=DRAFT&page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, page.GetProperty("data").GetArrayLength());
        Assert.Equal(3, page.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Equal(0, page.GetProperty("data")[0].GetProperty("itemCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(RequestsPath + "?status=OPEN")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(RequestsPath + "?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(RequestsPath + "?sort=name")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(RequestsPath + "?page=1&page=2")).StatusCode);
        using var detail = await client.GetAsync($"/api/v1/material-requests/{page.GetProperty("data")[0].GetProperty("materialRequestId").GetString()}");
        Assert.Equal("no-store", detail.Headers.CacheControl?.ToString());
    }

    [PostgresFact]
    public async Task Manager_pending_queue_enforces_project_scope_and_returns_versioned_detail()
    {
        using var owner = await As(_engineer);
        await DraftAsync(owner);
        var (id, etag) = await DraftAsync(owner);
        var item = await AddAsync(owner, id, etag, _cement.Id, "2");
        Assert.Equal(HttpStatusCode.Created, item.Status);
        var detailPath = $"/api/v1/material-requests/{id}";
        var submitted = await Call(owner, Send(HttpMethod.Post, detailPath + "/submit", etag: item.ETag));
        Assert.Equal(HttpStatusCode.OK, submitted.Status);

        const string filter = "?status=PENDING_APPROVAL&page=1&pageSize=25";
        var reviewer = await _h.UserAsync("Queue Manager", [RoleCodes.Manager]);
        using var manager = await As(reviewer);
        var queue = await Call(manager, Send(HttpMethod.Get, RequestsPath + filter));
        Assert.Equal(HttpStatusCode.OK, queue.Status);
        Assert.Equal(1, queue.Body.GetProperty("page").GetProperty("totalItems").GetInt64());
        var row = Assert.Single(queue.Body.GetProperty("data").EnumerateArray());
        Assert.Equal(id, row.GetProperty("materialRequestId").GetString());
        Assert.Equal("PENDING_APPROVAL", row.GetProperty("status").GetString());
        var detail = await Call(manager, Send(HttpMethod.Get, detailPath));
        Assert.Equal(HttpStatusCode.OK, detail.Status);
        Assert.Equal(submitted.ETag, detail.ETag);
        Assert.Equal("2", Assert.Single(detail.Body.GetProperty("items").EnumerateArray()).GetProperty("requestedQuantity").GetString());

        var otherProject = await ProjectAsync();
        var otherQueue = await Call(manager, Send(HttpMethod.Get, $"/api/v1/projects/{otherProject.Id}/material-requests{filter}"));
        Assert.Equal(HttpStatusCode.OK, otherQueue.Status);
        Assert.Empty(otherQueue.Body.GetProperty("data").EnumerateArray());
        var foreignReviewer = await _h.UserAsync("Foreign Queue Manager", [RoleCodes.Manager], await _h.OrganizationAsync());
        using var foreign = await As(foreignReviewer);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(foreign, Send(HttpMethod.Get, RequestsPath + filter))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(foreign, Send(HttpMethod.Get, detailPath))).Status);
    }

    [PostgresFact]
    public async Task Referenced_material_semantics_become_immutable_in_the_catalog()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        await AddAsync(client, id, etag, _cement.Id, "1");

        var officer = await _h.UserAsync("Catalog Officer", [RoleCodes.ProcurementOfficer]);
        using var catalog = await As(officer);
        using var material = await catalog.GetAsync($"/api/v1/materials/{_cement.Id}");
        var tag = material.Headers.ETag!.ToString();
        var rename = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/materials/{_cement.Id}") { Content = Json("""{"name":"Renamed cement"}""") };
        rename.Headers.TryAddWithoutValidation("If-Match", tag);
        using var renamed = await catalog.SendAsync(rename);
        Assert.Equal(HttpStatusCode.Conflict, renamed.StatusCode);
        Assert.Equal("MATERIAL_REFERENCED_IMMUTABLE", Code(await renamed.Content.ReadFromJsonAsync<JsonElement>()));

        // An unreferenced Material in the same catalog is still freely editable.
        using var steel = await catalog.GetAsync($"/api/v1/materials/{_steel.Id}");
        var steelRename = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/materials/{_steel.Id}") { Content = Json("""{"name":"Rebar 16 mm"}""") };
        steelRename.Headers.TryAddWithoutValidation("If-Match", steel.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await catalog.SendAsync(steelRename)).StatusCode);
    }

    [PostgresFact]
    public async Task Web_cookie_transport_requires_csrf_for_every_material_request_write()
    {
        using var client = _factory.Client();
        await ProjectApiHarness.CsrfAsync(client);
        using var login = await client.PostAsync("/api/v1/auth/login", JsonContent.Create(new { email = _engineer.Email, password = AuthenticationHarness.Password }));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var withoutCsrf = await client.PostAsync(RequestsPath, Json("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
        Assert.Equal("AUTH_CSRF_INVALID", Code(await withoutCsrf.Content.ReadFromJsonAsync<JsonElement>()));
        await ProjectApiHarness.CsrfAsync(client);
        using var withCsrf = await client.PostAsync(RequestsPath, Json("{}"));
        Assert.Equal(HttpStatusCode.Created, withCsrf.StatusCode);
    }

    [PostgresFact]
    public async Task Database_constraints_mirror_the_quantity_and_uniqueness_contract()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        await AddAsync(client, id, etag, _cement.Id, "1");
        await using var db = fixture.CreateContext();
        foreach (var quantity in new[] { "0", "1.2345", "1000000000000000", "-1" })
        {
            var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "UPDATE material_request_items SET requested_quantity = {0}::numeric WHERE material_request_id = {1}", quantity, Guid.Parse(id)));
            Assert.Equal("ck_material_request_items_quantity", error.ConstraintName);
        }
        var duplicate = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO material_request_items VALUES ({0}, {1}, {2}, 2, 'bag', NULL)", Guid.CreateVersion7(), Guid.Parse(id), _cement.Id));
        Assert.Equal("ux_material_request_items_request_material", duplicate.ConstraintName);
        var status = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE material_requests SET status = 'CLOSED' WHERE material_request_id = {0}", Guid.Parse(id)));
        Assert.Equal("ck_material_requests_status", status.ConstraintName);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private async Task SetStatusAsync(string id, string status)
    {
        await using var db = fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync("UPDATE material_requests SET status = {0} WHERE material_request_id = {1}", status, Guid.Parse(id));
    }
}
