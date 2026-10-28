using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildPro.Application.Projects;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Projects;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildPro.IntegrationTests.Projects;

[Collection("PostgreSQL")]
public sealed class ProjectQueryTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Count_items_and_membership_authorization_share_one_snapshot_during_concurrent_removal()
    {
        var h = new ProjectApiHarness(fixture); await h.SeedAsync();
        var reader = await h.UserAsync("Reader", [RoleCodes.SiteEngineer]);
        var actor = new ProjectActor(h.Manager.Id, h.Organization.Id);
        var store = new PostgresProjectStore(h.Auth.Factory, TimeProvider.System);
        var created = (await store.CreateAsync(actor, "Snapshot")).Value!;
        var id = created.Project.Value.ProjectId;
        var member = (await store.AddMemberAsync(actor, id, reader.Id)).Value!.Member!;
        var pause = new PauseProjectCount();
        using var factory = new ProjectApiFactory(h.Auth, projectFactory: new ProjectTestContextFactory(fixture, pause));
        using var client = factory.Client(); await h.BearerAsync(client, reader.Email);
        var request = client.GetAsync("/api/v1/projects");
        await pause.Counted.Task.WaitAsync(TimeSpan.FromSeconds(15));
        try
        {
            Assert.True((await store.RemoveMemberAsync(actor, id, reader.Id, member.Revision)).IsSuccess);
        }
        finally { pause.Release.TrySetResult(); }
        var response = await request.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, page.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Equal(id, Assert.Single(page.GetProperty("data").EnumerateArray()).GetProperty("projectId").GetGuid());
        var next = await client.GetFromJsonAsync<JsonElement>("/api/v1/projects");
        Assert.Equal(0, next.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Empty(next.GetProperty("data").EnumerateArray());
    }

    [PostgresFact]
    public async Task Queries_revalidate_authoritative_actor_and_roster_projection_revision_matches_guarded_delete()
    {
        var h = new ProjectApiHarness(fixture); await h.SeedAsync();
        var user = await h.UserAsync("Literal%_\\", [RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer]);
        var other = await h.OrganizationAsync();
        var queries = new PostgresProjectQueries(h.Auth.Factory); var commands = new PostgresProjectStore(h.Auth.Factory, TimeProvider.System);
        var actor = new ProjectActor(h.Manager.Id, h.Organization.Id);
        var created = (await commands.CreateAsync(actor, "Project")).Value!; var id = created.Project.Value.ProjectId;
        var added = (await commands.AddMemberAsync(actor, id, user.Id)).Value!.Member!;
        Assert.Equal(ProjectErrorKind.Forbidden, (await queries.DetailAsync(actor with { OrganizationId = other.Id }, id, default)).Error!.Kind);
        Assert.Equal(ProjectErrorKind.Forbidden, (await queries.DetailAsync(actor with { OrganizationId = null }, id, default)).Error!.Kind);
        var roster = await queries.MembersAsync(actor, id, new("%_\\", 1, 25, false), default);
        Assert.True(roster.IsSuccess);
        Assert.Equal(added.Revision, Assert.Single(roster.Value!.Data).Revision);
        Assert.True((await commands.RemoveMemberAsync(actor, id, user.Id, roster.Value.Data[0].Revision)).IsSuccess);
        await using (var db = fixture.CreateContext())
        {
            var manager = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == h.Manager.Id);
            manager.RemoveRole(manager.Roles.Single().RoleId); await db.SaveChangesAsync();
        }
        Assert.Equal(ProjectErrorKind.Forbidden, (await queries.ListAsync(actor, new(null, 1, 25, false), default)).Error!.Kind);
        Assert.Equal(ProjectErrorKind.Forbidden, (await queries.MembersAsync(actor, id, new(null, 1, 25, false), default)).Error!.Kind);
        Assert.Equal(ProjectErrorKind.Forbidden, (await queries.EligibleAsync(actor, id, new(null, 1, 25, false), default)).Error!.Kind);
    }

    private sealed class PauseProjectCount : DbCommandInterceptor
    {
        private int _paused;
        public TaskCompletionSource Counted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("count(*)", StringComparison.OrdinalIgnoreCase) && command.CommandText.Contains("FROM projects", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _paused, 1) == 0)
            {
                Counted.TrySetResult(); await Release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }
            return result;
        }
    }
}
