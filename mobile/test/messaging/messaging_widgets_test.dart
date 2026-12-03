import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const _rfq = '019a2f32-1234-7000-8000-000000000920';
const _thread = '019a2f32-1234-7000-8000-000000000921';
const _partner = '019a2f32-1234-7000-8000-000000000922';
const _competitor = '019a2f32-1234-7000-8000-000000000923';
const _message = '019a2f32-1234-7000-8000-000000000924';
const _creation = '/messages/new/RFQ/$_rfq';
const _history = '/conversations/$_thread';
const _literal = '<b>Literal message</b>\nSecond line';
const _time = '2026-11-28T16:00:00Z';

class _MessagingFake extends ProjectFakeApi {
  _MessagingFake(String role)
    : supplied = role == 'SUPPLIER',
      super(roles: [role]);
  final bool supplied;
  bool revoked = false, sent = false, failNextSend = true;
  int directoryReads = 0;
  final writes = <({String path, Map<String, Object?>? body})>[];
  static const context = {
    'contextType': 'RFQ',
    'resourceId': _rfq,
    'title': 'Harbor expansion',
  };
  static const metadata = {
    'conversationId': _thread,
    'context': context,
    'createdAt': _time,
    'participants': [
      {'userId': _partner, 'fullName': 'Atlas Supplier'},
      {'userId': _competitor, 'fullName': 'Procurement'},
    ],
  };
  static const message = {
    'messageId': _message,
    'senderUserId': _competitor,
    'senderName': 'Procurement',
    'content': _literal,
    'sentAt': _time,
  };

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
    if (path.startsWith('/conversation-contexts/')) {
      directoryReads++;
      return const ResourceResponse({
        'context': context,
        'data': [
          {
            'userId': _partner,
            'fullName': 'Atlas Supplier',
            'organizationName': 'Atlas',
            'supplierOrganizationId': _partner,
          },
          {
            'userId': _competitor,
            'fullName': 'Coast Supplier',
            'organizationName': 'Coast',
            'supplierOrganizationId': _competitor,
          },
        ],
        'page': {'number': 1, 'size': 25, 'totalItems': 2, 'totalPages': 1},
      }, null);
    }
    if (path == '/conversations' && method == 'POST') {
      writes.add((path: path, body: body));
      return const ResourceResponse(metadata, null);
    }
    if (path.startsWith(_history)) {
      if (revoked) throw const ResourceFailure(status: 404);
      if (method == 'POST') {
        writes.add((path: path, body: body));
        if (failNextSend) {
          failNextSend = false;
          throw const ResourceFailure(status: 503);
        }
        sent = true;
        return const ResourceResponse(message, null);
      }
      final oldest = path.contains('beforeMessageId=');
      return ResourceResponse({
        'conversation': metadata,
        'messages': oldest
            ? [
                {...message, 'content': 'Previous note'},
              ]
            : supplied || sent
            ? [message]
            : [],
        'beforeMessageId': oldest || !(supplied || sent) ? null : _message,
      }, null);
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
  testWidgets('Buyer selects one supplier and sends literal text', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(390, 1050);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final api = _MessagingFake('PROCUREMENT_OFFICER');
    await start(tester, api, path: _creation);
    await tester.tap(find.text('Atlas Supplier'));
    await tester.pumpAndSettle();
    final coast = tester.widget<CheckboxListTile>(
      find.widgetWithText(CheckboxListTile, 'Coast Supplier'),
    );
    expect(coast.onChanged, isNull);
    await tap(tester, 'Create conversation');
    await tester.enterText(
      find.widgetWithText(TextFormField, 'Message'),
      _literal,
    );
    await tester.pumpAndSettle();
    await tap(tester, 'Send message');
    expect(
      find.textContaining('The result could not be confirmed'),
      findsOneWidget,
    );
    await tap(tester, 'Send message');
    expect(find.text(_literal), findsOneWidget);
    expect(api.writes.map((write) => write.path), [
      '/conversations',
      '$_history/messages',
      '$_history/messages',
    ]);
    expect(api.writes.first.body, {
      'contextType': 'RFQ',
      'resourceId': _rfq,
      'participantIds': [_partner],
    });
    expect(api.writes[1].body, api.writes[2].body);
    expect(api.writes.last.body, {
      'content': _literal,
      'clientMessageId': matches(RegExp(r'^[0-9a-f-]{36}$')),
    });
    await tap(tester, 'Older messages');
    expect(find.text('Previous note'), findsOneWidget);
  });

  testWidgets(
    'Supplier history and compose area disappear after a denied refresh',
    (tester) async {
      final api = _MessagingFake('SUPPLIER');
      await start(tester, api, path: '/messages/$_thread');
      expect(find.text(_literal), findsOneWidget);
      api.revoked = true;
      await tap(tester, 'Refresh messages');
      expect(
        find.textContaining('unavailable to your account'),
        findsOneWidget,
      );
      expect(find.text(_literal), findsNothing);
      expect(find.widgetWithText(TextFormField, 'Message'), findsNothing);
    },
  );

  testWidgets(
    'Supplier creation route stays unavailable without directory calls',
    (tester) async {
      final api = _MessagingFake('SUPPLIER');
      await start(tester, api, path: _creation);
      expect(find.text('Messaging access unavailable'), findsOneWidget);
      expect(api.directoryReads, 0);
    },
  );
}
