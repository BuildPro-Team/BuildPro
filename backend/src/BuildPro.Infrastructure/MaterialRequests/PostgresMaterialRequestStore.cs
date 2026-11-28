using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Notifications;
using System.Data;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.MaterialRequests;

// Every command runs in one READ COMMITTED transaction with a fixed lock order:
//   organizations FOR SHARE -> users FOR SHARE -> projects FOR SHARE
//   -> material_requests FOR UPDATE -> materials FOR KEY SHARE (item add only).
// Authorization is re-established after the locks; writes are never retried.
public sealed class PostgresMaterialRequestStore(IDbContextFactory<BuildProDbContext> factory, TimeProvider clock) : IMaterialRequestStore
{
    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> CreateAsync(MaterialRequestActor actor, Guid projectId,
        MaterialRequestHeader header, CancellationToken ct) =>
        ExecuteAsync(actor, new Target(projectId, null, null, null), null, async (db, context) =>
        {
            var request = MaterialRequest.Create(context.ProjectId, actor.UserId, header.RequiredDate, clock);
            var error = await LinkTaskAsync(db, request, header, ct);
            if (error is not null) return (request, error);
            db.MaterialRequests.Add(request);
            return (request, null);
        }, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> UpdateHeaderAsync(MaterialRequestActor actor, Guid requestId,
        string expectedRevision, MaterialRequestHeader header, CancellationToken ct) =>
        ExecuteAsync(actor, new Target(null, requestId, null, null), expectedRevision, async (db, context) =>
        {
            var request = context.Request!;
            var error = await LinkTaskAsync(db, request, header, ct);
            if (error is null && header.ChangeDate) request.ChangeRequiredDate(header.RequiredDate);
            return (request, error);
        }, ct);

    private static async Task<MaterialRequestError?> LinkTaskAsync(BuildProDbContext db, MaterialRequest request,
        MaterialRequestHeader header, CancellationToken ct)
    {
        if (!header.ChangeTask) return null;
        if (request.Status != MaterialRequestStatus.Draft)
            throw new MaterialRequestStateException("Task linkage is fixed after the first submission.");
        // The authorized MR originator's current membership grants Task reads in this Project.
        if (header.TaskId is Guid task && !await db.Tasks.AnyAsync(t => t.Id == task && t.ProjectId == request.ProjectId, ct))
            return new(MaterialRequestErrorKind.Validation, "taskId");
        request.ChangeTask(header.TaskId);
        return null;
    }

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> AddItemAsync(MaterialRequestActor actor, Guid requestId,
        string expectedRevision, NewMaterialRequestItem item, CancellationToken ct) =>
        ExecuteAsync(actor, new Target(null, requestId, null, item.MaterialId), expectedRevision, async (db, context) =>
        {
            var request = context.Request!;
            if (!request.IsEditable) throw new MaterialRequestStateException("Not editable.");
            if (request.Items.Any(x => x.MaterialId == item.MaterialId)) throw new DuplicateMaterialRequestItemException();
            // The Material row is already held FOR KEY SHARE by ExecuteAsync (existence = 422 before 412).
            var material = await db.Materials.AsNoTracking().SingleAsync(x => x.Id == item.MaterialId, ct);
            db.MaterialRequestItems.Add(request.AddItem(material, item.Quantity, item.Specification));
            return (request, null);
        }, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> ChangeItemAsync(MaterialRequestActor actor, Guid itemId,
        string expectedRevision, MaterialRequestItemChange change, CancellationToken ct) =>
        ExecuteAsync(actor, new Target(null, null, itemId, null), expectedRevision, (_, context) =>
        {
            context.Request!.ChangeItem(itemId, change.Quantity, change.ChangeSpecification, change.Specification);
            return Task.FromResult<(MaterialRequest, MaterialRequestError?)>((context.Request, null));
        }, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> RemoveItemAsync(MaterialRequestActor actor, Guid itemId,
        string expectedRevision, CancellationToken ct) =>
        ExecuteAsync(actor, new Target(null, null, itemId, null), expectedRevision, (db, context) =>
        {
            db.MaterialRequestItems.Remove(context.Request!.RemoveItem(itemId));
            return Task.FromResult<(MaterialRequest, MaterialRequestError?)>((context.Request, null));
        }, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> SubmitAsync(MaterialRequestActor actor, Guid requestId,
        string expectedRevision, CancellationToken ct) =>
        ExecuteAsync(actor, new Target(null, requestId, null, null), expectedRevision, async (db, context) =>
        {
            var request = context.Request!;
            request.Submit();
            await NotificationWriter.StageAsync(db,
                NotificationWriter.Buyers(db, request.ProjectId, managers: true, procurement: false, engineers: false),
                actor.UserId, NotificationType.MaterialRequestSubmitted, $"{requestId:D}:{expectedRevision}",
                new(NotificationResource.MaterialRequest, requestId), clock.GetUtcNow().UtcDateTime, ct);
            return (request, null);
        }, ct);

    public Task<MaterialRequestOutcome<VersionedMaterialRequest>> DecideAsync(MaterialRequestActor actor, Guid requestId,
        string expectedRevision, MaterialRequestDecisionKind kind, string? comments, CancellationToken ct)
    {
        var inputError = ValidateDecision(expectedRevision, kind, comments, out var normalized);
        return ExecuteAsync(actor, new Target(null, requestId, null, null, ManagerDecision: true),
            expectedRevision, async (db, context) =>
            {
                var request = context.Request!;
                var decision = request.RecordDecision(kind, actor.UserId, normalized, clock);
                db.Set<MaterialRequestDecision>().Add(decision);
                var type = kind switch
                {
                    MaterialRequestDecisionKind.Approved => NotificationType.MaterialRequestApproved,
                    MaterialRequestDecisionKind.Rejected => NotificationType.MaterialRequestRejected,
                    _ => NotificationType.MaterialRequestModificationRequested
                };
                var requester = NotificationWriter.Buyers(db, request.ProjectId, managers: true, procurement: true, engineers: true)
                    .Where(user => user.Id == request.RequestedByUserId);
                await NotificationWriter.StageAsync(db, requester, actor.UserId, type, decision.Id.ToString("D"),
                    new(NotificationResource.MaterialRequest, requestId), decision.DecidedAt, ct);
                return (request, null);
            }, ct, inputError);
    }

    private static MaterialRequestError? ValidateDecision(string revision, MaterialRequestDecisionKind kind, string? comments,
        out string? normalized)
    {
        normalized = null;
        if (!MaterialRequestRevision.IsWellFormed(revision) || !Enum.IsDefined(kind))
            return new(MaterialRequestErrorKind.InvalidRequest);
        try
        {
            normalized = MaterialRequestItem.NormalizeSpecification(comments);
        }
        catch (ArgumentException)
        {
            return new(MaterialRequestErrorKind.Validation, "comments");
        }
        return normalized is null && kind != MaterialRequestDecisionKind.Approved
            ? new(MaterialRequestErrorKind.Validation, "comments") : null;
    }

    public async Task<MaterialRequestError?> AuthorizeWriteAsync(MaterialRequestActor actor, MaterialRequestWriteTarget target, CancellationToken ct)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var scope = await ResolveAsync(db, actor, new Target(target.ProjectId, target.RequestId, target.ItemId, null, target.ManagerDecision), ct);
            await transaction.CommitAsync(ct);
            return scope.Error;
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            return new MaterialRequestError(MaterialRequestErrorKind.Unavailable);
        }
    }

    private async Task<MaterialRequestOutcome<VersionedMaterialRequest>> ExecuteAsync(MaterialRequestActor actor, Target target,
        string? expectedRevision, Func<BuildProDbContext, Context, Task<(MaterialRequest Request, MaterialRequestError? Error)>> apply,
        CancellationToken ct, MaterialRequestError? inputError = null)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not Guid organizationId) return Fail(MaterialRequestErrorKind.Forbidden);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await db.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {organizationId} FOR SHARE").ToListAsync(ct);
            var preliminary = await ResolveAsync(db, actor, target, ct);
            if (preliminary.Error is not null) return Fail(preliminary.Error.Kind);
            var (projectId, requestId) = (preliminary.ProjectId, preliminary.RequestId);
            await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM users WHERE user_id = {actor.UserId} AND organization_id = {organizationId} FOR SHARE").ToListAsync(ct);
            var projects = await db.Database.SqlQuery<Guid>($"SELECT project_id AS \"Value\" FROM projects WHERE project_id = {projectId} AND organization_id = {organizationId} FOR SHARE").ToListAsync(ct);
            if (projects.Count == 0) return Fail(MaterialRequestErrorKind.NotFound);
            // Role revocation, deactivation and membership removal are re-checked at the time of action.
            var current = await AccessAsync(db, actor.UserId, organizationId, projectId, preliminary.RequesterId, target.ManagerDecision, ct);
            if (current != Access.Writer) return Fail(current == Access.Hidden ? MaterialRequestErrorKind.NotFound : MaterialRequestErrorKind.Forbidden);

            // Contract precedence after the scope checks: 422 field -> 412 stale -> 409 state.
            var context = new Context(projectId, null);
            if (target.ProjectId is null)
            {
                await db.Database.SqlQuery<Guid>($"SELECT material_request_id AS \"Value\" FROM material_requests WHERE material_request_id = {requestId} FOR UPDATE").ToListAsync(ct);
                var request = await db.MaterialRequests.Include(x => x.Items).SingleOrDefaultAsync(
                    x => x.Id == requestId && x.ProjectId == projectId && x.RequestedByUserId == preliminary.RequesterId, ct);
                if (request is null || target.ItemId is Guid line && request.Items.All(x => x.Id != line))
                    return Fail(MaterialRequestErrorKind.NotFound);
                if (inputError is not null)
                    return MaterialRequestOutcome<VersionedMaterialRequest>.Fail(inputError.Kind, inputError.Field);
                // FOR KEY SHARE (after the request lock, per the fixed order) conflicts with the Catalog's
                // FOR UPDATE, so the unit snapshot and the reference created here cannot race a Catalog change.
                if (target.MaterialId is Guid materialId
                    && (await db.Database.SqlQuery<Guid>($"SELECT material_id AS \"Value\" FROM materials WHERE material_id = {materialId} FOR KEY SHARE").ToListAsync(ct)).Count == 0)
                    return MaterialRequestOutcome<VersionedMaterialRequest>.Fail(MaterialRequestErrorKind.Validation, "materialId");
                if (!MaterialRequestRevision.Matches(expectedRevision!, (await SnapshotAsync(db, request, ct)).Revision))
                    return Fail(MaterialRequestErrorKind.StaleRevision);
                if (!target.ManagerDecision && !request.IsEditable) return Fail(MaterialRequestErrorKind.InvalidTransition);
                context = context with { Request = request };
            }
            if (!await db.Projects.AnyAsync(x => x.Id == projectId && x.Status == ProjectStatus.Active, ct))
                return Fail(MaterialRequestErrorKind.InvalidTransition);

            var (result, error) = await apply(db, context);
            if (error is not null) return MaterialRequestOutcome<VersionedMaterialRequest>.Fail(error.Kind, error.Field);
            await db.SaveChangesAsync(ct);
            var snapshot = await SnapshotAsync(db, result, ct);
            await transaction.CommitAsync(ct);
            return MaterialRequestOutcome<VersionedMaterialRequest>.Success(snapshot);
        }
        catch (MaterialRequestStateException) { return Fail(MaterialRequestErrorKind.InvalidTransition); }
        catch (DuplicateMaterialRequestItemException) { return Fail(MaterialRequestErrorKind.ItemExists); }
        catch (EmptyMaterialRequestException) { return Fail(MaterialRequestErrorKind.Empty); }
        catch (DbUpdateConcurrencyException) { return Fail(MaterialRequestErrorKind.StaleRevision); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_material_request_items_request_material" })
        {
            return Fail(MaterialRequestErrorKind.ItemExists);
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            return Fail(MaterialRequestErrorKind.Unavailable);
        }
    }

