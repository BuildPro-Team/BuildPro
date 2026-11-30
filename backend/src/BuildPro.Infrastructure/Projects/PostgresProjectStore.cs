using System.Data;
using BuildPro.Application.Projects;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using BuildPro.Domain.PurchaseOrders;
using BuildPro.Infrastructure.Deliveries;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.Projects;

// Commands own locked, authoritative authorization and one atomic transaction; never replay writes.
public sealed class PostgresProjectStore(IDbContextFactory<BuildProDbContext> factory, TimeProvider clock) : IProjectStore
{
    public Task<ProjectResult> CreateAsync(ProjectActor actor, string name, CancellationToken cancellationToken = default) =>
        ExecuteAsync(actor, Operation.Create, null, null, name, null, cancellationToken);
    public Task<ProjectResult> RenameAsync(ProjectActor actor, Guid projectId, string expectedRevision, string name, CancellationToken cancellationToken = default) =>
        ExecuteAsync(actor, Operation.Rename, projectId, null, name, expectedRevision, cancellationToken);
    public Task<ProjectResult> CompleteAsync(ProjectActor actor, Guid projectId, string expectedRevision, CancellationToken cancellationToken = default) =>
        ExecuteAsync(actor, Operation.Complete, projectId, null, null, expectedRevision, cancellationToken);
    public Task<ProjectResult> AddMemberAsync(ProjectActor actor, Guid projectId, Guid userId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(actor, Operation.AddMember, projectId, userId, null, null, cancellationToken);
    public Task<ProjectResult> RemoveMemberAsync(ProjectActor actor, Guid projectId, Guid userId, string expectedRevision, CancellationToken cancellationToken = default) =>
        ExecuteAsync(actor, Operation.RemoveMember, projectId, userId, null, expectedRevision, cancellationToken);

    private async Task<ProjectResult> ExecuteAsync(ProjectActor actor, Operation operation, Guid? projectId,
        Guid? userId, string? name, string? expectedRevision, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not Guid organizationId)
            return ProjectResult.Fail(ProjectFailure.Forbidden);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await db.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organizationId} FOR SHARE").ToListAsync(ct);
            var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == organizationId, ct);
            if (organization is null || organization.Status != OrganizationStatus.Active || organization.Type != OrganizationType.ConstructionCompany)
                return ProjectResult.Fail(ProjectFailure.Forbidden);

            // Preliminary scoped authorization establishes the lock plan without exposing candidate users.
            var preliminary = await LoadUserAsync(db, actor.UserId, organizationId, ct);
            if (!CanManage(preliminary)) return ProjectResult.Fail(ProjectFailure.Forbidden);
            if (projectId.HasValue && !await db.Projects.AnyAsync(x => x.Id == projectId && x.OrganizationId == organizationId, ct))
                return ProjectResult.Fail(ProjectFailure.NotFound);
            foreach (var id in new[] { actor.UserId, userId ?? actor.UserId }.Distinct().Order())
                await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {id} AND organization_id = {organizationId} FOR SHARE").ToListAsync(ct);
            var manager = await LoadUserAsync(db, actor.UserId, organizationId, ct);
            if (!CanManage(manager)) return ProjectResult.Fail(ProjectFailure.Forbidden);

            Project project;
            ProjectMember? member = null;
            User? memberUser = null;
            if (operation == Operation.Create)
            {
                project = Project.Create(organization, manager!, name!, clock);
                db.Projects.Add(project);
                member = project.Members.Single();
                memberUser = manager;
            }
            else
            {
                await db.Database.SqlQuery<Guid>($"SELECT project_id AS \"Value\" FROM projects WHERE project_id = {projectId} AND organization_id = {organizationId} FOR UPDATE").ToListAsync(ct);
                var loaded = await db.Projects.Include(x => x.Members)
                    .SingleOrDefaultAsync(x => x.Id == projectId && x.OrganizationId == organizationId, ct);
                if (loaded is null) return ProjectResult.Fail(ProjectFailure.NotFound);
                project = loaded;
                if (operation is Operation.Rename or Operation.Complete)
                {
                    if (!ProjectRevision.Matches(expectedRevision!, ProjectSnapshot(db, project).Revision))
                        return ProjectResult.Fail(ProjectFailure.StaleRevision);
                    if (project.Status != ProjectStatus.Active) return ProjectResult.Fail(ProjectFailure.InvalidTransition);
                    if (operation == Operation.Rename) project.Rename(name!);
                    else
                    {
                        if (await db.Tasks.AnyAsync(t => t.ProjectId == project.Id && t.Status != Domain.Tasks.TaskStatus.Completed, ct))
                            return ProjectResult.Fail(ProjectFailure.UnfinishedTasks);
                        // Issuance and receiving take a shared lock on this same Project before writing.
                        var orders = db.PurchaseOrders.Where(order => order.Status == PurchaseOrder.Issued
                            && db.Rfqs.Any(rfq => rfq.Id == order.RfqId && rfq.ProjectId == project.Id));
                        if (await PostgresFulfillmentQueries.AwaitingFulfillment(db, orders).AnyAsync(ct))
                            return ProjectResult.Fail(ProjectFailure.UnfulfilledPurchaseOrders);
                        project.Complete();
                    }
                }
                else if (operation == Operation.AddMember)
                {
                    if (project.Members.Any(x => x.UserId == userId)) return ProjectResult.Fail(ProjectFailure.MemberExists);
                    memberUser = await LoadUserAsync(db, userId!.Value, organizationId, ct);
                    if (!Eligible(memberUser)) return ProjectResult.Fail(ProjectFailure.NotFound);
                    member = project.AddMember(memberUser!, clock);
                    db.ProjectMembers.Add(member);
                }
                else
                {
                    member = project.Members.SingleOrDefault(x => x.UserId == userId);
                    if (member is null) return ProjectResult.Fail(ProjectFailure.NotFound);
                    memberUser = await LoadUserAsync(db, member.UserId, organizationId, ct);
                    if (memberUser is null) return ProjectResult.Fail(ProjectFailure.NotFound);
                    if (!ProjectRevision.Matches(expectedRevision!, MemberSnapshot(db, member, memberUser).Revision))
                        return ProjectResult.Fail(ProjectFailure.StaleRevision);
                    if (await db.Tasks.AnyAsync(t => t.ProjectId == project.Id && t.AssignedToUserId == userId
                            && t.Status != Domain.Tasks.TaskStatus.Completed, ct))
                        return ProjectResult.Fail(ProjectFailure.MemberAssignedTask);
                    db.ProjectMembers.Remove(project.RemoveMember(member.UserId));
                    member = null;
                }
            }

            await db.SaveChangesAsync(ct);
            var value = new ProjectWriteView(ProjectSnapshot(db, project),
                member is null ? null : MemberSnapshot(db, member, memberUser!));
            await transaction.CommitAsync(ct);
            return ProjectResult.Success(value);
        }
        catch (ArgumentException) when (operation is Operation.Create or Operation.Rename)
        {
            return ProjectResult.Fail(ProjectFailure.Validation);
        }
        catch (DbUpdateConcurrencyException) { return ProjectResult.Fail(ProjectFailure.StaleRevision); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "pk_project_members" })
        {
            return ProjectResult.Fail(ProjectFailure.MemberExists);
        }
        catch (Exception error) when (IsUnavailable(error))
        {
            return ProjectResult.Fail(ProjectFailure.Unavailable);
        }
    }

    internal static bool IsUnavailable(Exception error)
    {
        // EF/provider execution strategies can wrap storage errors more than once.
        while ((error is DbUpdateException or InvalidOperationException) && error.InnerException is { } inner)
            error = inner;
        return error is TimeoutException
            || error is NpgsqlException storage && (storage is not PostgresException || storage.IsTransient);
    }

    private static Task<User?> LoadUserAsync(BuildProDbContext db, Guid id, Guid organizationId, CancellationToken ct) =>
        db.Users.AsNoTracking().Include(x => x.Roles).ThenInclude(x => x.Role)
            .SingleOrDefaultAsync(x => x.Id == id && x.OrganizationId == organizationId, ct);
    private static bool Eligible(User? user) =>
        user is { Status: UserStatus.Active } && user.Roles.Any(x => Project.IsBuyerRole(x.Role.Code));
    private static bool CanManage(User? user) => Eligible(user) && user!.Roles.Any(x => x.Role.Code == RoleCodes.Manager);

    private static VersionedProject<ProjectView> ProjectSnapshot(BuildProDbContext db, Project project)
    {
        var view = new ProjectView(project.Id, project.OrganizationId, project.Name,
            project.Status.ToString().ToUpperInvariant(), project.CreatedAt);
        return new(view, ProjectRevision.ForProject(view, db.Entry(project).Property<uint>("xmin").CurrentValue));
    }

    private static VersionedProject<ProjectMemberView> MemberSnapshot(BuildProDbContext db, ProjectMember member, User user)
    {
        var view = new ProjectMemberView(member.ProjectId, member.UserId, member.JoinedAt, user.FullName,
            user.Roles.Select(x => x.Role.Code).Where(Project.IsBuyerRole).Order(StringComparer.Ordinal).ToArray());
        return new(view, ProjectRevision.ForMember(view, db.Entry(member).Property<uint>("xmin").CurrentValue));
    }

    private enum Operation { Create, Rename, Complete, AddMember, RemoveMember }
}
