using BuildPro.Application.Projects;

namespace BuildPro.UnitTests.Projects;

public sealed class ProjectServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\t\u3000")]
    [InlineData("A\0B")]
    [InlineData("A\u009FB")]
    public async Task Invalid_names_fail_before_command_dispatch(string? name)
    {
        var store = new Probe(); var service = new ProjectService(store, store);
        foreach (var task in new[] { service.CreateAsync(new(Guid.NewGuid(), Guid.NewGuid()), name, default), service.RenameAsync(new(Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid(), "opaque", name, default) })
        { var result = await task; Assert.Equal(ProjectErrorKind.Validation, result.Error!.Kind); Assert.Equal("name", result.Error.Field); }
        Assert.Equal(0, store.Commands);
    }

    [Theory]
    [InlineData(0, 25, null)]
    [InlineData(1, 101, null)]
    [InlineData(1, 0, null)]
    [InlineData(int.MaxValue, 100, null)]
    [InlineData(1, 25, "a\0b")]
    public async Task Invalid_query_never_reaches_database(int page, int size, string? search)
    {
        var store = new Probe(); var service = new ProjectService(store, store); var actor = new ProjectActor(Guid.NewGuid(), Guid.NewGuid());
        var query = new ProjectQuery(search, page, size, false);
        Assert.Equal(ProjectErrorKind.InvalidRequest, (await service.ListAsync(actor, query, default)).Error!.Kind);
        Assert.Equal(ProjectErrorKind.InvalidRequest, (await service.MembersAsync(actor, Guid.NewGuid(), query, default)).Error!.Kind);
        Assert.Equal(ProjectErrorKind.InvalidRequest, (await service.EligibleAsync(actor, Guid.NewGuid(), query, default)).Error!.Kind);
        Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task Validation_counts_scalars_trims_exact_boundaries_and_preserves_composition()
    {
        var store = new Probe(); var service = new ProjectService(store, store); var actor = new ProjectActor(Guid.NewGuid(), Guid.NewGuid());
        var name = string.Concat(Enumerable.Repeat("😀", 199)) + "é";
        await service.CreateAsync(actor, "\u3000" + name + "\t", default); Assert.Equal(name, store.LastName);
        Assert.Equal(ProjectErrorKind.Validation, (await service.CreateAsync(actor, name + "a", default)).Error!.Kind);
        await service.CreateAsync(actor, "e\u0301", default); Assert.Equal("e\u0301", store.LastName);
        await service.ListAsync(actor, new("\u0085" + name + "\u3000", 1, 100, false), default); Assert.Equal(name, store.LastQuery!.Search);
        Assert.Equal(ProjectErrorKind.InvalidRequest, (await service.ListAsync(actor, new(name + "a", 1, 25, false), default)).Error!.Kind);
    }

    [Fact]
    public async Task Runtime_unpaired_surrogates_are_rejected_without_metadata_encoding_replacement()
    {
        var store = new Probe(); var service = new ProjectService(store, store); var actor = new ProjectActor(Guid.NewGuid(), Guid.NewGuid());
        foreach (var invalid in new[] { new string((char)0xD800, 1), new string((char)0xDFFF, 1) })
        {
            Assert.Equal(ProjectErrorKind.Validation, (await service.CreateAsync(actor, invalid, default)).Error!.Kind);
            Assert.Equal(ProjectErrorKind.InvalidRequest, (await service.ListAsync(actor, new(invalid, 1, 25, false), default)).Error!.Kind);
        }
        Assert.Equal(0, store.Commands); Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task Completion_accepts_only_raw_project_revision_and_member_add_requires_nonempty_id()
    {
        var store = new Probe(); var service = new ProjectService(store, store); var actor = new ProjectActor(Guid.NewGuid(), Guid.NewGuid());
        var project = new ProjectView(Guid.NewGuid(), actor.OrganizationId!.Value, "Name", "ACTIVE", DateTime.UtcNow);
        var revision = ProjectRevision.ForProject(project, 42);
        foreach (var invalid in new[] { null, "", "\"" + revision + "\"", revision.Replace("p-v1", "pm-v1", StringComparison.Ordinal) })
            Assert.Equal(ProjectErrorKind.Validation, (await service.CompleteAsync(actor, project.ProjectId, invalid, default)).Error!.Kind);
        await service.CompleteAsync(actor, project.ProjectId, revision, default); Assert.Equal(1, store.Commands);
        Assert.Equal(ProjectErrorKind.Validation, (await service.AddMemberAsync(actor, project.ProjectId, null, default)).Error!.Kind);
        Assert.Equal(ProjectErrorKind.Validation, (await service.AddMemberAsync(actor, project.ProjectId, Guid.Empty, default)).Error!.Kind);
        Assert.Equal(1, store.Commands);
    }

    private sealed class Probe : IProjectStore, IProjectQueries
    {
        public int Commands { get; private set; }
        public int Reads { get; private set; }
        public string? LastName { get; private set; }
        public ProjectQuery? LastQuery { get; private set; }
        private Task<ProjectResult> Command(string? name = null) { Commands++; LastName = name; return Task.FromResult(ProjectResult.Fail(ProjectFailure.Unavailable)); }
        private Task<ProjectOutcome<T>> Read<T>(ProjectQuery? query = null) { Reads++; LastQuery = query; return Task.FromResult(ProjectOutcome<T>.Fail(ProjectErrorKind.Unavailable)); }
        public Task<ProjectResult> CreateAsync(ProjectActor actor, string name, CancellationToken cancellationToken = default) => Command(name);
        public Task<ProjectResult> RenameAsync(ProjectActor actor, Guid projectId, string expectedRevision, string name, CancellationToken cancellationToken = default) => Command(name);
        public Task<ProjectResult> CompleteAsync(ProjectActor actor, Guid projectId, string expectedRevision, CancellationToken cancellationToken = default) => Command();
        public Task<ProjectResult> AddMemberAsync(ProjectActor actor, Guid projectId, Guid userId, CancellationToken cancellationToken = default) => Command();
        public Task<ProjectResult> RemoveMemberAsync(ProjectActor actor, Guid projectId, Guid userId, string expectedRevision, CancellationToken cancellationToken = default) => Command();
        public Task<ProjectOutcome<ProjectPage<ProjectView>>> ListAsync(ProjectActor actor, ProjectQuery query, CancellationToken ct) => Read<ProjectPage<ProjectView>>(query);
        public Task<ProjectOutcome<VersionedProject<ProjectView>>> DetailAsync(ProjectActor actor, Guid projectId, CancellationToken ct) => Read<VersionedProject<ProjectView>>();
        public Task<ProjectOutcome<ProjectPage<VersionedProject<ProjectMemberView>>>> MembersAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) => Read<ProjectPage<VersionedProject<ProjectMemberView>>>(query);
        public Task<ProjectOutcome<ProjectPage<EligibleProjectUser>>> EligibleAsync(ProjectActor actor, Guid projectId, ProjectQuery query, CancellationToken ct) => Read<ProjectPage<EligibleProjectUser>>(query);
    }
}
