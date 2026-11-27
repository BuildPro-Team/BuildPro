using System.Net;
using System.Net.Http.Json;
using BuildPro.Domain.Identity;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Projects;

namespace BuildPro.IntegrationTests.MaterialRequests;

public sealed partial class MaterialRequestApiTests
{
    [PostgresFact]
    public async Task Engineer_submits_manager_returns_and_approves_and_only_eligible_actors_read_history()
    {
        using var engineer = await As(_engineer);
        using var manager = await As(null);
        using var peer = await As(_otherEngineer);
        using var anonymous = _factory.Client();
        using var outside = await As(await _h.UserAsync("Outside Manager", [RoleCodes.Manager], await _h.OrganizationAsync()));
        var (id, tag) = await DraftAsync(engineer);
        var path = $"/api/v1/material-requests/{id}";
        var item = await AddAsync(engineer, id, tag, _cement.Id, "2.50");
        var sent = await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: item.ETag));
        Assert.Equal(HttpStatusCode.OK, sent.Status);
        Assert.Equal("PENDING_APPROVAL", sent.Body.GetProperty("status").GetString());

        var pendingTag = sent.ETag!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call(anonymous, Send(HttpMethod.Get, path + "/decisions"))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(engineer, Send(HttpMethod.Post, path + "/approve", "{}"))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(outside, Send(HttpMethod.Post, path + "/approve", "{}"))).Status);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Call(manager, Send(HttpMethod.Post, path + "/approve", "{}"))).Status);

        var blank = await Call(manager, Send(HttpMethod.Post, path + "/request-modification", """{"comments":"  "}""", pendingTag));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blank.Status);
        Assert.True(blank.Body.GetProperty("errors").TryGetProperty("comments", out _));

        var returned = await Call(manager, Send(HttpMethod.Post, path + "/request-modification",
            """{"comments":"  Check quantity  "}""", pendingTag));
        Assert.Equal(HttpStatusCode.OK, returned.Status);
        Assert.Equal("MODIFICATION_REQUESTED", returned.Body.GetProperty("status").GetString());
        Assert.NotEqual(pendingTag, returned.ETag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Call(manager, Send(HttpMethod.Post, path + "/approve", "{}", pendingTag))).Status);

        var revised = await Call(engineer, Send(HttpMethod.Patch, path, """{"requiredDate":"2027-03-15"}""", returned.ETag));
        Assert.Equal(HttpStatusCode.OK, revised.Status);
        var resubmitted = await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: revised.ETag));
        Assert.Equal(HttpStatusCode.OK, resubmitted.Status);

        using var cookieManager = _factory.Client();
        await ProjectApiHarness.CsrfAsync(cookieManager);
        using var login = await cookieManager.PostAsJsonAsync("/api/v1/auth/login",
            new { email = _h.Manager.Email, password = AuthenticationHarness.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        cookieManager.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var missingCsrf = await Call(cookieManager, Send(HttpMethod.Post, path + "/approve", "{}", resubmitted.ETag));
        Assert.Equal("AUTH_CSRF_INVALID", Code(missingCsrf.Body));
        await ProjectApiHarness.CsrfAsync(cookieManager);
        using var approve = Send(HttpMethod.Post, path + "/approve", "{}", resubmitted.ETag);
        using var approved = await cookieManager.SendAsync(approve);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal("no-store", approved.Headers.CacheControl?.ToString());
        var approvedTag = approved.Headers.ETag?.ToString();
        Assert.NotNull(approvedTag);
        Assert.NotEqual(resubmitted.ETag, approvedTag);

        Assert.Equal(HttpStatusCode.Conflict, (await Call(engineer, Send(HttpMethod.Patch, path, """{"requiredDate":null}""", approvedTag))).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Call(manager, Send(HttpMethod.Post, path + "/reject", """{"comments":"Too late"}""", approvedTag))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(outside, Send(HttpMethod.Get, path + "/decisions"))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(peer, Send(HttpMethod.Get, path + "/decisions"))).Status);

        foreach (var client in new[] { engineer, manager })
        {
            var final = await Call(client, Send(HttpMethod.Get, path + "/decisions?page=1&pageSize=1"));
            Assert.Equal(HttpStatusCode.OK, final.Status);
            Assert.Null(final.ETag);
            var record = Assert.Single(final.Body.GetProperty("data").EnumerateArray());
            Assert.Equal("APPROVED", record.GetProperty("decision").GetString());
            Assert.Equal(_h.Manager.Id, record.GetProperty("decidedByUserId").GetGuid());
            Assert.Equal(2, final.Body.GetProperty("page").GetProperty("totalItems").GetInt64());

            var earlier = await Call(client, Send(HttpMethod.Get, path + "/decisions?page=2&pageSize=1"));
            var returnedRecord = Assert.Single(earlier.Body.GetProperty("data").EnumerateArray());
            Assert.Equal("Check quantity", returnedRecord.GetProperty("comments").GetString());
            Assert.Equal("MODIFICATION_REQUESTED", returnedRecord.GetProperty("decision").GetString());
        }
    }

    [PostgresFact]
    public async Task Manager_rejection_is_terminal_and_records_the_reason()
    {
        using var engineer = await As(_engineer);
        using var manager = await As(null);
        var (id, tag) = await DraftAsync(engineer);
        var path = $"/api/v1/material-requests/{id}";
        var item = await AddAsync(engineer, id, tag, _cement.Id, "1");
        var sent = await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: item.ETag));
        var rejected = await Call(manager, Send(HttpMethod.Post, path + "/reject", """{"comments":"Wrong grade"}""", sent.ETag));
        Assert.Equal(HttpStatusCode.OK, rejected.Status);
        Assert.Equal("REJECTED", rejected.Body.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: rejected.ETag))).Status);
        var history = await Call(engineer, Send(HttpMethod.Get, path + "/decisions"));
        Assert.Equal(HttpStatusCode.OK, history.Status);
        Assert.Equal("Wrong grade", Assert.Single(history.Body.GetProperty("data").EnumerateArray()).GetProperty("comments").GetString());
    }
}
