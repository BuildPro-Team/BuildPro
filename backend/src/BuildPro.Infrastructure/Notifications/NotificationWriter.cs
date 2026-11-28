using BuildPro.Application.Notifications;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Notifications;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Persistence.Notifications;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Notifications;

internal static class NotificationWriter
{
    internal static IQueryable<User> Buyers(BuildProDbContext db, Guid projectId,
        bool managers, bool procurement, bool engineers) =>
        from user in ActiveUsers(db, OrganizationType.ConstructionCompany)
        join project in db.Projects on user.OrganizationId equals (Guid?)project.OrganizationId
        where project.Id == projectId &&
            (managers && user.Roles.Any(r => r.Role.Code == RoleCodes.Manager) ||
             db.ProjectMembers.Any(m => m.ProjectId == projectId && m.UserId == user.Id) &&
                user.Roles.Any(r => procurement && r.Role.Code == RoleCodes.ProcurementOfficer ||
                    engineers && r.Role.Code == RoleCodes.SiteEngineer))
        select user;

    internal static IQueryable<User> Suppliers(BuildProDbContext db, Guid[] suppliers, bool requireActiveProfile) =>
        from user in ActiveUsers(db, OrganizationType.Supplier)
        where user.Roles.Any(r => r.Role.Code == RoleCodes.Supplier) && db.Suppliers.Any(s =>
            s.OrganizationId == user.OrganizationId && suppliers.Contains(s.Id) &&
            (!requireActiveProfile || s.Status == SupplierStatus.Active))
        select user;

    private static IQueryable<User> ActiveUsers(BuildProDbContext db, OrganizationType type) =>
        from user in db.Users.AsNoTracking()
        join organization in db.Organizations on user.OrganizationId equals (Guid?)organization.Id
        where user.Status == UserStatus.Active && organization.Status == OrganizationStatus.Active && organization.Type == type
        select user;

    // Called inside the producer's transaction. The business guard and the unique
    // recipient/event constraint protect retries and roll back with the business write.
    internal static async Task StageAsync(BuildProDbContext db, IQueryable<User> eligible, Guid actor,
        NotificationType type, string occurrence, NotificationDestination destination, DateTime now, CancellationToken ct)
    {
        var key = $"{type}:{occurrence}";
        var recipients = await eligible.Where(user => user.Id != actor).Select(user => user.Id).Distinct().ToArrayAsync(ct);
        foreach (var recipient in recipients)
        {
            var notification = Notification.Create(recipient, type, now);
            db.Add(notification);
            db.Add(new NotificationLink(notification.Id, recipient, key, destination.ResourceType, destination.ResourceId, destination.Supplier));
        }
    }
}
