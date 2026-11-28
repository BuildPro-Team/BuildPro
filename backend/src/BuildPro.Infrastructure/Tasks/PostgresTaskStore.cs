using System.Data;
using BuildPro.Application.Projects;
using BuildPro.Application.Rfqs;
using BuildPro.Application.Tasks;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Tasks;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Lifecycle = BuildPro.Domain.Tasks.TaskStatus;

namespace BuildPro.Infrastructure.Tasks;

internal sealed class PostgresTaskStore(IDbContextFactory<BuildProDbContext>? factory = null) : ITaskStore
{
    public Task<TaskPage> ListAsync(ProjectActor actor, Guid projectId, int page, int size, string? status, CancellationToken ct) =>
        InTransaction(IsolationLevel.RepeatableRead, async db =>
        {
            var access = await ReadAccess(db, actor, projectId, ct);
            TaskInputRules.CheckPage(page, size);
            var query = db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId);
            if (status is not null)
            {
                var state = TaskStatuses.Parse(status) ?? throw new TaskError(400, "TASK_INVALID_REQUEST", "status");
                query = query.Where(t => t.Status == state);
            }
            var count = await query.LongCountAsync(ct);
            var rows = await TaskRows(db, query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate)
                .ThenBy(t => t.Id).Skip((page - 1) * size).Take(size)).ToArrayAsync(ct);
            return new TaskPage(rows.Select(row => View(row, access, actor.UserId)).ToArray(),
                Page(page, size, count), access.Manager && access.Active);
        }, ct);

    public Task<TaskVersion> DetailAsync(ProjectActor actor, Guid taskId, CancellationToken ct) =>
        InTransaction(IsolationLevel.RepeatableRead, async db =>
        {
            var target = await ResolveTask(db, actor, taskId, ct);
            var access = await ReadAccess(db, actor, target.ProjectId, ct);
            var row = await TaskRows(db, db.Tasks.AsNoTracking().Where(t => t.Id == taskId)).SingleAsync(ct);
            return Version(row, access, actor.UserId);
        }, ct);

    public Task<ProjectPage<TaskRequirementView>> RequirementsAsync(ProjectActor actor, Guid taskId, int page, int size, CancellationToken ct) =>
        InTransaction(IsolationLevel.RepeatableRead, async db =>
        {
            var target = await ResolveTask(db, actor, taskId, ct);
            await ReadAccess(db, actor, target.ProjectId, ct);
            TaskInputRules.CheckPage(page, size);
            var query = db.TaskMaterialRequirements.AsNoTracking().Where(r => r.TaskId == taskId);
            var total = await query.LongCountAsync(ct);
            var rows = await RequirementRows(db, query.OrderBy(r => r.Id).Skip((page - 1) * size).Take(size)).ToArrayAsync(ct);
            return new ProjectPage<TaskRequirementView>(rows.Select(Requirement).ToArray(), Page(page, size, total));
        }, ct);

    public Task<TaskVersion> SaveAsync(ProjectActor actor, Guid id, bool create, TaskInput input, string? tag, CancellationToken ct) =>
        InTransaction(IsolationLevel.ReadCommitted, async db =>
        {
            var target = create ? new Target(id, null, null) : await ResolveTask(db, actor, id, ct);
            var locked = await LockAsync(db, actor, target, input.Assignee, true, ct);
            var task = locked.Task;
            if (task is not null)
            {
                await RequireTaskTag(db, task, locked.Access, actor.UserId, tag, ct);
                task.RequireMutable();
            }
            RequireActive(locked.Access);
            if (input.ChangeAssignee && input.Assignee is Guid assignee
                && !await EligibleAssignee(db, actor, target.ProjectId, assignee, ct))
                throw TaskError.Invalid("assignedToUserId");

            if (task is null)
            {
                task = ProjectTask.Create(target.ProjectId, input.Title!, input.Assignee, input.DueDate);
                db.Tasks.Add(task);
            }
            else
            {
                var assigned = input.ChangeAssignee ? input.Assignee : task.AssignedToUserId;
                if (input.ChangeAssignee && task.Status == Lifecycle.InProgress && assigned is null)
                    throw TaskError.Conflict("TASK_ASSIGNEE_REQUIRED");
                task.Change(input.Title ?? task.Title, assigned, input.ChangeDueDate ? input.DueDate : task.DueDate);
            }
            await db.SaveChangesAsync(ct);
            return Version(await CurrentTaskRow(db, task.Id, ct), locked.Access, actor.UserId);
        }, ct);

    public Task<TaskVersion> AdvanceAsync(ProjectActor actor, Guid taskId, bool complete, string? tag, CancellationToken ct) =>
        InTransaction(IsolationLevel.ReadCommitted, async db =>
        {
            var target = await ResolveTask(db, actor, taskId, ct);
            var locked = await LockAsync(db, actor, target, null, false, ct);
            var task = locked.Task!;
            await RequireTaskTag(db, task, locked.Access, actor.UserId, tag, ct);
            if (task.AssignedToUserId != target.Assignee) throw TaskError.Stale();
            RequireActive(locked.Access);
            var eligible = task.AssignedToUserId is Guid assignee
                && await EligibleAssignee(db, actor, task.ProjectId, assignee, ct);
            task.Advance(complete, eligible);
            await db.SaveChangesAsync(ct);
            return Version(await CurrentTaskRow(db, task.Id, ct), locked.Access, actor.UserId);
        }, ct);

    public Task<TaskRequirementView> AddRequirementAsync(ProjectActor actor, Guid taskId, Guid materialId,
        RequestedQuantity quantity, CancellationToken ct) =>
        InTransaction(IsolationLevel.ReadCommitted, async db =>
        {
            var target = await ResolveTask(db, actor, taskId, ct);
            var locked = await LockAsync(db, actor, target, null, false, ct);
            RequireActive(locked.Access);
            locked.Task!.RequireMutable();
            if (await db.TaskMaterialRequirements.AnyAsync(r => r.TaskId == taskId && r.MaterialId == materialId, ct))
                throw TaskError.Conflict("TASK_MATERIAL_REQUIREMENT_EXISTS");

            await db.Database.SqlQuery<Guid>($"SELECT material_id AS \"Value\" FROM materials WHERE material_id = {materialId} FOR KEY SHARE")
                .ToListAsync(ct);
            var material = await db.Materials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == materialId, ct)
                ?? throw TaskError.Invalid("materialId");
            var requirement = TaskMaterialRequirement.Create(locked.Task, material, quantity);
            db.TaskMaterialRequirements.Add(requirement);
            await db.SaveChangesAsync(ct);
            return Requirement(await CurrentRequirementRow(db, requirement.Id, ct));
        }, ct);

    public Task<TaskRequirementView> ChangeRequirementAsync(ProjectActor actor, Guid requirementId,
        RequestedQuantity quantity, string? tag, CancellationToken ct) =>
        InTransaction(IsolationLevel.ReadCommitted, async db =>
        {
            var taskId = await db.TaskMaterialRequirements.Where(r => r.Id == requirementId)
                .Select(r => (Guid?)r.TaskId).SingleOrDefaultAsync(ct) ?? throw TaskError.Missing();
            var target = await ResolveTask(db, actor, taskId, ct);
            var locked = await LockAsync(db, actor, target, null, false, ct);
            await db.Database.SqlQuery<Guid>($"SELECT task_material_requirement_id AS \"Value\" FROM task_material_requirements WHERE task_material_requirement_id = {requirementId} FOR UPDATE")
                .ToListAsync(ct);
            var requirement = await db.TaskMaterialRequirements.SingleAsync(r => r.Id == requirementId && r.TaskId == taskId, ct);
            var current = Requirement(await CurrentRequirementRow(db, requirementId, ct));
            TaskTags.Require(tag, current.Etag, TaskTags.Requirement);
            RequireActive(locked.Access);
            requirement.ChangeQuantity(locked.Task!, quantity);
            await db.SaveChangesAsync(ct);
            return Requirement(await CurrentRequirementRow(db, requirementId, ct));
        }, ct);

    private async Task<T> InTransaction<T>(IsolationLevel isolation, Func<BuildProDbContext, Task<T>> run, CancellationToken ct)
    {
        if (factory is null) throw TaskError.Unavailable();
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await run(db);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (TaskStateException error) { throw TaskError.Conflict(error.Code); }
        catch (DbUpdateConcurrencyException) { throw TaskError.Stale(); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_task_material_requirements_task_material" })
        { throw TaskError.Conflict("TASK_MATERIAL_REQUIREMENT_EXISTS"); }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error)) { throw TaskError.Unavailable(); }
    }

    private static async Task<(ProjectTask? Task, Access Access)> LockAsync(BuildProDbContext db, ProjectActor actor,
        Target target, Guid? newAssignee, bool managerOnly, CancellationToken ct)
    {
        var preliminary = await ReadAccess(db, actor, target.ProjectId, ct);
        RequireWriter(preliminary, managerOnly, target.Assignee, actor.UserId);
        var org = actor.OrganizationId!.Value;

        await db.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {org} FOR SHARE")
            .ToListAsync(ct);
        foreach (var id in new Guid?[] { actor.UserId, target.Assignee, newAssignee }.OfType<Guid>().Distinct().Order())
            await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {id} AND organization_id = {org} FOR SHARE")
                .ToListAsync(ct);

        await db.Database.SqlQuery<Guid>($"SELECT project_id AS \"Value\" FROM projects WHERE project_id = {target.ProjectId} AND organization_id = {org} FOR UPDATE")
            .ToListAsync(ct);
        var current = await ReadAccess(db, actor, target.ProjectId, ct);
        if (target.TaskId is not Guid taskId)
        {
            RequireWriter(current, managerOnly, null, actor.UserId);
            return (null, current);
        }

        await db.Database.SqlQuery<Guid>($"SELECT task_id AS \"Value\" FROM tasks WHERE task_id = {taskId} AND project_id = {target.ProjectId} FOR UPDATE")
            .ToListAsync(ct);
        var task = await db.Tasks.SingleOrDefaultAsync(t => t.Id == taskId && t.ProjectId == target.ProjectId, ct)
            ?? throw TaskError.Missing();
        RequireWriter(current, managerOnly, task.AssignedToUserId, actor.UserId);
        return (task, current);
    }

    private static void RequireWriter(Access access, bool managerOnly, Guid? assignee, Guid actor)
    {
        if (!access.Manager && (managerOnly || !access.Engineer || !access.Member || assignee != actor)) throw TaskError.Denied();
    }

    private static void RequireActive(Access access)
    {
        if (!access.Active) throw TaskError.Conflict("TASK_PROJECT_COMPLETED");
    }

    private static async Task<Access> ReadAccess(BuildProDbContext db, ProjectActor actor, Guid projectId, CancellationToken ct)
    {
        if (actor.OrganizationId is null || actor.UserId == Guid.Empty) throw TaskError.Denied();
        var roles = await PostgresRfqStore.ActiveUsers(db, new RfqActor(actor.UserId, actor.OrganizationId), OrganizationType.ConstructionCompany)
            .Select(u => new
            {
                Manager = u.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                Engineer = u.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer),
                Procurement = u.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer)
            }).SingleOrDefaultAsync(ct);
        if (roles is null || !roles.Manager && !roles.Engineer && !roles.Procurement) throw TaskError.Denied();
        return await db.Projects.AsNoTracking().Where(p => p.Id == projectId && p.OrganizationId == actor.OrganizationId
                && (roles.Manager || db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor.UserId)))
            .Select(p => new Access(roles.Manager, roles.Engineer,
                db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor.UserId),
                p.Status == ProjectStatus.Active))
            .SingleOrDefaultAsync(ct) ?? throw TaskError.Missing();
    }

    private static async Task<Target> ResolveTask(BuildProDbContext db, ProjectActor actor, Guid taskId, CancellationToken ct)
    {
        return await db.Tasks.AsNoTracking().Where(t => t.Id == taskId &&
                db.Projects.Any(p => p.Id == t.ProjectId && p.OrganizationId == actor.OrganizationId))
            .Select(t => new Target(t.ProjectId, t.Id, t.AssignedToUserId)).SingleOrDefaultAsync(ct)
            ?? throw TaskError.Missing();
    }

    private static Task<bool> EligibleAssignee(BuildProDbContext db, ProjectActor actor, Guid projectId, Guid userId, CancellationToken ct) =>
        PostgresRfqStore.ActiveUsers(db, new RfqActor(userId, actor.OrganizationId), OrganizationType.ConstructionCompany)
            .AnyAsync(u => u.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer)
                && db.ProjectMembers.Any(m => m.ProjectId == projectId && m.UserId == u.Id), ct);

    private static IQueryable<TaskRow> TaskRows(BuildProDbContext db, IQueryable<ProjectTask> rows) =>
        rows.Select(t => new TaskRow(t, db.Users.Where(u => u.Id == t.AssignedToUserId).Select(u => u.FullName)
            .SingleOrDefault(), EF.Property<uint>(t, "xmin")));

    private static Task<TaskRow> CurrentTaskRow(BuildProDbContext db, Guid id, CancellationToken ct) =>
        TaskRows(db, db.Tasks.AsNoTracking().Where(t => t.Id == id)).SingleAsync(ct);

    private static async Task RequireTaskTag(BuildProDbContext db, ProjectTask task, Access access, Guid actorId,
        string? tag, CancellationToken ct) =>
        TaskTags.Require(tag, Version(await CurrentTaskRow(db, task.Id, ct), access, actorId).Etag, TaskTags.Task);

    private static TaskView View(TaskRow row, Access access, Guid actor)
    {
        var task = row.Task;
        var editable = access.Active && task.Status != Lifecycle.Completed;
        return new(task.Id, task.ProjectId, task.Title, TaskStatuses.Code(task.Status), task.DueDate,
            task.AssignedToUserId, row.Assignee, editable && access.Manager,
            editable && (access.Manager || access.Engineer && access.Member && task.AssignedToUserId == actor));
    }

    private static TaskVersion Version(TaskRow row, Access access, Guid actor)
    {
        var view = View(row, access, actor);
        return new(view, TaskTags.Create(TaskTags.Task, row.Xmin, view));
    }

    private static IQueryable<RequirementRow> RequirementRows(BuildProDbContext db, IQueryable<TaskMaterialRequirement> rows) =>
        rows.Join(db.Materials, r => r.MaterialId, m => m.Id,
            (r, m) => new RequirementRow(r, m.Name, EF.Property<uint>(r, "xmin")));

    private static Task<RequirementRow> CurrentRequirementRow(BuildProDbContext db, Guid id, CancellationToken ct) =>
        RequirementRows(db, db.TaskMaterialRequirements.AsNoTracking().Where(r => r.Id == id)).SingleAsync(ct);

    private static TaskRequirementView Requirement(RequirementRow row)
    {
        var r = row.Requirement;
        var view = new TaskRequirementView(r.Id, r.TaskId, r.MaterialId, row.Material,
            RequestedQuantity.FromStored(r.RequiredQuantity).ToString(), r.Unit, "");
        return view with { Etag = TaskTags.Create(TaskTags.Requirement, row.Xmin, view) };
    }

    private static ProjectPageMetadata Page(int page, int size, long total) => new(page, size, total, (total + size - 1) / size);

    private sealed record Access(bool Manager, bool Engineer, bool Member, bool Active);
    private sealed record Target(Guid ProjectId, Guid? TaskId, Guid? Assignee);
    private sealed record TaskRow(ProjectTask Task, string? Assignee, uint Xmin);
    private sealed record RequirementRow(TaskMaterialRequirement Requirement, string Material, uint Xmin);
}
