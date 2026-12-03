using System.Net;
using System.Net.Http.Json;
using BuildPro.Application.Notifications;
using BuildPro.IntegrationTests.Identity;

namespace BuildPro.IntegrationTests.MaterialRequests;

public sealed partial class MaterialRequestApiTests
{
    [PostgresTheory]
    [InlineData("approve", "{}", "MaterialRequestApproved")]
    [InlineData("reject", """{"comments":"Internal decision reason"}""", "MaterialRequestRejected")]
    public async Task Submissions_and_decisions_notify_only_managers_and_the_requester(string action, string body, string type)
    {
        const string inbox = "/api/v1/notifications";
        using var engineer = await As(_engineer);
        using var manager = await As(null);
        using var peer = await As(_otherEngineer);
        var (id, tag) = await DraftAsync(engineer);
        var path = $"/api/v1/material-requests/{id}";
        var item = await AddAsync(engineer, id, tag, _cement.Id, "2.50");
        Assert.Empty((await manager.GetFromJsonAsync<NotificationPage>(inbox))!.Data);
        var sent = await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: item.ETag));
        Assert.Equal(HttpStatusCode.OK, sent.Status);
        var notice = Assert.Single((await manager.GetFromJsonAsync<NotificationPage>(inbox))!.Data);
        Assert.Equal("MaterialRequestSubmitted", notice.NotificationType);
        Assert.Equal(new NotificationDestination("MATERIAL_REQUEST", Guid.Parse(id)),
            await manager.GetFromJsonAsync<NotificationDestination>(inbox + $"/{notice.NotificationId}/destination"));
        Assert.Empty((await engineer.GetFromJsonAsync<NotificationPage>(inbox))!.Data);

        var returned = await Call(manager, Send(HttpMethod.Post, path + "/request-modification", """{"comments":"Revise the amount"}""", sent.ETag));
        Assert.Equal(HttpStatusCode.OK, returned.Status);
        var resubmitted = await Call(engineer, Send(HttpMethod.Post, path + "/submit", etag: returned.ETag));
        Assert.Equal(HttpStatusCode.OK, resubmitted.Status);
        Assert.Equal(2, (await manager.GetFromJsonAsync<UnreadNotifications>(inbox + "/unread-count"))!.Count);
        var decision = await Call(manager, Send(HttpMethod.Post, path + "/" + action, body, resubmitted.ETag));
        Assert.Equal(HttpStatusCode.OK, decision.Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await Call(manager, Send(HttpMethod.Post, path + "/" + action, body, resubmitted.ETag))).Status);
        var decisions = (await engineer.GetFromJsonAsync<NotificationPage>(inbox))!.Data;
        Assert.Equal(new[] { type, "MaterialRequestModificationRequested" }, decisions.Select(x => x.NotificationType));
        Assert.DoesNotContain(decisions, n => n.Content.Contains("Internal decision reason", StringComparison.Ordinal));
        Assert.Empty((await peer.GetFromJsonAsync<NotificationPage>(inbox))!.Data);
    }
}
