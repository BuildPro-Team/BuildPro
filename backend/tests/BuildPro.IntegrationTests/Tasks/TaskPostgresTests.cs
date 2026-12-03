using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Application.Projects;
using BuildPro.Application.Materials;
using BuildPro.Infrastructure.Materials;
using BuildPro.Application.Tasks;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Projects;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.MaterialRequests;
using BuildPro.IntegrationTests.Projects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.Tasks;

[Collection("PostgreSQL")]
public sealed class TaskPostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private const string Prefix = "/api/v1";

    [PostgresFact]
    public async Task Lifecycle_requirements_and_project_guards_use_authorized_current_members()
    {
        var data = await Seed();
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var manager = factory.Client();
        using var engineer = factory.Client();
        using var peer = factory.Client();
        using var procurement = factory.Client();
        using var foreign = factory.Client();
        using var supplier = factory.Client();
        await ProjectApiHarness.CsrfAsync(manager);
        using var login = await manager.PostAsJsonAsync(Prefix + "/auth/login", new { email = data.Harness.Manager.Email, password = AuthenticationHarness.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await ProjectApiHarness.CsrfAsync(manager);
        await data.Harness.BearerAsync(engineer, data.Engineer.Email);
        await data.Harness.BearerAsync(peer, data.Peer.Email);
        await data.Harness.BearerAsync(procurement, data.Procurement.Email);
        await data.Harness.BearerAsync(foreign, data.Foreign.Email);
        await data.Harness.BearerAsync(supplier, data.Supplier.Email);

        var project = Prefix + $"/projects/{data.Project.Id:D}";
        var list = project + "/tasks";
        using var outside = await Send(manager, HttpMethod.Post, list, new { title = "Wrong assignment", assignedToUserId = data.Foreign.Id });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, outside.StatusCode);
        using var duplicate = new HttpRequestMessage(HttpMethod.Post, list)
        { Content = new StringContent("""{"title":"First","title":"Second"}""", Encoding.UTF8, "application/json") };
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.SendAsync(duplicate)).StatusCode);
        using var creation = await Send(manager, HttpMethod.Post, list,
            new { title = "  Concrete placement  ", assignedToUserId = data.Engineer.Id, dueDate = "2020-01-02" });
        Assert.Equal(HttpStatusCode.Created, creation.StatusCode);
        var created = (await creation.Content.ReadFromJsonAsync<TaskView>())!;
        Assert.Equal("Concrete placement", created.Title);
        var path = Prefix + $"/tasks/{created.TaskId:D}";
        Assert.Equal(HttpStatusCode.NotFound, (await foreign.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supplier.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(procurement, HttpMethod.Post, path + "/start")).StatusCode);
        Assert.False((await procurement.GetFromJsonAsync<TaskView>(path))!.CanOperate);
        Assert.True((await engineer.GetFromJsonAsync<TaskView>(path))!.CanOperate);
        Assert.False((await peer.GetFromJsonAsync<TaskView>(path))!.CanOperate);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(peer, HttpMethod.Post, path + "/start")).StatusCode);
        await Problem(await Send(engineer, HttpMethod.Post, path + "/start"), 428, "TASK_PRECONDITION_REQUIRED");
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(engineer, HttpMethod.Patch, path, new { title = "Forbidden" })).StatusCode);

        var projectTag = await Tag(manager, project);
        var completionBody = new { expectedProjectRevision = projectTag.Trim('"') };
        await Problem(await Send(manager, HttpMethod.Post, project + "/complete", completionBody), 409, "PROJECT_HAS_UNFINISHED_TASKS");
        var members = await manager.GetFromJsonAsync<JsonElement>(project + "/members");
        var memberTag = members.GetProperty("data").EnumerateArray().Single(row => row.GetProperty("userId").GetGuid() == data.Engineer.Id)
            .GetProperty("etag").GetString();
        var removal = project + $"/members/{data.Engineer.Id:D}";
        await Problem(await Send(manager, HttpMethod.Delete, removal, tag: memberTag), 409, "PROJECT_MEMBER_ASSIGNED_TASK");

        var engineerTag = await Tag(engineer, path);
        await Problem(await Send(engineer, HttpMethod.Post, path + "/complete", tag: engineerTag), 409, "TASK_INVALID_TRANSITION");
        var requirements = path + "/material-requirements";
        using var add = await Send(engineer, HttpMethod.Post, requirements, new { materialId = data.Material.Id, requiredQuantity = "0.250" });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        var requirement = (await add.Content.ReadFromJsonAsync<TaskRequirementView>())!;
        Assert.Equal("kg", requirement.Unit);
        Assert.Equal("0.250", requirement.RequiredQuantity);
        Assert.Equal(add.Headers.ETag!.Tag, requirement.Etag);
        await Problem(await Send(engineer, HttpMethod.Post, requirements,
            new { materialId = data.Material.Id, requiredQuantity = "1" }), 409, "TASK_MATERIAL_REQUIREMENT_EXISTS");
        var line = Prefix + $"/task-material-requirements/{requirement.TaskMaterialRequirementId:D}";
        using var changed = await Send(engineer, HttpMethod.Patch, line, new { requiredQuantity = "2" }, requirement.Etag);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        await Problem(await Send(engineer, HttpMethod.Patch, line, new { requiredQuantity = "3" }, requirement.Etag), 412, "TASK_VERSION_CONFLICT");

        await AssertCatalogReferenceGuard(data);

        using var started = await Send(engineer, HttpMethod.Post, path + "/start", tag: engineerTag);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        await Problem(await Send(engineer, HttpMethod.Post, path + "/start", tag: engineerTag), 412, "TASK_VERSION_CONFLICT");
        var dashboard = await engineer.GetFromJsonAsync<JsonElement>(Prefix + "/dashboard?role=SITE_ENGINEER");
        Assert.Equal(1, dashboard.GetProperty("counts").GetProperty("tasksInProgress").GetInt32());
        Assert.Equal(1, dashboard.GetProperty("counts").GetProperty("overdueTasks").GetInt32());

        await using (var db = fixture.CreateContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == data.Engineer.Id);
            user.ChangeStatus(UserStatus.Inactive);
            await db.SaveChangesAsync();
        }
        await Problem(await Send(manager, HttpMethod.Post, path + "/complete", tag: await Tag(manager, path)),
            409, "TASK_ASSIGNEE_REQUIRED");
        using var reassigned = await Send(manager, HttpMethod.Patch, path, new { assignedToUserId = data.Peer.Id }, await Tag(manager, path));
        Assert.Equal(HttpStatusCode.OK, reassigned.StatusCode);
        using var done = await Send(peer, HttpMethod.Post, path + "/complete", tag: await Tag(peer, path));
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Equal("COMPLETED", (await done.Content.ReadFromJsonAsync<TaskView>())!.Status);
        await Problem(await Send(manager, HttpMethod.Patch, path, new { title = "Change" }, await Tag(manager, path)), 409, "TASK_IMMUTABLE");
        Assert.Equal(HttpStatusCode.OK, (await Send(manager, HttpMethod.Post, project + "/complete", completionBody)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await peer.GetAsync(path)).StatusCode);
    }

    [PostgresFact]
    public async Task Draft_task_link_requires_same_project_and_remains_fixed_after_first_submission()
    {
        var data = await Seed();
        var store = new PostgresProjectStore(new ProjectTestContextFactory(fixture), TimeProvider.System);
        var create = await store.CreateAsync(new(data.Harness.Manager.Id, data.Harness.Manager.OrganizationId), "Other Project");
        var other = create.Value!.Project.Value.ProjectId;
        using var factory = new MaterialRequestApiFactory(data.Harness.Auth);
        using var manager = factory.Client();
        using var engineer = factory.Client();
        await data.Harness.BearerAsync(manager, data.Harness.Manager.Email);
        await data.Harness.BearerAsync(engineer, data.Engineer.Email);
        var project = Prefix + $"/projects/{data.Project.Id:D}";
        async Task<Guid> TaskIn(string path)
        {
            using var response = await Send(manager, HttpMethod.Post, path + "/tasks", new { title = "Task for request" });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<TaskView>())!.TaskId;
        }
        var same = await TaskIn(project);
        var cross = await TaskIn(Prefix + $"/projects/{other:D}");
        var requestPath = project + "/material-requests";
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await Send(engineer, HttpMethod.Post, requestPath, new { taskId = cross })).StatusCode);
        using var draft = await Send(engineer, HttpMethod.Post, requestPath, new { taskId = same });
        Assert.Equal(HttpStatusCode.Created, draft.StatusCode);
        var body = await draft.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(same, body.GetProperty("taskId").GetGuid());
        var path = Prefix + $"/material-requests/{body.GetProperty("materialRequestId").GetGuid():D}";
        using var clear = await Send(engineer, HttpMethod.Patch, path, new { taskId = (Guid?)null }, draft.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await clear.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("taskId").ValueKind);
        using var relink = await Send(engineer, HttpMethod.Patch, path, new { taskId = same }, clear.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, relink.StatusCode);
        var add = await Send(engineer, HttpMethod.Post, path + "/items",
            new { materialId = data.Material.Id, requestedQuantity = "1" }, relink.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        var submit = await Send(engineer, HttpMethod.Post, path + "/submit", tag: add.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        var returned = await Send(manager, HttpMethod.Post, path + "/request-modification",
            new { comments = "Check quantity" }, submit.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await Send(engineer, HttpMethod.Patch, path, new { taskId = (Guid?)null }, returned.Headers.ETag!.Tag)).StatusCode);
        Assert.Equal(same, (await engineer.GetFromJsonAsync<JsonElement>(path)).GetProperty("taskId").GetGuid());
    }

    [PostgresFact]
    public async Task Project_completion_and_task_creation_serialize_and_only_one_can_succeed()
    {
        var data = await Seed();
        using var factory = new ProjectApiFactory(data.Harness.Auth);
        using var manager = factory.Client();
        await data.Harness.BearerAsync(manager, data.Harness.Manager.Email);
        var path = Prefix + $"/projects/{data.Project.Id:D}";
        var tag = await Tag(manager, path);
        var results = await Task.WhenAll(
            Send(manager, HttpMethod.Post, path + "/complete", new { expectedProjectRevision = tag.Trim('"') }),
            Send(manager, HttpMethod.Post, path + "/tasks", new { title = "Concurrent task" }));
        Assert.Single(results, response => response.IsSuccessStatusCode);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(results[1].IsSuccessStatusCode ? 1 : 0, (await manager.GetFromJsonAsync<TaskPage>(path + "/tasks"))!.Page.TotalItems);
    }

    private async Task AssertCatalogReferenceGuard(Scenario data)
    {
        var store = new PostgresMaterialCatalogStore(new ProjectTestContextFactory(fixture));
        var actor = new MaterialCatalogActor(data.Procurement.Id, data.Procurement.OrganizationId);
        var current = (await store.GetMaterialAsync(data.Material.Id, default)).Value!;
        var editUnit = new MaterialUpdateCommand(new(false, null, false, null, true, "ton", false, null));
        var result = await store.UpdateMaterialAsync(actor, data.Material.Id, current.Revision, editUnit, default);
        Assert.Equal(MaterialCatalogErrorCodes.MaterialReferenced, result.Error?.Code);
        var unused = Material.Create(data.Material.MaterialCategoryId, "Unused mortar", "bag", null);
        await using (var db = fixture.CreateContext())
        {
            db.Materials.Add(unused);
            await db.SaveChangesAsync();
        }
        var unusedRevision = (await store.GetMaterialAsync(unused.Id, default)).Value!.Revision;
        Assert.Null((await store.UpdateMaterialAsync(actor, unused.Id, unusedRevision, editUnit, default)).Error);
    }

    private async Task<Scenario> Seed()
    {
        await fixture.ResetAsync();
        var harness = new ProjectApiHarness(fixture);
        await harness.SeedAsync();
        var engineer = await harness.UserAsync("Assigned Engineer", [RoleCodes.SiteEngineer]);
        var peer = await harness.UserAsync("Another Engineer", [RoleCodes.SiteEngineer]);
        var procurement = await harness.UserAsync("Procurement Officer", [RoleCodes.ProcurementOfficer]);
        var foreign = await harness.UserAsync("Foreign Manager", [RoleCodes.Manager], await harness.OrganizationAsync());
        var supplier = await harness.UserAsync("Supplier account", [RoleCodes.Supplier], await harness.OrganizationAsync(OrganizationType.Supplier));
        var project = Project.Create(harness.Organization, harness.Manager, "Task fixture", TimeProvider.System);
        project.AddMember(engineer, TimeProvider.System);
        project.AddMember(peer, TimeProvider.System);
        project.AddMember(procurement, TimeProvider.System);
        var category = MaterialCategory.Create("Cement");
        var material = Material.Create(category.Id, "Cement", "kg", null);
        await using var db = fixture.CreateContext();
        db.AddRange(project, category, material);
        await db.SaveChangesAsync();
        return new(harness, project, engineer, peer, procurement, foreign, supplier, material);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object? body = null, string? tag = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (tag is not null) request.Headers.TryAddWithoutValidation("If-Match", tag);
        return await client.SendAsync(request);
    }

    private static async Task<string> Tag(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response.Headers.ETag!.Tag;
    }

    private static async Task Problem(HttpResponseMessage response, int status, string code)
    {
        using (response)
        {
            Assert.Equal(status, (int)response.StatusCode);
            var details = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(code, details.GetProperty("code").GetString());
        }
    }

    private sealed record Scenario(ProjectApiHarness Harness, Project Project, User Engineer, User Peer,
        User Procurement, User Foreign, User Supplier, Material Material);
}
