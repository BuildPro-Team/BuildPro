using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Api.Authentication;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BuildPro.IntegrationTests.Projects;

[Collection("PostgreSQL")]
public sealed class ProjectApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task All_nine_operations_work_with_real_sessions_and_postgresql_for_bearer_and_cookie(bool cookie)
    {
        var h = await Setup();
        var engineer = await h.UserAsync("Engineer", [RoleCodes.SiteEngineer]);
        var procurement = await h.UserAsync("Procurement", [RoleCodes.ProcurementOfficer]);
        using var factory = new ProjectApiFactory(h.Auth);
        using var client = factory.Client();
        if (cookie)
        {
            await ProjectApiHarness.CsrfAsync(client);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = ProjectApiHarness.ManagerEmail, password = AuthenticationHarness.Password })).StatusCode);
            await ProjectApiHarness.CsrfAsync(client);
        }
        else
        {
            var login = await client.PostAsJsonAsync("/api/v1/auth/mobile/login", new { email = ProjectApiHarness.ManagerEmail, password = AuthenticationHarness.Password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            client.DefaultRequestHeaders.Authorization = new("Bearer", (await Body(login)).GetProperty("sessionToken").GetString());
        }
        var created = await Create(client, "\u3000Project α\t");
        var id = Id(created); var uri = Path(id);
        Assert.Equal(uri, created.Response.Headers.Location?.OriginalString);
        Assert.Equal("Project α", created.Body.GetProperty("name").GetString());
        Assert.Equal("ACTIVE", created.Body.GetProperty("status").GetString());
        Assert.Equal(h.Organization.Id, created.Body.GetProperty("organizationId").GetGuid());
        Assert.Equal(5, created.Body.EnumerateObject().Count());
        var detail = await client.GetAsync(uri); Assert.Equal(created.Response.Headers.ETag, detail.Headers.ETag);
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>("/api/v1/projects")).GetProperty("page").GetProperty("totalItems").GetInt64());
        var roster = await client.GetFromJsonAsync<JsonElement>(uri + "/members");
        var creator = Assert.Single(roster.GetProperty("data").EnumerateArray());
        Assert.Equal(h.Manager.Id, creator.GetProperty("userId").GetGuid());
        Assert.Equal(6, creator.EnumerateObject().Count());
        var eligible = await client.GetFromJsonAsync<JsonElement>(uri + "/eligible-members?sort=fullName");
        Assert.Equal(2, eligible.GetProperty("data").GetArrayLength());
        Assert.All(eligible.GetProperty("data").EnumerateArray(), x => Assert.Equal(3, x.EnumerateObject().Count()));
        var member = await Add(client, id, engineer.Id);
        Assert.Equal(member.Response.Headers.ETag!.ToString(), member.Body.GetProperty("etag").GetString());
        await Add(client, id, procurement.Id);
        using var reader = factory.Client(); await h.BearerAsync(reader, engineer.Email);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(uri)).StatusCode);
        using var buyer = factory.Client(); await h.BearerAsync(buyer, procurement.Email);
        Assert.Equal(HttpStatusCode.OK, (await buyer.GetAsync(uri)).StatusCode);
        var noOp = await client.SendAsync(Write(HttpMethod.Patch, uri, created.Response.Headers.ETag!.ToString(), new { name = " Project α " }));
        Assert.Equal(HttpStatusCode.OK, noOp.StatusCode); Assert.Equal(created.Response.Headers.ETag, noOp.Headers.ETag);
        var renamed = await client.SendAsync(Write(HttpMethod.Patch, uri, noOp.Headers.ETag!.ToString(), new { name = "Renamed" }));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode); Assert.NotEqual(noOp.Headers.ETag, renamed.Headers.ETag);
        var completed = await client.PostAsJsonAsync(uri + "/complete", new { expectedProjectRevision = renamed.Headers.ETag!.Tag.Trim('"') });
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode); Assert.Equal("COMPLETED", (await Body(completed)).GetProperty("status").GetString());
        await Problem(await client.SendAsync(Write(HttpMethod.Patch, uri, completed.Headers.ETag!.ToString(), new { name = "Blocked" })), 409, "PROJECT_INVALID_TRANSITION");
        await Problem(await client.PostAsJsonAsync(uri + "/complete", new { expectedProjectRevision = completed.Headers.ETag.Tag.Trim('"') }), 409, "PROJECT_INVALID_TRANSITION");
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Write(HttpMethod.Delete, uri + "/members/" + engineer.Id, member.Response.Headers.ETag!.ToString()))).StatusCode);
        await Problem(await reader.GetAsync(uri), 404, "RESOURCE_NOT_FOUND");
        await Add(client, id, engineer.Id); // completion does not prevent access administration
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(uri)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Write(HttpMethod.Delete, uri + "/members/" + h.Manager.Id, creator.GetProperty("etag").GetString()))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(uri + "/members")).StatusCode); // Manager authority survives self-removal
        await using var db = fixture.CreateContext();
        Assert.Equal(2, await db.ProjectMembers.CountAsync(x => x.ProjectId == id));
        Assert.Equal("Renamed", await db.Projects.Where(x => x.Id == id).Select(x => x.Name).SingleAsync());
    }

    [PostgresTheory]
    [InlineData(RoleCodes.SiteEngineer)]
    [InlineData(RoleCodes.ProcurementOfficer)]
    [InlineData(RoleCodes.Supplier)]
    [InlineData(RoleCodes.SystemAdministrator)]
    public async Task Roles_cannot_gain_management_or_implicit_resource_access(string role)
    {
        var h = await Setup(); var user = await h.UserAsync("Restricted", [role]);
        using var factory = new ProjectApiFactory(h.Auth); using var manager = factory.Client(); await h.BearerAsync(manager);
        var project = await Create(manager); var id = Id(project); var uri = Path(id);
        using var client = factory.Client(); await h.BearerAsync(client, user.Email);
        var buyer = role is RoleCodes.SiteEngineer or RoleCodes.ProcurementOfficer;
        await Problem(await client.GetAsync(uri), buyer ? 404 : 403, buyer ? "RESOURCE_NOT_FOUND" : "ACCESS_DENIED");
        var list = await client.GetAsync("/api/v1/projects");
        if (buyer) Assert.Equal(0, (await Body(list)).GetProperty("page").GetProperty("totalItems").GetInt64());
        else await Problem(list, 403, "ACCESS_DENIED");
        await Problem(await client.PostAsJsonAsync("/api/v1/projects", new { name = "Forbidden" }), 403, "ACCESS_DENIED");
        await Problem(await client.SendAsync(Write(HttpMethod.Patch, uri, project.Response.Headers.ETag!.ToString(), new { name = "Forbidden" })), 403, "ACCESS_DENIED");
        await Problem(await client.PostAsJsonAsync(uri + "/complete", new { expectedProjectRevision = project.Response.Headers.ETag.Tag.Trim('"') }), 403, "ACCESS_DENIED");
        await Problem(await client.GetAsync(uri + "/members"), 403, "ACCESS_DENIED");
        await Problem(await client.GetAsync(uri + "/eligible-members"), 403, "ACCESS_DENIED");
        await Problem(await client.PostAsJsonAsync(uri + "/members", new { userId = user.Id }), 403, "ACCESS_DENIED");
        await Problem(await client.SendAsync(Write(HttpMethod.Delete, uri + "/members/" + h.Manager.Id, "\"pm-v1." + new string('A', 43) + "\"")), 403, "ACCESS_DENIED");
        if (buyer)
        {
            await Add(manager, id, user.Id);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(uri)).StatusCode);
            Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>("/api/v1/projects")).GetProperty("page").GetProperty("totalItems").GetInt64());
        }
    }

    [PostgresFact]
    public async Task Multi_role_union_stays_inside_current_construction_organization_and_resource_scope()
    {
        var h = await Setup();
        var reader = await h.UserAsync("Union reader", [RoleCodes.Supplier, RoleCodes.SiteEngineer]);
        var manager = await h.UserAsync("Union Manager", [RoleCodes.SystemAdministrator, RoleCodes.Manager]);
        var foreignOrg = await h.OrganizationAsync();
        var foreign = await h.UserAsync("Foreign", [RoleCodes.Manager], foreignOrg);
        var supplierOrg = await h.OrganizationAsync(OrganizationType.Supplier);
        var misplaced = await h.UserAsync("Wrong context", [RoleCodes.Manager, RoleCodes.ProcurementOfficer], supplierOrg);
        using var factory = new ProjectApiFactory(h.Auth); using var owner = factory.Client(); await h.BearerAsync(owner);
        var project = await Create(owner); var id = Id(project); var uri = Path(id);
        using var client = factory.Client(); await h.BearerAsync(client, reader.Email);
        await Problem(await client.GetAsync(uri), 404, "RESOURCE_NOT_FOUND");
        await Add(owner, id, reader.Id); Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(uri)).StatusCode);
        await h.BearerAsync(client, manager.Email); Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(uri + "/members")).StatusCode);
        await h.BearerAsync(client, foreign.Email);
        await AssertConcealed(client, uri, project.Response.Headers.ETag!.ToString(), h.Manager.Id);
        var foreignProject = await Create(client, "Private foreign project");
        await Problem(await owner.PostAsJsonAsync(uri + "/members", new { userId = foreign.Id }), 404, "RESOURCE_NOT_FOUND");
        var ownList = await owner.GetFromJsonAsync<JsonElement>("/api/v1/projects?pageSize=1");
        Assert.Equal(1, ownList.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.DoesNotContain("Private foreign", ownList.ToString());
        var candidates = await owner.GetFromJsonAsync<JsonElement>(uri + "/eligible-members");
        Assert.DoesNotContain(candidates.GetProperty("data").EnumerateArray(), x => x.GetProperty("userId").GetGuid() == foreign.Id);
        await Problem(await owner.GetAsync(Path(Id(foreignProject)) + "/eligible-members"), 404, "RESOURCE_NOT_FOUND");
        await h.BearerAsync(client, misplaced.Email);
        await Problem(await client.GetAsync("/api/v1/projects"), 403, "ACCESS_DENIED");
        await Problem(await client.PostAsJsonAsync("/api/v1/projects", new { name = "Denied" }), 403, "ACCESS_DENIED");
        var platform = await h.Auth.SeedAsync("platform-projects@example.test", platform: true);
        await h.BearerAsync(client, platform.Email); await Problem(await client.GetAsync("/api/v1/projects"), 403, "ACCESS_DENIED");
    }

    [PostgresFact]
    public async Task Selector_and_direct_add_conceal_ineligible_users_and_roster_retains_dormant_members()
    {
        var h = await Setup(); var eligible = await h.UserAsync("Buyer", [RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer]);
        var inactive = await h.UserAsync("Inactive", [RoleCodes.SiteEngineer], status: UserStatus.Inactive);
        var supplier = await h.UserAsync("Supplier", [RoleCodes.Supplier]);
        var other = await h.UserAsync("Other", [RoleCodes.SiteEngineer], await h.OrganizationAsync());
        using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client);
        var project = await Create(client); var id = Id(project); var uri = Path(id);
        var selected = await client.GetFromJsonAsync<JsonElement>(uri + "/eligible-members");
        Assert.Equal(eligible.Id, Assert.Single(selected.GetProperty("data").EnumerateArray()).GetProperty("userId").GetGuid());
        foreach (var candidate in new[] { inactive.Id, supplier.Id, other.Id, Guid.CreateVersion7() })
            await Problem(await client.PostAsJsonAsync(uri + "/members", new { userId = candidate }), 404, "RESOURCE_NOT_FOUND");
        await Add(client, id, eligible.Id);
        await Problem(await client.PostAsJsonAsync(uri + "/members", new { userId = eligible.Id }), 409, "PROJECT_MEMBER_EXISTS");
        using var reader = factory.Client(); await h.BearerAsync(reader, eligible.Email);
        await ChangeUser(eligible.Id, u => u.ChangeStatus(UserStatus.Inactive));
        await Problem(await reader.GetAsync(uri), 401, "AUTH_REQUIRED");
        var roster = await client.GetFromJsonAsync<JsonElement>(uri + "/members");
        Assert.Contains(roster.GetProperty("data").EnumerateArray(), x => x.GetProperty("userId").GetGuid() == eligible.Id);
        await ChangeUser(eligible.Id, u => u.ChangeStatus(UserStatus.Active));
        await h.BearerAsync(reader, eligible.Email); Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(uri)).StatusCode);
        await using (var db = fixture.CreateContext())
        {
            var user = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == eligible.Id);
            foreach (var role in user.Roles.ToArray()) user.RemoveRole(role.RoleId);
            user.AssignRole(await db.Roles.SingleAsync(x => x.Code == RoleCodes.Supplier), TimeProvider.System);
            await db.SaveChangesAsync();
        }
        // Old sessions are revoked atomically, and a new Supplier-only session has no Project capability.
        await Problem(await reader.GetAsync(uri), 401, "AUTH_REQUIRED");
        await h.BearerAsync(reader, eligible.Email); await Problem(await reader.GetAsync(uri), 403, "ACCESS_DENIED");
    }

    [PostgresFact]
    public async Task Lists_scope_before_count_and_support_literal_search_filters_and_deterministic_pages()
    {
        var h = await Setup(); var reader = await h.UserAsync("Reader", [RoleCodes.SiteEngineer]);
        using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client);
        var a = await Create(client, "Alpha"); var b = await Create(client, "Beta%_\\"); var c = await Create(client, "Beta%_\\");
        await Create(client, "Hidden"); await Add(client, Id(a), reader.Id); await Add(client, Id(b), reader.Id);
        var complete = await client.PostAsJsonAsync(Path(Id(a)) + "/complete", new { expectedProjectRevision = a.Response.Headers.ETag!.Tag.Trim('"') });
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        var literal = await client.GetFromJsonAsync<JsonElement>("/api/v1/projects?search=" + Uri.EscapeDataString("\u3000%_\\\t") + "&pageSize=1");
        Assert.Equal(2, literal.GetProperty("page").GetProperty("totalItems").GetInt64());
        var next = await client.GetFromJsonAsync<JsonElement>("/api/v1/projects?search=" + Uri.EscapeDataString("%_\\") + "&pageSize=1&page=2");
        Assert.NotEqual(literal.GetProperty("data")[0].GetProperty("projectId").GetGuid(), next.GetProperty("data")[0].GetProperty("projectId").GetGuid());
        var filtered = await client.GetFromJsonAsync<JsonElement>("/api/v1/projects?status=COMPLETED&search=ALPHA");
        Assert.Equal(Id(a), Assert.Single(filtered.GetProperty("data").EnumerateArray()).GetProperty("projectId").GetGuid());
        using var member = factory.Client(); await h.BearerAsync(member, reader.Email);
        var page = await member.GetFromJsonAsync<JsonElement>("/api/v1/projects?pageSize=1&direction=desc");
        Assert.Equal(2, page.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Equal(Id(b), page.GetProperty("data")[0].GetProperty("projectId").GetGuid());
        var empty = await member.GetFromJsonAsync<JsonElement>("/api/v1/projects?search=Hidden");
        Assert.Equal(0, empty.GetProperty("data").GetArrayLength()); Assert.Equal(0, empty.GetProperty("page").GetProperty("totalPages").GetInt64());
        await Problem(await member.GetAsync(Path(Id(c))), 404, "RESOURCE_NOT_FOUND");
    }

    [PostgresFact]
    public async Task Revision_preconditions_races_and_removed_readded_grants_are_enforced()
    {
        var h = await Setup(); var target = await h.UserAsync("Target", [RoleCodes.SiteEngineer]);
        using var factory = new ProjectApiFactory(h.Auth); using var first = factory.Client(); using var second = factory.Client();
        await h.BearerAsync(first); await h.BearerAsync(second);
        var created = await Create(first); var id = Id(created); var uri = Path(id); var etag = created.Response.Headers.ETag!.ToString();
        await Problem(await first.SendAsync(Write(HttpMethod.Patch, uri, null, new { name = "Missing" })), 428, "PROJECT_PRECONDITION_REQUIRED");
        foreach (var invalid in new[] { "*", "W/" + etag, etag + "," + etag, etag.Trim('"'), "\"pm-v1." + new string('A', 43) + "\"" })
            await Problem(await first.SendAsync(Write(HttpMethod.Patch, uri, invalid, new { name = "Invalid" })), 400, "PROJECT_INVALID_REQUEST");
        var responses = await Task.WhenAll(first.SendAsync(Write(HttpMethod.Patch, uri, etag, new { name = "One" })), second.SendAsync(Write(HttpMethod.Patch, uri, etag, new { name = "Two" })));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK); await Problem(Assert.Single(responses, x => x.StatusCode == HttpStatusCode.PreconditionFailed), 412, "PROJECT_VERSION_CONFLICT");
        await Problem(await first.PostAsJsonAsync(uri + "/complete", new { expectedProjectRevision = etag.Trim('"') }), 409, "PROJECT_VERSION_CONFLICT");
        var other = await Create(first, "Other");
        await Problem(await first.SendAsync(Write(HttpMethod.Patch, Path(Id(other)), responses.Single(x => x.StatusCode == HttpStatusCode.OK).Headers.ETag!.ToString(), new { name = "Cross resource" })), 412, "PROJECT_VERSION_CONFLICT");
        var addRace = await Task.WhenAll(first.PostAsJsonAsync(uri + "/members", new { userId = target.Id }), second.PostAsJsonAsync(uri + "/members", new { userId = target.Id }));
        var added = Assert.Single(addRace, x => x.StatusCode == HttpStatusCode.Created);
        await Problem(Assert.Single(addRace, x => x.StatusCode == HttpStatusCode.Conflict), 409, "PROJECT_MEMBER_EXISTS");
        var memberUri = uri + "/members/" + target.Id; var memberTag = added.Headers.ETag!.ToString();
        await Problem(await first.SendAsync(Write(HttpMethod.Delete, memberUri, null)), 428, "PROJECT_PRECONDITION_REQUIRED");
        await Problem(await first.SendAsync(Write(HttpMethod.Delete, memberUri, etag)), 400, "PROJECT_INVALID_REQUEST");
        var removals = await Task.WhenAll(first.SendAsync(Write(HttpMethod.Delete, memberUri, memberTag)), second.SendAsync(Write(HttpMethod.Delete, memberUri, memberTag)));
        Assert.Single(removals, x => x.StatusCode == HttpStatusCode.NoContent);
        await Problem(Assert.Single(removals, x => x.StatusCode == HttpStatusCode.NotFound), 404, "RESOURCE_NOT_FOUND");
        var readded = await Add(first, id, target.Id); Assert.NotEqual(memberTag, readded.Response.Headers.ETag!.ToString());
        await Problem(await first.SendAsync(Write(HttpMethod.Delete, memberUri, memberTag)), 412, "PROJECT_VERSION_CONFLICT");
        await Add(first, Id(other), target.Id);
        await Problem(await first.SendAsync(Write(HttpMethod.Delete, Path(Id(other)) + "/members/" + target.Id, readded.Response.Headers.ETag.ToString())), 412, "PROJECT_VERSION_CONFLICT");
        var roster = await first.GetFromJsonAsync<JsonElement>(uri + "/members");
        Assert.Equal(readded.Response.Headers.ETag.ToString(), roster.GetProperty("data").EnumerateArray().Single(x => x.GetProperty("userId").GetGuid() == target.Id).GetProperty("etag").GetString());
    }

    [PostgresTheory]
    [InlineData("page=0")]
    [InlineData("page=2147483647&pageSize=100")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=wrong")]
    [InlineData("sort=fullName")]
    [InlineData("direction=sideways")]
    [InlineData("status=CANCELLED")]
    [InlineData("status=")]
    [InlineData("search=%00")]
    [InlineData("page=1&page=2")]
    [InlineData("organizationId=forged")]
    public async Task Invalid_query_is_sanitized_and_not_silently_ignored(string query)
    {
        var h = await Setup(); using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client);
        await Problem(await client.GetAsync("/api/v1/projects?" + query), 400, "PROJECT_INVALID_REQUEST");
    }

    [PostgresTheory]
    [InlineData("{\"name\":\"One\",\"name\":\"Two\"}", 400)]
    [InlineData("{\"Name\":\"One\"}", 400)]
    [InlineData("{\"name\":\"One\",\"status\":\"COMPLETED\"}", 400)]
    [InlineData("{\"name\":1}", 400)]
    [InlineData("[]", 400)]
    [InlineData("null", 400)]
    [InlineData("{", 400)]
    [InlineData("{}", 422)]
    [InlineData("{\"name\":null}", 422)]
    [InlineData("{\"name\":\" \"}", 422)]
    [InlineData("{\"name\":\"A\\u0000B\"}", 422)]
    [InlineData("{\"name\":\"A\\u0001B\"}", 422)]
    [InlineData("{\"name\":\"A\\u009FB\"}", 422)]
    [InlineData("{\"name\":\"\\uD800\"}", 400)]
    public async Task Strict_json_and_domain_validation_reject_unsafe_create_bodies(string json, int status)
    {
        var h = await Setup(); using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client);
        await Problem(await client.PostAsync("/api/v1/projects", new StringContent(json, Encoding.UTF8, "application/json")), status, status == 400 ? "PROJECT_INVALID_REQUEST" : "PROJECT_VALIDATION_FAILED");
        await using var db = fixture.CreateContext(); Assert.Empty(await db.Projects.ToListAsync());
    }

    [PostgresFact]
    public async Task Unicode_limits_command_shapes_media_and_body_limits_match_contract()
    {
        var h = await Setup(); using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client);
        var name = string.Concat(Enumerable.Repeat("😀", 200)); var created = await Create(client, "\u3000" + name + "\t");
        Assert.Equal(name, created.Body.GetProperty("name").GetString());
        await Problem(await client.PostAsJsonAsync("/api/v1/projects", new { name = name + "a" }), 422, "PROJECT_VALIDATION_FAILED");
        await Problem(await client.GetAsync("/api/v1/projects?search=" + Uri.EscapeDataString(name + "a")), 400, "PROJECT_INVALID_REQUEST");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects?search=" + Uri.EscapeDataString(name))).StatusCode);
        var uri = Path(Id(created));
        foreach (var path in new[] { "/api/v1/projects", uri, uri + "/complete", uri + "/members" })
        {
            var method = path == uri ? HttpMethod.Patch : HttpMethod.Post;
            await Problem(await client.SendAsync(new HttpRequestMessage(method, path) { Content = new StringContent("{}", Encoding.UTF8, "text/plain") }), 415, "PROJECT_UNSUPPORTED_MEDIA_TYPE");
            await Problem(await client.SendAsync(new HttpRequestMessage(method, path) { Content = new StringContent("{\"name\":\"" + new string('a', 17000) + "\"}", Encoding.UTF8, "application/json") }), 413, "PROJECT_PAYLOAD_TOO_LARGE");
        }
        await Problem(await client.PostAsJsonAsync(uri + "/complete", new { }), 422, "PROJECT_VALIDATION_FAILED");
        await Problem(await client.PostAsJsonAsync(uri + "/complete", new { expectedProjectRevision = created.Response.Headers.ETag!.ToString() }), 422, "PROJECT_VALIDATION_FAILED");
        await Problem(await client.PostAsJsonAsync(uri + "/members", new { }), 422, "PROJECT_VALIDATION_FAILED");
        await Problem(await client.PostAsJsonAsync(uri + "/members", new { userId = Guid.Empty }), 422, "PROJECT_VALIDATION_FAILED");
        await Problem(await client.PostAsJsonAsync(uri + "/members", new { userId = "invalid" }), 400, "PROJECT_INVALID_REQUEST");
        using var nonUtf8 = new StringContent("{}", Encoding.Unicode, "application/json");
        await Problem(await client.PostAsync("/api/v1/projects", nonUtf8), 415, "PROJECT_UNSUPPORTED_MEDIA_TYPE");
        using var deleteWithBody = Write(HttpMethod.Delete, uri + "/members/" + h.Manager.Id, "\"pm-v1." + new string('A', 43) + "\"", new { ignored = true });
        await Problem(await client.SendAsync(deleteWithBody), 400, "PROJECT_INVALID_REQUEST");
        await Problem(await client.GetAsync(uri + "/members?sort=name"), 400, "PROJECT_INVALID_REQUEST");
        await Problem(await client.GetAsync(uri + "/eligible-members?status=ACTIVE"), 400, "PROJECT_INVALID_REQUEST");
        await Problem(await client.GetAsync("/api/v1/projects/not-a-guid"), 400, "PROJECT_INVALID_REQUEST");
    }

    [PostgresFact]
    public async Task Auth_transport_csrf_origin_insecure_revocation_expiry_and_no_store_are_preserved()
    {
        var h = await Setup(); using var factory = new ProjectApiFactory(h.Auth); using var web = factory.Client();
        await Problem(await web.GetAsync("/api/v1/projects"), 401, "AUTH_REQUIRED");
        await ProjectApiHarness.CsrfAsync(web);
        Assert.Equal(HttpStatusCode.OK, (await web.PostAsJsonAsync("/api/v1/auth/login", new { email = ProjectApiHarness.ManagerEmail, password = AuthenticationHarness.Password })).StatusCode);
        web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await Problem(await web.PostAsJsonAsync("/api/v1/projects", new { name = "Missing CSRF" }), 400, "AUTH_CSRF_INVALID");
        await ProjectApiHarness.CsrfAsync(web); var created = await Create(web); var uri = Path(Id(created));
        web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await Problem(await web.SendAsync(Write(HttpMethod.Patch, uri, created.Response.Headers.ETag!.ToString(), new { name = "Missing CSRF" })), 400, "AUTH_CSRF_INVALID");
        await ProjectApiHarness.CsrfAsync(web); web.DefaultRequestHeaders.Add("Origin", "https://other.example.test");
        await Problem(await web.PostAsJsonAsync("/api/v1/projects", new { name = "Bad origin" }), 400, "AUTH_CSRF_INVALID"); web.DefaultRequestHeaders.Remove("Origin");
        var session = await h.Auth.LoginAsync(ProjectApiHarness.ManagerEmail);
        web.DefaultRequestHeaders.Authorization = new("Bearer", session.Secret);
        await Problem(await web.GetAsync(uri), 400, "AUTH_TRANSPORT_CONFLICT");
        using var mobile = factory.Client(); mobile.DefaultRequestHeaders.Authorization = new("Bearer", session.Secret);
        await Problem(await mobile.GetAsync("http://localhost/api/v1/projects"), 400, "AUTH_INVALID_REQUEST");
        Assert.Equal(HttpStatusCode.NoContent, (await mobile.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        await Problem(await mobile.GetAsync(uri), 401, "AUTH_REQUIRED");
        await h.BearerAsync(mobile); h.Auth.Clock.Advance(TimeSpan.FromMinutes(31));
        await Problem(await mobile.GetAsync(uri), 401, "AUTH_REQUIRED");
    }

    [PostgresFact]
    public async Task Foreground_project_routes_renew_due_session_activity_but_me_does_not()
    {
        var h = await Setup(); using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client);
        var created = await Create(client); var before = h.Auth.Factory.Writes.ActivityWrites;
        h.Auth.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(before, h.Auth.Factory.Writes.ActivityWrites);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Path(Id(created)))).StatusCode);
        Assert.Equal(before + 1, h.Auth.Factory.Writes.ActivityWrites);
        h.Auth.Factory.Writes.FailActivityWrites = true; h.Auth.Clock.Advance(TimeSpan.FromSeconds(61));
        await Problem(await client.GetAsync("/api/v1/projects"), 503, "AUTH_UNAVAILABLE");
    }

    [PostgresFact]
    public async Task Role_and_organization_revocation_affect_subsequent_requests()
    {
        var h = await Setup(); var manager = await h.UserAsync("Second Manager", [RoleCodes.Manager, RoleCodes.SiteEngineer]);
        using var factory = new ProjectApiFactory(h.Auth); using var client = factory.Client(); await h.BearerAsync(client, manager.Email);
        var project = await Create(client); var uri = Path(Id(project));
        await ChangeUser(manager.Id, u => u.RemoveRole(u.Roles.Single(x => x.Role.Code == RoleCodes.Manager).RoleId));
        await Problem(await client.GetAsync(uri), 401, "AUTH_REQUIRED");
        await h.BearerAsync(client, manager.Email); Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(uri)).StatusCode);
        await Problem(await client.PostAsJsonAsync("/api/v1/projects", new { name = "Revoked Manager" }), 403, "ACCESS_DENIED");
        await using (var db = fixture.CreateContext())
        { var org = await db.Organizations.SingleAsync(x => x.Id == h.Organization.Id); org.ChangeStatus(OrganizationStatus.Inactive); await db.SaveChangesAsync(); }
        await Problem(await client.GetAsync(uri), 401, "AUTH_REQUIRED");
    }

    [PostgresFact]
    public async Task Waiting_API_write_rechecks_current_manager_role_after_authentication()
    {
        var h = await Setup(); var observer = new ProjectWriteObserver(h.Manager.Id);
        using var factory = new ProjectApiFactory(h.Auth, projectFactory: new ProjectTestContextFactory(fixture, observer));
        using var client = factory.Client(); await h.BearerAsync(client);
        await using var blocker = fixture.CreateContext(); await using var transaction = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await blocker.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id={h.Organization.Id} FOR SHARE").ToListAsync();
        await blocker.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id={h.Manager.Id} FOR UPDATE").ToListAsync();
        var user = await blocker.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == h.Manager.Id);
        user.RemoveRole(user.Roles.Single().RoleId);
        var pending = client.PostAsJsonAsync("/api/v1/projects", new { name = "Must not commit" });
        await observer.Attempted.Task.WaitAsync(TimeSpan.FromSeconds(15)); Assert.False(pending.IsCompleted);
        await blocker.SaveChangesAsync(); await transaction.CommitAsync();
        await Problem(await pending.WaitAsync(TimeSpan.FromSeconds(15)), 403, "ACCESS_DENIED");
        await using var verify = fixture.CreateContext(); Assert.Empty(await verify.Projects.ToListAsync());
    }

    [PostgresFact]
    public async Task Actual_project_query_and_write_outages_are_sanitized_and_never_replayed()
    {
        var h = await Setup(); var fail = new FailingProjectCommands();
        using var factory = new ProjectApiFactory(h.Auth, projectFactory: new ProjectTestContextFactory(fixture, fail));
        using var client = factory.Client(); await h.BearerAsync(client);
        await Problem(await client.PostAsJsonAsync("/api/v1/projects", new { name = "Unavailable" }), 503, "PROJECT_UNAVAILABLE");
        Assert.Equal(1, fail.WriteAttempts);
        fail.FailReads = true;
        await Problem(await client.GetAsync("/api/v1/projects"), 503, "PROJECT_UNAVAILABLE");
        await using var db = fixture.CreateContext(); Assert.Empty(await db.Projects.ToListAsync()); Assert.Empty(await db.ProjectMembers.ToListAsync());
        using var unavailable = new ProjectApiFactory(h.Auth, unavailable: true); using var noStore = unavailable.Client(); await h.BearerAsync(noStore);
        await Problem(await noStore.GetAsync("/api/v1/projects"), 503, "PROJECT_UNAVAILABLE");
        h.Auth.Factory.Writes.FailSessionReads = true;
        await Problem(await client.GetAsync("/api/v1/projects"), 503, "AUTH_UNAVAILABLE");
    }

    private async Task<ProjectApiHarness> Setup() { var h = new ProjectApiHarness(fixture); await h.SeedAsync(); return h; }
    private async Task ChangeUser(Guid id, Action<User> change)
    { await using var db = fixture.CreateContext(); var user = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == id); change(user); await db.SaveChangesAsync(); }
    private static string Path(Guid id) => "/api/v1/projects/" + id;
    private static Guid Id(ApiValue value) => value.Body.GetProperty("projectId").GetGuid();
    private static async Task<JsonElement> Body(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();
    private static async Task<ApiValue> Create(HttpClient client, string name = "Project")
    { var response = await client.PostAsJsonAsync("/api/v1/projects", new { name }); Assert.Equal(HttpStatusCode.Created, response.StatusCode); Assert.True(response.Headers.CacheControl?.NoStore); return new(response, await Body(response)); }
    private static async Task<ApiValue> Add(HttpClient client, Guid projectId, Guid userId)
    { var response = await client.PostAsJsonAsync(Path(projectId) + "/members", new { userId }); Assert.Equal(HttpStatusCode.Created, response.StatusCode); return new(response, await Body(response)); }
    private static HttpRequestMessage Write(HttpMethod method, string uri, string? etag, object? body = null)
    { var message = new HttpRequestMessage(method, uri); if (body is not null) message.Content = JsonContent.Create(body); if (etag is not null) message.Headers.TryAddWithoutValidation("If-Match", etag); return message; }
    private static async Task Problem(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal((HttpStatusCode)status, response.StatusCode); Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await Body(response); Assert.Equal(code, body.GetProperty("code").GetString()); Assert.Equal(status, body.GetProperty("status").GetInt32()); Assert.False(string.IsNullOrEmpty(body.GetProperty("requestId").GetString()));
        var text = body.ToString(); Assert.DoesNotContain("Npgsql", text); Assert.DoesNotContain("Synthetic", text); Assert.DoesNotContain("PasswordHash", text);
    }
    private static async Task AssertConcealed(HttpClient client, string uri, string projectEtag, Guid userId)
    {
        await Problem(await client.GetAsync(uri), 404, "RESOURCE_NOT_FOUND");
        await Problem(await client.GetAsync(uri + "/members"), 404, "RESOURCE_NOT_FOUND");
        await Problem(await client.GetAsync(uri + "/eligible-members"), 404, "RESOURCE_NOT_FOUND");
        await Problem(await client.SendAsync(Write(HttpMethod.Patch, uri, projectEtag, new { name = "Hidden" })), 404, "RESOURCE_NOT_FOUND");
        await Problem(await client.PostAsJsonAsync(uri + "/complete", new { expectedProjectRevision = projectEtag.Trim('"') }), 404, "RESOURCE_NOT_FOUND");
        await Problem(await client.PostAsJsonAsync(uri + "/members", new { userId }), 404, "RESOURCE_NOT_FOUND");
        await Problem(await client.SendAsync(Write(HttpMethod.Delete, uri + "/members/" + userId, "\"pm-v1." + new string('A', 43) + "\"")), 404, "RESOURCE_NOT_FOUND");
    }
    private sealed record ApiValue(HttpResponseMessage Response, JsonElement Body);
    private sealed class ProjectWriteObserver(Guid target) : DbCommandInterceptor
    {
        public TaskCompletionSource Attempted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        { if (command.CommandText.Contains("FROM users", StringComparison.Ordinal) && command.CommandText.Contains("FOR SHARE", StringComparison.Ordinal) && command.Parameters.Cast<DbParameter>().Any(x => x.Value is Guid id && id == target)) Attempted.TrySetResult(); return ValueTask.FromResult(result); }
    }
    private sealed class FailingProjectCommands : DbCommandInterceptor
    {
        public bool FailReads { get; set; }
        public int WriteAttempts { get; private set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            if (command.CommandText.Contains("INSERT INTO projects", StringComparison.Ordinal)) { WriteAttempts++; throw new NpgsqlException("Synthetic Project outage.", new TimeoutException()); }
            if (FailReads && command.CommandText.Contains("FROM projects", StringComparison.Ordinal)) throw new NpgsqlException("Synthetic Project read outage.");
            return ValueTask.FromResult(result);
        }
    }
}
