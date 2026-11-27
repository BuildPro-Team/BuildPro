using System.Net;
using System.Text.Json;
using BuildPro.Domain.Identity;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.IntegrationTests.MaterialRequests;

public sealed partial class MaterialRequestApiTests
{
    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Manager_precedence_preserves_reads_and_denies_every_requester_write(bool returned)
    {
        using var engineer = await As(_engineer);
        var (id, revision) = await DraftAsync(engineer);
        var added = await AddAsync(engineer, id, revision, _cement.Id, "2");
        Assert.Equal(HttpStatusCode.Created, added.Status);
        var path = $"/api/v1/material-requests/{id}";
        var linePath = "/api/v1/material-request-items/" +
            added.Body.GetProperty("items")[0].GetProperty("materialRequestItemId").GetString();
        if (returned)
        {
            Assert.Equal(HttpStatusCode.OK,
                (await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: added.ETag))).Status);
            await SetStatusAsync(id, "MODIFICATION_REQUESTED");
        }

        var organizationProject = await ProjectAsync();
        await using (var db = fixture.CreateContext())
        {
            var owner = await db.Users.Include(user => user.Roles).ThenInclude(role => role.Role)
                .SingleAsync(user => user.Id == _engineer.Id);
            owner.AssignRole(await db.Roles.SingleAsync(role => role.Code == RoleCodes.Manager), TimeProvider.System);
            await db.SaveChangesAsync();
        }

        using var managerEngineer = await As(_engineer);
        var initial = await Call(managerEngineer, Send(HttpMethod.Get, path));
        Assert.Equal(HttpStatusCode.OK, initial.Status);
        var ownList = await Call(managerEngineer, Send(HttpMethod.Get, RequestsPath));
        Assert.Equal(HttpStatusCode.OK, ownList.Status);
        Assert.Single(ownList.Body.GetProperty("data").EnumerateArray());
        var otherProjectPath = $"/api/v1/projects/{organizationProject.Id}/material-requests";
        Assert.Equal(HttpStatusCode.OK, (await Call(managerEngineer, Send(HttpMethod.Get, otherProjectPath))).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Call(managerEngineer, Send(HttpMethod.Post, otherProjectPath, "{}"))).Status);

        var foreignOrganization = await _h.OrganizationAsync();
        var outsider = await _h.UserAsync("Foreign dual role", [RoleCodes.Manager, RoleCodes.SiteEngineer], foreignOrganization);
        using var foreign = await As(outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(foreign, Send(HttpMethod.Get, path))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(foreign, Send(HttpMethod.Get, RequestsPath))).Status);

        var commands = new (HttpMethod Method, string Path, string? Json, string? Tag)[]
        {
            (HttpMethod.Post, RequestsPath, "{}", null),
            (HttpMethod.Patch, path, """{"requiredDate":"2027-01-02"}""", initial.ETag),
            (HttpMethod.Post, path + "/items", JsonSerializer.Serialize(new { materialId = _steel.Id, requestedQuantity = "1" }), initial.ETag),
            (HttpMethod.Patch, linePath, """{"requestedQuantity":"4"}""", initial.ETag),
            (HttpMethod.Delete, linePath, null, initial.ETag),
            (HttpMethod.Post, path + "/submit", null, initial.ETag)
        };
        foreach (var command in commands)
        {
            var denied = await Call(managerEngineer, Send(command.Method, command.Path, command.Json, command.Tag));
            Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
            Assert.Equal("ACCESS_DENIED", Code(denied.Body));
            var concealed = await Call(foreign, Send(command.Method, command.Path, command.Json, command.Tag));
            Assert.Equal((HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND"), (concealed.Status, Code(concealed.Body)));
        }
        var final = await Call(managerEngineer, Send(HttpMethod.Get, path));
        Assert.Equal(initial.ETag, final.ETag);
        Assert.Equal(initial.Body.GetRawText(), final.Body.GetRawText());
        var finalList = await Call(managerEngineer, Send(HttpMethod.Get, RequestsPath));
        Assert.Equal(ownList.Body.GetRawText(), finalList.Body.GetRawText());
    }
}
