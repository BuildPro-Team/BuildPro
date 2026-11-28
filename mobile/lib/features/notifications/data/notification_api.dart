import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';

typedef InboxNotification = ({
  String id,
  String content,
  bool isRead,
  DateTime createdAt,
});
typedef NotificationPage = ({List<InboxNotification> rows, String? nextCursor});

class NotificationFailure extends ProjectFailure {
  const NotificationFailure({super.status, super.code});

  @override
  String get message => switch (status) {
    401 => 'Your session has ended. Sign in again.',
    404 => 'This notification or its resource is unavailable to your account.',
    _ => 'Notifications could not be updated. Try again.',
  };
}

class NotificationApi {
  const NotificationApi(this._request);
  final AuthenticatedRequest _request;

  Future<NotificationPage> list(String? cursor, RequestCancellation cancel) =>
      _call(cursor == null ? '' : '?cursor=${uuid(cursor)}', cancel, (json) {
        final page = object(json);
        final rows = page['data'];
        if (rows is! List) invalidProjectResponse();
        final next = page['nextCursor'];
        return (
          rows: List<InboxNotification>.unmodifiable(
            rows.map((entry) {
              final item = object(entry);
              final isRead = item['isRead'];
              if (isRead is! bool) invalidProjectResponse();
              return (
                id: uuid(item['notificationId']),
                content: text(item['content']),
                isRead: isRead,
                createdAt: utcDate(item['createdAt']),
              );
            }),
          ),
          nextCursor: next == null ? null : uuid(next),
        );
      });

  Future<int> count(RequestCancellation cancel) =>
      _call('/unread-count', cancel, (json) {
        final count = object(json)['count'];
        if (count is! int || count < 0) invalidProjectResponse();
        return count;
      });

  Future<bool> markRead(String id, RequestCancellation cancel) =>
      _call('/${uuid(id)}/mark-read', cancel, (_) => true, method: 'POST');

  Future<String> open(String id, RequestCancellation cancel) =>
      _call('/${uuid(id)}/destination', cancel, (json) {
        final target = object(json);
        final resource = uuid(target['resourceId']);
        final supplier = target['supplier'];
        if (supplier is! bool) invalidProjectResponse();
        final branch = supplier ? '/supplier' : '';
        return switch (target['resourceType']) {
          'MATERIAL_REQUEST' => '/material-requests/$resource',
          'RFQ' => '/supplier/rfqs/$resource',
          'QUOTATION' => '/quotations/$resource',
          'PURCHASE_ORDER' => '$branch/purchase-orders/$resource',
          'DELIVERY' => '$branch/deliveries/$resource',
          'CONVERSATION' => '/messages/$resource',
          _ => invalidProjectResponse(),
        };
      });

  Future<T> _call<T>(
    String route,
    RequestCancellation cancel,
    T Function(Object?) parse, {
    String method = 'GET',
  }) async {
    try {
      final response = await _request(
        '/notifications$route',
        method: method,
        cancellation: cancel,
      );
      cancel.check();
      return parse(response.data);
    } on ResourceFailure catch (failure) {
      throw NotificationFailure(status: failure.status, code: failure.code);
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const NotificationFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }
}
