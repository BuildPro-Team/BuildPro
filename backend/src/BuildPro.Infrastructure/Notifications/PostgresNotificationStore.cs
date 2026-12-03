using BuildPro.Application.Notifications;
using BuildPro.Domain.Notifications;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Persistence.Notifications;
using BuildPro.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Notifications;

internal sealed class PostgresNotificationStore(IDbContextFactory<BuildProDbContext>? factory = null) : INotificationStore
{
    public Task<NotificationPage> ListAsync(Guid recipient, bool? isRead, Guid? cursor, int limit, CancellationToken ct) =>
        QueryAsync<NotificationPage>(async db =>
        {
            if (limit is < 1 or > 100 || cursor == Guid.Empty) throw NotificationError.Invalid();
            var owned = Owned(db, recipient);
            var rows = owned.AsNoTracking();
            if (isRead is { } read) rows = rows.Where(n => n.IsRead == read);
            if (cursor is { } id)
            {
                // Resolve against the recipient's entire inbox so marking the cursor read does not invalidate it.
                var position = await owned.AsNoTracking().Where(n => n.Id == id).Select(n => new { n.CreatedAt }).SingleOrDefaultAsync(ct)
                    ?? throw NotificationError.Invalid();
                rows = db.Set<Notification>().FromSql($"""
                    SELECT * FROM public.notifications
                    WHERE recipient_user_id = {recipient} AND (created_at, notification_id) < ({position.CreatedAt}, {id})
                    """).AsNoTracking();
                if (isRead is { } cursorRead) rows = rows.Where(n => n.IsRead == cursorRead);
            }
            var batch = await rows.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(limit + 1)
                .Select(n => new NotificationView(n.Id, n.Type.ToString(), n.Content, n.IsRead, n.CreatedAt)).ToArrayAsync(ct);
            return new(batch.Take(limit).ToArray(), batch.Length > limit ? batch[limit - 1].NotificationId : null);
        }, ct);

    public Task<long> UnreadCountAsync(Guid recipient, CancellationToken ct) =>
        QueryAsync(db => Owned(db, recipient).LongCountAsync(n => !n.IsRead, ct), ct);

    public Task<bool> MarkReadAsync(Guid recipient, Guid id, CancellationToken ct) =>
        QueryAsync(async db =>
        {
            var notification = await Owned(db, recipient).SingleOrDefaultAsync(n => n.Id == id, ct);
            if (notification is null) return false;
            if (!notification.IsRead)
            {
                notification.MarkRead();
                await db.SaveChangesAsync(ct);
            }
            return true;
        }, ct);

    public Task<NotificationDestination?> DestinationAsync(Guid recipient, Guid id, CancellationToken ct) =>
        QueryAsync(db => db.Set<NotificationLink>().AsNoTracking()
            .Where(link => link.NotificationId == id && link.RecipientUserId == recipient)
            .Select(link => new NotificationDestination(link.ResourceType, link.ResourceId, link.Supplier))
            .SingleOrDefaultAsync(ct), ct);

    private static IQueryable<Notification> Owned(BuildProDbContext db, Guid recipient) =>
        db.Set<Notification>().Where(n => n.RecipientUserId == recipient);

    private async Task<T> QueryAsync<T>(Func<BuildProDbContext, Task<T>> query, CancellationToken ct)
    {
        if (factory is null) throw NotificationError.Unavailable();
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            return await query(db);
        }
        catch (Exception error) when (PostgresProjectStore.IsUnavailable(error))
        {
            throw NotificationError.Unavailable();
        }
    }
}
