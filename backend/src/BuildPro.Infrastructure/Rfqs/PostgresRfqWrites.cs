using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Notifications;
using System.Data;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Rfqs;

public sealed partial class PostgresRfqStore
{
    public Task<VersionedRfq> CreateAsync(RfqActor actor, Guid projectId, RfqDraft draft, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            await LockBuyerAsync(db, actor, ct);
            var project = await LockProjectAsync(db, actor, projectId, ct);
            EnsureActive(project);
            var now = UtcNow();
            EnsureFuture(draft, now);
            var rfq = Rfq.Create(project.Id, actor.UserId, draft.Terms, now);
            db.Rfqs.Add(rfq);
            await SaveDraftContentsAsync(db, rfq, draft, [], [], now, ct);
            return await SaveAndReadAsync(db, rfq, project.Status, ct);
        }, ct);

    public Task<VersionedRfq> ReplaceAsync(RfqActor actor, Guid rfqId, string? ifMatch, RfqDraft draft, CancellationToken ct) =>
        ChangeAsync(actor, rfqId, ifMatch, async (db, rfq, project) =>
        {
            EnsureActive(project);
            EnsureDraft(rfq);
            var now = UtcNow();
            EnsureFuture(draft, now);
            if (draft.Terms.SubmissionDeadline <= rfq.CreatedAt) throw RfqError.Invalid("submissionDeadline");

            var items = await db.RfqItems.Where(x => x.RfqId == rfq.Id).ToArrayAsync(ct);
            var invites = await db.RfqInvitations.Where(x => x.RfqId == rfq.Id).ToArrayAsync(ct);
            rfq.UpdateDraft(draft.Terms, now);
            // The parent version covers child edits even when all header fields have their prior values.
            db.Entry(rfq).Property(x => x.Title).IsModified = true;
            await SaveDraftContentsAsync(db, rfq, draft, items, invites, now, ct);
        }, ct);

    public Task<VersionedRfq> IssueAsync(RfqActor actor, Guid rfqId, string? ifMatch, CancellationToken ct) =>
        ChangeAsync(actor, rfqId, ifMatch, async (db, rfq, project) =>
        {
            EnsureActive(project);
            EnsureDraft(rfq);
            var items = await db.RfqItems.AsNoTracking().Where(x => x.RfqId == rfq.Id).ToArrayAsync(ct);
            var invitations = await db.RfqInvitations.Where(x => x.RfqId == rfq.Id).ToArrayAsync(ct);
            if (items.Length == 0 || invitations.Length == 0) throw RfqError.Conflict("RFQ_INCOMPLETE");

            var sources = await SourcesAsync(db, items, ct);
            var sourceIds = sources.Select(x => x.MaterialRequestItemId).Distinct().ToArray();
            var approved = await LockApprovedDemandAsync(db, rfq.ProjectId, sourceIds, ct);
            var effective = await EffectiveAsync(db, sourceIds, ct);
            RfqSourcing.ValidateIssue(items, sources, approved, effective);

            await LockEligibleSuppliersAsync(db, invitations.Select(x => x.SupplierId).ToArray(), issue: true, ct);
            var now = UtcNow();
            if (rfq.SubmissionDeadline <= now) throw RfqError.Conflict("RFQ_DEADLINE_PASSED");
            rfq.Issue(now, items, invitations);
            await NotificationWriter.StageAsync(db,
                NotificationWriter.Suppliers(db, invitations.Select(i => i.SupplierId).ToArray(), requireActiveProfile: true),
                actor.UserId, NotificationType.RfqInvitation, rfq.Id.ToString("D"),
                new(NotificationResource.Rfq, rfq.Id, Supplier: true), now, ct);
        }, ct);

    public Task<VersionedRfq> CancelAsync(RfqActor actor, Guid rfqId, string? ifMatch, CancellationToken ct) =>
        ChangeAsync(actor, rfqId, ifMatch, async (db, rfq, _) =>
        {
            if (rfq.Status == RfqStatus.Cancelled) throw RfqError.Conflict("RFQ_STATE_CONFLICT");
            if (await db.PurchaseOrders.AnyAsync(order => order.RfqId == rfq.Id, ct))
                throw RfqError.Conflict("RFQ_HAS_PURCHASE_ORDERS");
            if (rfq.Status == RfqStatus.Issued)
            {
                var ids = await db.RfqItemSources.Where(s => db.RfqItems.Any(i => i.Id == s.RfqItemId && i.RfqId == rfq.Id))
                    .Select(s => s.MaterialRequestItemId).Distinct().ToArrayAsync(ct);
                await LockApprovedDemandAsync(db, rfq.ProjectId, ids, ct);
            }

            var invitations = await db.RfqInvitations.Where(x => x.RfqId == rfq.Id).ToArrayAsync(ct);
            rfq.Cancel(invitations);
        }, ct);

    private Task<VersionedRfq> ChangeAsync(RfqActor actor, Guid rfqId, string? ifMatch,
        Func<BuildProDbContext, Rfq, Project, Task> change, CancellationToken ct) =>
        InTransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            await LockBuyerAsync(db, actor, ct);
            var projectId = await db.Rfqs.AsNoTracking().Where(x => x.Id == rfqId)
                .Join(BuyerProjects(db, actor, false), x => x.ProjectId, p => p.Id, (_, p) => (Guid?)p.Id)
                .SingleOrDefaultAsync(ct) ?? throw RfqError.Missing();
            var project = await LockProjectAsync(db, actor, projectId, ct);

            await PostgresRfqRowLock.AcquireAsync(db, rfqId, ct);
            var rfq = await db.Rfqs.SingleOrDefaultAsync(x => x.Id == rfqId && x.ProjectId == project.Id, ct) ?? throw RfqError.Missing();
            var current = await BuyerViewAsync(db, rfq, db.Entry(rfq).Property<uint>("xmin").CurrentValue, true, project.Status, ct);
            RfqRevision.Require(ifMatch, current.Revision);
            await change(db, rfq, project);
            return await SaveAndReadAsync(db, rfq, project.Status, ct);
        }, ct);

    internal static async Task LockBuyerAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not { } organizationId) throw RfqError.Denied();
        await db.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value" FROM public.organizations WHERE organization_id = {organizationId} FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value" FROM public.users WHERE user_id = {actor.UserId} AND organization_id = {organizationId} FOR SHARE
            """).ToListAsync(ct);
        await BuyerRolesAsync(db, actor, write: true, ct);
    }

    internal static async Task<Project> LockProjectAsync(BuildProDbContext db, RfqActor actor, Guid projectId, CancellationToken ct)
    {
        await db.Database.SqlQuery<Guid>($"""
            SELECT project_id AS "Value" FROM public.projects
            WHERE project_id = {projectId} AND organization_id = {actor.OrganizationId} FOR SHARE
            """).ToListAsync(ct);
        // Project Management locks the same Project exclusively before changing its status or membership.
        return await BuyerProjects(db, actor, false).SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw RfqError.Missing();
    }

    private static async Task<Dictionary<Guid, ApprovedRfqSource>> LockApprovedDemandAsync(
        BuildProDbContext db, Guid projectId, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];

        // Read Committed + sorted row locks on the common approved demand serialize
        // competing RFQ issue/cancel operations before re-reading effective allocations.
        var locked = await db.Database.SqlQuery<Guid>($"""
            SELECT i.material_request_item_id AS "Value"
            FROM public.material_request_items i
            JOIN public.material_requests r ON r.material_request_id = i.material_request_id
            WHERE r.project_id = {projectId} AND r.status = 'APPROVED'
                AND i.material_request_item_id = ANY({ids})
            ORDER BY i.material_request_item_id FOR UPDATE OF i
            """).ToListAsync(ct);
        if (locked.Count != ids.Length) throw RfqError.Conflict("RFQ_SOURCE_CONFLICT");

        return await ApprovedDemand(db, projectId).Where(x => ids.Contains(x.MaterialRequestItemId))
            .ToDictionaryAsync(x => x.MaterialRequestItemId, ct);
    }

    private static async Task LockEligibleSuppliersAsync(BuildProDbContext db, Guid[] ids, bool issue, CancellationToken ct)
    {
        if (ids.Length == 0) return;

        await db.Database.SqlQuery<Guid>($"""
            SELECT o.organization_id AS "Value" FROM public.organizations o
            WHERE EXISTS (SELECT 1 FROM public.suppliers s WHERE s.organization_id = o.organization_id
                AND s.supplier_id = ANY({ids}))
            ORDER BY o.organization_id FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT supplier_id AS "Value" FROM public.suppliers WHERE supplier_id = ANY({ids})
            ORDER BY supplier_id FOR SHARE
            """).ToListAsync(ct);
        var eligible = await db.Suppliers.CountAsync(s => ids.Contains(s.Id) && s.Status == SupplierStatus.Active
            && db.Organizations.Any(o => o.Id == s.OrganizationId && o.Status == OrganizationStatus.Active
                && o.Type == OrganizationType.Supplier), ct);
        if (eligible != ids.Length)
            throw issue ? RfqError.Conflict("RFQ_SUPPLIER_INACTIVE") : RfqError.Invalid("supplierIds");
    }

    private static async Task SaveDraftContentsAsync(BuildProDbContext db, Rfq rfq, RfqDraft draft,
        RfqItem[] previousItems, RfqInvitation[] previousInvites, DateTime now, CancellationToken ct)
    {
        var ids = draft.Sources.Select(x => x.MaterialRequestItemId).ToArray();
        var approved = await ApprovedDemand(db, rfq.ProjectId).Where(x => ids.Contains(x.MaterialRequestItemId))
            .ToDictionaryAsync(x => x.MaterialRequestItemId, ct);
        var lines = RfqSourcing.Consolidate(rfq.Id, draft.Sources, approved);
        var materialIds = lines.Items.Select(x => x.MaterialId).Distinct().ToArray();
        if (materialIds.Length != 0)
            await db.Database.SqlQuery<Guid>($"""
                SELECT material_id AS "Value" FROM public.materials WHERE material_id = ANY({materialIds})
                ORDER BY material_id FOR KEY SHARE
                """).ToListAsync(ct);
        await LockEligibleSuppliersAsync(db, draft.SupplierIds, issue: false, ct);

        db.RfqItemSources.RemoveRange(await SourcesAsync(db, previousItems, ct));
        db.RfqItems.RemoveRange(previousItems);

        db.RfqItems.AddRange(lines.Items);
        db.RfqItemSources.AddRange(lines.Sources);

        db.RfqInvitations.RemoveRange(previousInvites.Where(i => !draft.SupplierIds.Contains(i.SupplierId)));
        db.RfqInvitations.AddRange(draft.SupplierIds.Where(id => previousInvites.All(i => i.SupplierId != id))
            .Select(id => new RfqInvitation(rfq.Id, id, now)));
    }

    private static Task<RfqItemSource[]> SourcesAsync(BuildProDbContext db, RfqItem[] items, CancellationToken ct)
    {
        if (items.Length == 0) return Task.FromResult(Array.Empty<RfqItemSource>());
        var ids = items.Select(i => i.Id).ToArray();
        return db.RfqItemSources.Where(s => ids.Contains(s.RfqItemId)).ToArrayAsync(ct);
    }

    private static async Task<VersionedRfq> SaveAndReadAsync(BuildProDbContext db, Rfq rfq, ProjectStatus projectStatus, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        return await BuyerViewAsync(db, rfq, db.Entry(rfq).Property<uint>("xmin").CurrentValue, true, projectStatus, ct);
    }

    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % 10));
    }

    private static void EnsureActive(Project project)
    {
        if (project.Status != ProjectStatus.Active) throw RfqError.Conflict("RFQ_PROJECT_INACTIVE");
    }

    private static void EnsureDraft(Rfq rfq)
    {
        if (rfq.Status != RfqStatus.Draft) throw RfqError.Conflict("RFQ_STATE_CONFLICT");
    }

    private static void EnsureFuture(RfqDraft draft, DateTime now)
    {
        if (draft.Terms.SubmissionDeadline <= now) throw RfqError.Invalid("submissionDeadline");
    }
}
