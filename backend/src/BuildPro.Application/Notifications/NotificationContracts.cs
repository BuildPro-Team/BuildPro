using BuildPro.Application.Deliveries;
using BuildPro.Application.MaterialRequests;
using BuildPro.Application.Messaging;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Quotations;
using BuildPro.Application.Rfqs;

namespace BuildPro.Application.Notifications;

public sealed record NotificationView(Guid NotificationId, string NotificationType, string Content, bool IsRead, DateTime CreatedAt);
public sealed record NotificationPage(IReadOnlyList<NotificationView> Data, Guid? NextCursor);
public sealed record UnreadNotifications(long Count);
public sealed record NotificationDestination(string ResourceType, Guid ResourceId, bool Supplier = false);

public static class NotificationResource
{
    public const string MaterialRequest = "MATERIAL_REQUEST";
    public const string Rfq = "RFQ";
    public const string Quotation = "QUOTATION";
    public const string PurchaseOrder = "PURCHASE_ORDER";
    public const string Delivery = "DELIVERY";
    public const string Conversation = "CONVERSATION";
}

public interface INotificationStore
{
    Task<NotificationPage> ListAsync(Guid recipient, bool? isRead, Guid? cursor, int limit, CancellationToken ct);
    Task<long> UnreadCountAsync(Guid recipient, CancellationToken ct);
    Task<bool> MarkReadAsync(Guid recipient, Guid id, CancellationToken ct);
    Task<NotificationDestination?> DestinationAsync(Guid recipient, Guid id, CancellationToken ct);
}

public sealed class NotificationError(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public static NotificationError Invalid() => new(400, "NOTIFICATION_INVALID_REQUEST");
    public static NotificationError Missing() => new(404, "RESOURCE_NOT_FOUND");
    public static NotificationError Unavailable() => new(503, "NOTIFICATION_UNAVAILABLE");
}

public sealed class NotificationNavigation(INotificationStore store, MaterialRequestService requests, IRfqStore rfqs,
    IQuotationStore quotations, IPurchaseOrderStore orders, IDeliveryStore deliveries, IMessagingStore messaging)
{
    public async Task<NotificationDestination> OpenAsync(RfqActor actor, Guid notificationId, CancellationToken ct)
    {
        var destination = await store.DestinationAsync(actor.UserId, notificationId, ct) ?? throw NotificationError.Missing();
        try
        {
            var id = destination.ResourceId;
            switch (destination.ResourceType)
            {
                case NotificationResource.MaterialRequest:
                    var result = await requests.DetailAsync(new(actor.UserId, actor.OrganizationId), id, ct);
                    if (result.Error?.Kind == MaterialRequestErrorKind.Unavailable) throw NotificationError.Unavailable();
                    if (result.Error is not null) throw NotificationError.Missing();
                    break;
                case NotificationResource.Rfq: await rfqs.InvitedDetailAsync(actor, id, ct); break;
                case NotificationResource.Quotation: await quotations.BuyerDetailAsync(actor, id, ct); break;
                case NotificationResource.PurchaseOrder: await orders.DetailAsync(actor, destination.Supplier, id, ct); break;
                case NotificationResource.Delivery: await deliveries.DetailAsync(actor, destination.Supplier, id, ct); break;
                case NotificationResource.Conversation: await messaging.HistoryAsync(actor, id, null, 1, ct); break;
                default: throw NotificationError.Missing();
            }
        }
        catch (RfqError error) { throw DestinationError(error.Status); }
        catch (QuotationError error) { throw DestinationError(error.Status); }
        catch (PurchaseOrderError error) { throw DestinationError(error.Status); }
        catch (DeliveryError error) { throw DestinationError(error.Status); }
        catch (MessagingError error) { throw DestinationError(error.Status); }
        return destination;
    }

    private static NotificationError DestinationError(int status) =>
        status == 503 ? NotificationError.Unavailable() : NotificationError.Missing();
}
