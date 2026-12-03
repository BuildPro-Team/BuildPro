using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Notifications;
using System.Data;
using BuildPro.Application.Messaging;
using BuildPro.Application.Rfqs;
using BuildPro.Domain.Messaging;
using BuildPro.Domain.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Rfqs;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Messaging;

public sealed partial class PostgresMessagingStore(TimeProvider clock, IDbContextFactory<BuildProDbContext>? factory = null) : IMessagingStore
{
    public Task<RfqPage<ConversationView>> ListAsync(RfqActor actor, int page, int size, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            RequirePage(page, size);
            var access = await IdentityAsync(db, actor, ct);
            var scoped = Visible(db, actor, access);
            var total = await scoped.LongCountAsync(ct);
            var ordered = scoped.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * size).Take(size);
            return new RfqPage<ConversationView>(await ViewsAsync(db, ordered, ct), Page(page, size, total));
        }, ct);

    public Task<RecipientsView> RecipientsAsync(RfqActor actor, ContextInput input, int page, int size, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            RequirePage(page, size);
            var context = await ResolveBuyerContextAsync(db, actor, input, ct);
            var candidates = EligibleRecipients(db, actor.OrganizationId!.Value, actor.UserId, context);
            var total = await candidates.LongCountAsync(ct);
            var rows = await (from user in candidates
                              join org in db.Organizations on user.OrganizationId equals (Guid?)org.Id
                              orderby user.FullName, user.Id
                              select new RecipientView(user.Id, user.FullName, org.Name,
                                  user.OrganizationId == actor.OrganizationId ? null : user.OrganizationId))
                .Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
            return new RecipientsView(context.View, rows, Page(page, size, total));
        }, ct);

    public Task<ConversationView> CreateAsync(RfqActor actor, NewConversationInput input, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            var target = new ContextInput(input.ContextType, input.ResourceId);
            var context = await ResolveBuyerContextAsync(db, actor, target, ct);
            var ids = input.ParticipantIds;
            if (ids is null || ids.Length is < 1 or >= Conversation.MaxParticipants ||
                ids.Contains(actor.UserId) || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
                throw MessagingError.Invalid("participantIds");

            var participants = await SelectedRecipientsAsync(db, actor, context, ids, ct);
            await LockContextAsync(db, context.ProjectId, context.View.ContextType, context.View.ResourceId, ct);
            await LockIdentitiesAsync(db, ids.Append(actor.UserId).ToArray(),
                participants.Select(x => x.OrganizationId!.Value).Append(actor.OrganizationId!.Value).Distinct().ToArray(), ct);
            context = await ResolveBuyerContextAsync(db, actor, target, ct);
            await SelectedRecipientsAsync(db, actor, context, ids, ct);

            var created = Conversation.Create(context.ProjectId, context.View.ContextType,
                context.View.ContextType == ConversationContext.Project ? null : context.View.ResourceId,
                actor.UserId, ids.Append(actor.UserId).ToArray(), UtcNow());
            db.Conversations.Add(created.Conversation);
            db.ConversationParticipants.AddRange(created.Participants);
            await db.SaveChangesAsync(ct);
            return (await ViewsAsync(db, db.Conversations.AsNoTracking().Where(x => x.Id == created.Conversation.Id), ct)).Single();
        }, ct);

    public Task<HistoryView> HistoryAsync(RfqActor actor, Guid conversationId, Guid? beforeMessageId, int size, CancellationToken ct) =>
        TransactionAsync(IsolationLevel.RepeatableRead, async db =>
        {
            RequirePage(1, size);
            var access = await IdentityAsync(db, actor, ct);
            var views = await ViewsAsync(db, Visible(db, actor, access).Where(x => x.Id == conversationId), ct);
            var view = views.SingleOrDefault() ?? throw MessagingError.Missing();
            IQueryable<Message> messages = db.Messages.AsNoTracking().Where(x => x.ConversationId == conversationId);
            if (beforeMessageId is { } before)
            {
                var sentAt = await messages.Where(x => x.Id == before).Select(x => (DateTime?)x.SentAt).SingleOrDefaultAsync(ct)
                    ?? throw MessagingError.Missing();

                messages = db.Messages.FromSql($"""
                    SELECT * FROM public.messages
                    WHERE conversation_id = {conversationId} AND (sent_at, message_id) < ({sentAt}, {before})
                    """).AsNoTracking();
            }
            var batch = await (from message in messages
                               join user in db.Users on message.SenderUserId equals user.Id
                               orderby message.SentAt descending, message.Id descending
                               select new MessageView(message.Id, user.Id, user.FullName, message.Content, message.SentAt))
                .Take(size + 1).ToArrayAsync(ct);
            return new HistoryView(view, batch.Take(size).ToArray(), batch.Length > size ? batch[size - 1].MessageId : null);
        }, ct);

    public Task<MessageView> SendAsync(RfqActor actor, Guid conversationId, string? content, CancellationToken ct, Guid? clientMessageId = null) =>
        TransactionAsync(IsolationLevel.ReadCommitted, async db =>
        {
            var access = await IdentityAsync(db, actor, ct);
            var thread = await Visible(db, actor, access).SingleOrDefaultAsync(x => x.Id == conversationId, ct)
                ?? throw MessagingError.Missing();

            await LockContextAsync(db, thread.ProjectId, thread.ContextType, thread.ContextId ?? thread.ProjectId, ct);
            await LockIdentitiesAsync(db, [actor.UserId], [actor.OrganizationId!.Value], ct);
            access = await IdentityAsync(db, actor, ct);
            if (!await Visible(db, actor, access).AnyAsync(x => x.Id == conversationId, ct))
                throw MessagingError.Missing();
            var participant = await db.ConversationParticipants.AsNoTracking()
                .SingleAsync(x => x.ConversationId == conversationId && x.UserId == actor.UserId, ct);
            if (!Message.TryNormalize(content, out var normalized)) throw MessagingError.Invalid("content");

            if (clientMessageId == Guid.Empty) throw MessagingError.Invalid("clientMessageId");
            if (clientMessageId is { } id)
            {
                await db.Database.SqlQuery<Guid>($"""
                    SELECT conversation_id AS "Value" FROM public.conversations WHERE conversation_id = {conversationId} FOR UPDATE
                    """).ToListAsync(ct);
                var replay = await db.Messages.AsNoTracking().SingleOrDefaultAsync(m =>
                    m.ConversationId == conversationId && m.SenderUserId == actor.UserId && m.ClientMessageId == id, ct);
                if (replay is not null)
                {
                    if (replay.Content != normalized)
                        throw MessagingError.SendConflict();
                    return new MessageView(replay.Id, replay.SenderUserId, access.FullName, replay.Content, replay.SentAt);
                }
            }

            var now = UtcNow();
            var message = Message.Send(participant, normalized, now < participant.JoinedAt ? participant.JoinedAt : now, clientMessageId);
            db.Messages.Add(message);
            var recipients = await MessageRecipientsAsync(db, thread, actor.UserId, ct);
            await NotificationWriter.StageAsync(db, recipients, actor.UserId, NotificationType.NewMessage, message.Id.ToString("D"),
                new(NotificationResource.Conversation, conversationId), message.SentAt, ct);
            await db.SaveChangesAsync(ct);
            return new MessageView(message.Id, message.SenderUserId, access.FullName, message.Content, message.SentAt);
        }, ct);

    private static async Task<IQueryable<User>> MessageRecipientsAsync(BuildProDbContext db, Conversation thread, Guid senderId,
        CancellationToken ct)
    {
        var projectOrg = await db.Projects.Where(p => p.Id == thread.ProjectId).Select(p => p.OrganizationId).SingleAsync(ct);
        var resourceId = thread.ContextId ?? thread.ProjectId;
        Guid? supplierId = thread.ContextType switch
        {
            ConversationContext.PurchaseOrder => await db.PurchaseOrders.Where(po => po.Id == resourceId)
                .Select(po => (Guid?)po.SupplierId).SingleAsync(ct),
            ConversationContext.Delivery => await (from delivery in db.Deliveries
                join po in db.PurchaseOrders on delivery.PurchaseOrderId equals po.Id
                where delivery.Id == resourceId select (Guid?)po.SupplierId).SingleAsync(ct),
            _ => null
        };
        var context = new AuthorizedContext(new(thread.ContextType, resourceId, ""), thread.ProjectId, supplierId);
        return EligibleRecipients(db, projectOrg, senderId, context).Where(user =>
            db.ConversationParticipants.Any(p => p.ConversationId == thread.Id && p.UserId == user.Id));
    }

    private static async Task<ConversationView[]> ViewsAsync(BuildProDbContext db, IQueryable<Conversation> query, CancellationToken ct)
    {
        var rows = await query.Select(c => new
        {
            Thread = c,
            Title = c.ContextType == ConversationContext.Project
                ? db.Projects.Where(p => p.Id == c.ProjectId).Select(p => p.Name).Single()
                : c.ContextType == ConversationContext.Rfq
                    ? db.Rfqs.Where(r => r.Id == c.ContextId).Select(r => r.Title).Single()
                    : c.ContextType == ConversationContext.PurchaseOrder
                        ? db.PurchaseOrders.Where(p => p.Id == c.ContextId).Select(p => p.PoNumber).Single()
                        : (from delivery in db.Deliveries
                           join order in db.PurchaseOrders on delivery.PurchaseOrderId equals order.Id
                           where delivery.Id == c.ContextId
                           select order.PoNumber).Single()
        }).ToArrayAsync(ct);
        if (rows.Length == 0) return [];

        var ids = rows.Select(x => x.Thread.Id).ToArray();
        var participants = await (from p in db.ConversationParticipants.AsNoTracking()
                                  join user in db.Users on p.UserId equals user.Id
                                  where ids.Contains(p.ConversationId)
                                  orderby user.FullName, user.Id
                                  select new { p.ConversationId, User = new ParticipantView(user.Id, user.FullName) }).ToArrayAsync(ct);
        var byThread = participants.ToLookup(x => x.ConversationId, x => x.User);
        return rows.Select(x => new ConversationView(x.Thread.Id,
            new(x.Thread.ContextType, x.Thread.ContextId ?? x.Thread.ProjectId, x.Title), x.Thread.CreatedAt,
            byThread[x.Thread.Id].ToArray())).ToArray();
    }

    private static async Task LockContextAsync(BuildProDbContext db, Guid projectId, string type, Guid resourceId, CancellationToken ct)
    {
        // Project membership writes take an exclusive lock on this Project.
        await db.Database.SqlQuery<Guid>($"""
            SELECT project_id AS "Value" FROM public.projects WHERE project_id = {projectId} FOR SHARE
            """).ToListAsync(ct);
        if (type == ConversationContext.Rfq) await PostgresRfqRowLock.AcquireAsync(db, resourceId, ct);
    }

    private static async Task LockIdentitiesAsync(BuildProDbContext db, Guid[] users, Guid[] organizations, CancellationToken ct)
    {
        await db.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value" FROM public.organizations
            WHERE organization_id = ANY({organizations}) ORDER BY organization_id FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value" FROM public.users WHERE user_id = ANY({users}) ORDER BY user_id FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT supplier_id AS "Value" FROM public.suppliers
            WHERE organization_id = ANY({organizations}) ORDER BY supplier_id FOR SHARE
            """).ToListAsync(ct);
    }

    private static void RequirePage(int page, int size)
    {
        if (page is < 1 or > 10000 || size is < 1 or > 100) throw MessagingError.InvalidPage();
    }

    private static RfqPageInfo Page(int page, int size, long total) => new(page, size, total, (total + size - 1) / size);

    private async Task<T> TransactionAsync<T>(IsolationLevel isolation, Func<BuildProDbContext, Task<T>> operation, CancellationToken ct)
    {
        if (factory is null) throw new MessagingError(503, "MESSAGING_STORAGE_UNAVAILABLE");
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await operation(db);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw new MessagingError(503, "MESSAGING_STORAGE_UNAVAILABLE");
        }
    }

    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
