import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const _id = '019a2f32-1234-7000-8000-000000000950';
const _thread = '019a2f32-1234-7000-8000-000000000952';

class _InboxFake extends ProjectFakeApi {
  _InboxFake() : super(roles: ['SITE_ENGINEER']);
  bool read = false, allowed = false, offline = false;

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    cancellation.check();
    switch (path) {
      case '/notifications/unread-count':
        return ResourceResponse({'count': read ? 0 : 1}, null);
      case '/notifications':
        if (offline) throw const ResourceFailure(status: 503);
        return ResourceResponse({
          'data': [
            {
              'notificationId': _id,
              'content': 'You received a new message.',
              'isRead': read,
              'createdAt': '2026-11-28T14:00:00Z',
            },
          ],
          'nextCursor': null,
        }, null);
      case '/notifications/$_id/mark-read':
        expect(method, 'POST');
        expect(body, isNull);
        read = true;
        return const ResourceResponse(null, null);
      case '/notifications/$_id/destination':
        if (!allowed) throw const ResourceFailure(status: 404);
        return const ResourceResponse({
          'resourceType': 'CONVERSATION',
          'resourceId': _thread,
          'supplier': false,
        }, null);
      case '/conversations/$_thread':
        throw const ResourceFailure(status: 404);
    }
    return super.resource(
      secret,
      path,
      method: method,
      body: body,
      ifMatch: ifMatch,
      cancellation: cancellation,
    );
  }
}

void main() {
  testWidgets(
    'opens inbox from account, marks read and handles a revoked link',
    (tester) async {
      final api = _InboxFake()..offline = true;
      await start(tester, api, path: '/');
      await tap(tester, 'Notifications');
      expect(
        find.text('Notifications could not be updated. Try again.'),
        findsOneWidget,
      );
      api.offline = false;
      await tap(tester, 'Try again');
      expect(find.text('1 unread'), findsOneWidget);
      await tap(tester, 'Open resource');
      expect(
        find.textContaining('unavailable to your account'),
        findsOneWidget,
      );
      await tap(tester, 'Mark as read');
      expect(find.text('0 unread'), findsOneWidget);
      expect(find.text('Mark as read'), findsNothing);
      api.allowed = true;
      await tap(tester, 'Open resource');
      expect(find.text('Conversation'), findsOneWidget);
    },
  );
}
