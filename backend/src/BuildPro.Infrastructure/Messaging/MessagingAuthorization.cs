using BuildPro.Application.Messaging;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Messaging;
using BuildPro.Domain.PurchaseOrders;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Messaging;

public sealed partial class PostgresMessagingStore
{
    private sealed record Access(string FullName, OrganizationType OrganizationType, bool Manager, bool Procurement, bool Engineer, bool Supplier);
    private sealed record AuthorizedContext(ContextView View, Guid ProjectId, Guid? SupplierId);

    private static async Task<Access> IdentityAsync(BuildProDbContext db, RfqActor actor, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is null) throw MessagingError.Denied();

        var access = await (from user in db.Users.AsNoTracking()
                            join org in db.Organizations on user.OrganizationId equals (Guid?)org.Id
                            where user.Id == actor.UserId && user.OrganizationId == actor.OrganizationId &&
                                user.Status == UserStatus.Active && org.Status == OrganizationStatus.Active
                            select new Access(user.FullName, org.Type,
                                user.Roles.Any(r => r.Role.Code == RoleCodes.Manager),
                                user.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer),
                                user.Roles.Any(r => r.Role.Code == RoleCodes.SiteEngineer),
                                user.Roles.Any(r => r.Role.Code == RoleCodes.Supplier))).SingleOrDefaultAsync(ct);

        if (access is null || !(access.OrganizationType switch
        {
            OrganizationType.ConstructionCompany => access.Manager || access.Procurement || access.Engineer,
            OrganizationType.Supplier => access.Supplier,
            _ => false,
        })) throw MessagingError.Denied();
        return access;
    }

    private static IQueryable<Conversation> Visible(BuildProDbContext db, RfqActor actor, Access access)
    {
        var joined = db.Conversations.AsNoTracking().Where(c => db.ConversationParticipants
            .Any(p => p.ConversationId == c.Id && p.UserId == actor.UserId));
        if (access.OrganizationType == OrganizationType.Supplier)
        {
            var profiles = db.Suppliers.Where(s => s.OrganizationId == actor.OrganizationId);
            var orders = db.PurchaseOrders.Where(po => po.Status == PurchaseOrder.Issued &&
                profiles.Any(s => s.Id == po.SupplierId));
            return joined.Where(c =>
                c.ContextType == ConversationContext.Rfq && db.Rfqs.Any(r => r.Id == c.ContextId && r.ProjectId == c.ProjectId &&
                    r.Status == RfqStatus.Issued && db.RfqInvitations.Any(i => i.RfqId == r.Id && i.Status == RfqInvitationStatus.Invited &&
                        profiles.Any(s => s.Id == i.SupplierId && s.Status == SupplierStatus.Active))) ||
                c.ContextType == ConversationContext.PurchaseOrder && orders.Any(po => po.Id == c.ContextId &&
                    db.Rfqs.Any(r => r.Id == po.RfqId && r.ProjectId == c.ProjectId)) ||
                c.ContextType == ConversationContext.Delivery && db.Deliveries.Any(d => d.Id == c.ContextId &&
                    orders.Any(po => po.Id == d.PurchaseOrderId && db.Rfqs.Any(r => r.Id == po.RfqId && r.ProjectId == c.ProjectId))));
        }

        var projects = PostgresRfqStore.BuyerProjects(db, actor, access.Manager).Select(p => p.Id);
        var commercial = access.Manager || access.Procurement;
        var issued = db.PurchaseOrders.Where(po => po.Status == PurchaseOrder.Issued);
        return joined.Where(c => projects.Contains(c.ProjectId) && (
            c.ContextType == ConversationContext.Project && c.ContextId == null ||
            c.ContextType == ConversationContext.Rfq && commercial &&
                db.Rfqs.Any(r => r.Id == c.ContextId && r.ProjectId == c.ProjectId) ||
            c.ContextType == ConversationContext.PurchaseOrder && commercial &&
                issued.Any(po => po.Id == c.ContextId && db.Rfqs.Any(r => r.Id == po.RfqId && r.ProjectId == c.ProjectId)) ||
            c.ContextType == ConversationContext.Delivery && db.Deliveries.Any(d => d.Id == c.ContextId &&
                issued.Any(po => po.Id == d.PurchaseOrderId && db.Rfqs.Any(r => r.Id == po.RfqId && r.ProjectId == c.ProjectId)))));
    }

    private static async Task<AuthorizedContext> ResolveBuyerContextAsync(BuildProDbContext db, RfqActor actor, ContextInput input,
        CancellationToken ct)
    {
        var access = await IdentityAsync(db, actor, ct);
        if (access.OrganizationType != OrganizationType.ConstructionCompany) throw MessagingError.Denied();
        if (!ConversationContext.Supported(input.ContextType)) throw MessagingError.Invalid("contextType");
        if (input.ResourceId == Guid.Empty) throw MessagingError.Invalid("resourceId");
        if (input.ContextType is (ConversationContext.Rfq or ConversationContext.PurchaseOrder) && !access.Manager && !access.Procurement)
            throw MessagingError.Denied();

        var id = input.ResourceId;
        var projects = PostgresRfqStore.BuyerProjects(db, actor, access.Manager);
        var projectIds = projects.Select(p => p.Id);
        var rfqs = db.Rfqs.Where(r => projectIds.Contains(r.ProjectId));
        var orders = from po in db.PurchaseOrders
                     join rfq in rfqs on po.RfqId equals rfq.Id
                     where po.Status == PurchaseOrder.Issued
                     select new { Order = po, rfq.ProjectId };
        IQueryable<AuthorizedContext> query = input.ContextType switch
        {
            ConversationContext.Project => projects.Where(p => p.Id == id)
                .Select(p => new AuthorizedContext(new(ConversationContext.Project, p.Id, p.Name), p.Id, null)),
            ConversationContext.Rfq => rfqs.Where(r => r.Id == id)
                .Select(r => new AuthorizedContext(new(ConversationContext.Rfq, r.Id, r.Title), r.ProjectId, null)),
            ConversationContext.PurchaseOrder => orders.Where(x => x.Order.Id == id)
                .Select(x => new AuthorizedContext(new(ConversationContext.PurchaseOrder, x.Order.Id, x.Order.PoNumber),
                    x.ProjectId, x.Order.SupplierId)),
            _ => from delivery in db.Deliveries
                 join x in orders on delivery.PurchaseOrderId equals x.Order.Id
                 where delivery.Id == id
                 select new AuthorizedContext(new(ConversationContext.Delivery, delivery.Id, x.Order.PoNumber),
                     x.ProjectId, x.Order.SupplierId),
        };
        return await query.SingleOrDefaultAsync(ct) ?? throw MessagingError.Missing();
    }

    private static IQueryable<User> EligibleRecipients(BuildProDbContext db, Guid buyerOrg, Guid exceptUser, AuthorizedContext context)
    {
        var commercial = context.View.ContextType is ConversationContext.Rfq or ConversationContext.PurchaseOrder;
        var contextId = context.View.ResourceId;
        var projectId = context.ProjectId;
        var supplierId = context.SupplierId;
        var activeSuppliers = db.Suppliers.Where(s => supplierId.HasValue
            ? s.Id == supplierId
            : s.Status == SupplierStatus.Active && db.Rfqs.Any(r => r.Id == contextId && r.ProjectId == projectId && r.Status == RfqStatus.Issued &&
                db.RfqInvitations.Any(i => i.RfqId == r.Id && i.Status == RfqInvitationStatus.Invited && i.SupplierId == s.Id)));

        var allowSupplier = context.View.ContextType != ConversationContext.Project;
        return from user in db.Users.AsNoTracking()
               join organization in db.Organizations on user.OrganizationId equals (Guid?)organization.Id
               where user.Id != exceptUser && user.Status == UserStatus.Active && organization.Status == OrganizationStatus.Active &&
                   (organization.Type == OrganizationType.ConstructionCompany && organization.Id == buyerOrg &&
                       (user.Roles.Any(r => r.Role.Code == RoleCodes.Manager) ||
                        user.Roles.Any(r => r.Role.Code == RoleCodes.ProcurementOfficer || (!commercial && r.Role.Code == RoleCodes.SiteEngineer)) &&
                        db.ProjectMembers.Any(p => p.ProjectId == projectId && p.UserId == user.Id)) ||
                    allowSupplier && organization.Type == OrganizationType.Supplier &&
                       user.Roles.Any(r => r.Role.Code == RoleCodes.Supplier) && activeSuppliers.Any(s => s.OrganizationId == organization.Id))
               select user;
    }

    private static async Task<User[]> SelectedRecipientsAsync(BuildProDbContext db, RfqActor actor, AuthorizedContext context, Guid[] ids,
        CancellationToken ct)
    {
        var users = await EligibleRecipients(db, actor.OrganizationId!.Value, actor.UserId, context).Where(u => ids.Contains(u.Id)).ToArrayAsync(ct);
        if (users.Length != ids.Length ||
            users.Where(u => u.OrganizationId != actor.OrganizationId).Select(u => u.OrganizationId).Distinct().Count() > 1)
            throw MessagingError.Invalid("participantIds");
        return users;
    }
}