    // Shared by the early probe and the locked command, so the two cannot drift: active construction
    // organization, then the owning Project/request scoped to it, then the actor's access.
    private static async Task<Scope> ResolveAsync(BuildProDbContext db, MaterialRequestActor actor, Target target, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not Guid organizationId) return Scope.Failed(MaterialRequestErrorKind.Forbidden);
        if (!await db.Organizations.AnyAsync(x => x.Id == organizationId && x.Status == OrganizationStatus.Active
                && x.Type == OrganizationType.ConstructionCompany, ct))
            return Scope.Failed(MaterialRequestErrorKind.Forbidden);

        Guid projectId, requestId = Guid.Empty;
        Guid? requesterId = null;
        if (target.ProjectId is Guid direct)
        {
            if (!await db.Projects.AnyAsync(x => x.Id == direct && x.OrganizationId == organizationId, ct)) return Scope.Failed(MaterialRequestErrorKind.NotFound);
            projectId = direct;
        }
        else
        {
            var resolved = target.ItemId is Guid item
                ? await db.MaterialRequestItems.AsNoTracking().Where(x => x.Id == item).Join(db.MaterialRequests, i => i.MaterialRequestId, r => r.Id,
                    (i, r) => new { r.Id, r.ProjectId, r.RequestedByUserId }).SingleOrDefaultAsync(ct)
                : await db.MaterialRequests.AsNoTracking().Where(x => x.Id == target.RequestId)
                    .Select(r => new { r.Id, r.ProjectId, r.RequestedByUserId }).SingleOrDefaultAsync(ct);
            if (resolved is null || !await db.Projects.AnyAsync(x => x.Id == resolved.ProjectId && x.OrganizationId == organizationId, ct))
                return Scope.Failed(MaterialRequestErrorKind.NotFound);
            (projectId, requestId, requesterId) = (resolved.ProjectId, resolved.Id, resolved.RequestedByUserId);
        }

        var access = await AccessAsync(db, actor.UserId, organizationId, projectId, requesterId, target.ManagerDecision, ct);
        return access == Access.Writer ? new Scope(projectId, requestId, requesterId, null)
            : Scope.Failed(access == Access.Hidden ? MaterialRequestErrorKind.NotFound : MaterialRequestErrorKind.Forbidden);
    }

    // Hidden: not a reader of this Project (concealed 404). Reader: may read, not write (403).
    // Writer eligibility depends on the operation: originating Site Engineer or owning-organization Manager.
    private static async Task<Access> AccessAsync(BuildProDbContext db, Guid userId, Guid organizationId, Guid projectId,
        Guid? requesterId, bool managerDecision, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(x => x.Id == userId && x.OrganizationId == organizationId && x.Status == UserStatus.Active)
            .Select(x => new
            {
                Manager = x.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                Engineer = x.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer),
                Procurement = x.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer),
                Member = db.ProjectMembers.Any(m => m.ProjectId == projectId && m.UserId == x.Id)
            }).SingleOrDefaultAsync(ct);
        if (user is null) return Access.Hidden;
        var reader = user.Manager || user.Member && (user.Engineer || user.Procurement);
        if (!reader) return Access.Hidden;
        if (managerDecision) return user.Manager && requesterId != userId ? Access.Writer : Access.Reader;
        return !user.Manager && user.Engineer && user.Member && (requesterId is null || requesterId == userId) ? Access.Writer : Access.Reader;
    }

    private static async Task<VersionedMaterialRequest> SnapshotAsync(BuildProDbContext db, MaterialRequest request, CancellationToken ct)
    {
        var materialIds = request.Items.Select(x => x.MaterialId).ToArray();
        var names = await db.Materials.AsNoTracking().Where(x => materialIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var requester = await db.Users.AsNoTracking().Where(x => x.Id == request.RequestedByUserId).Select(x => x.FullName).SingleAsync(ct);
        return MaterialRequestSnapshot.Build(
            new(request.Id, request.ProjectId, request.RequestedByUserId, requester, request.Status, request.RequiredDate, request.CreatedAt,
                db.Entry(request).Property<uint>("xmin").CurrentValue, request.TaskId),
            request.Items.Select(x => new MaterialRequestSnapshot.ItemRow(x.Id, x.MaterialId, names[x.MaterialId], x.RequestedQuantity,
                x.Unit, x.Specification, db.Entry(x).Property<uint>("xmin").CurrentValue)));
    }

    private static MaterialRequestOutcome<VersionedMaterialRequest> Fail(MaterialRequestErrorKind kind) =>
        MaterialRequestOutcome<VersionedMaterialRequest>.Fail(kind);

    private sealed record Target(Guid? ProjectId, Guid? RequestId, Guid? ItemId, Guid? MaterialId, bool ManagerDecision = false);
    private sealed record Scope(Guid ProjectId, Guid RequestId, Guid? RequesterId, MaterialRequestError? Error)
    {
        public static Scope Failed(MaterialRequestErrorKind kind) => new(Guid.Empty, Guid.Empty, null, new(kind));
    }
    private sealed record Context(Guid ProjectId, MaterialRequest? Request);
    private enum Access { Hidden, Reader, Writer }
}
