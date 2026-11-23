import 'dart:async';

import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_api.dart';
import 'package:buildpro_mobile/features/material_requests/presentation/material_request_approval_panels.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';
import 'material_request_fakes.dart';
import 'material_request_widgets_test.dart' show tapText;

final freshTag = '"mr-v1.${'E' * 43}"';
final resultTag = '"mr-v1.${'I' * 43}"';

class ApprovalFixture extends ProjectFakeApi {
  late FutureOr<ResourceResponse> Function(String path, String method) respond;
  final requests = <RequestCancellation>[];

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    calls.add((path: path, method: method, body: body, ifMatch: ifMatch));
    requests.add(cancellation);
    return respond(path, method);
  }
}

Future<AuthController> mount(
  WidgetTester tester,
  ApprovalFixture fixture, {
  bool history = false,
}) async {
  final secure = FakeStore()..value = fixtureSecret;
  final auth = AuthController(fixture, secure);
  addTearDown(auth.dispose);
  final api = MaterialRequestApprovalApi(auth.request);
  await auth.restore();
  await tester.pumpWidget(
    MaterialApp(
      home: Scaffold(
        body: ListenableBuilder(
          listenable: auth,
          builder: (context, _) {
            if (auth.status != AuthStatus.authenticated) {
              return const Text('Signed out');
            }
            final key = ValueKey((auth.generation, requestId));
            return SingleChildScrollView(
              child: Column(
                children: [
                  TextButton(
                    onPressed: auth.logout,
                    child: const Text('Sign out'),
                  ),
                  if (history)
                    MaterialRequestHistoryPanel(
                      key: key,
                      api: api,
                      requestId: requestId,
                    )
                  else
                    MaterialRequestDecisionPanel(
                      key: key,
                      api: api,
                      requestId: requestId,
                    ),
                ],
              ),
            );
          },
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  return auth;
}

void main() {
  testWidgets(
    'Manager retains the reason and explicitly retries on the fresh tag',
    (tester) async {
      tester.view.physicalSize = const Size(320, 900);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      var read = 0;
      var write = 0;
      final fixture = ApprovalFixture()
        ..respond = (_, method) {
          if (method == 'GET') {
            final initial = read++ == 0;
            return ResourceResponse(
              requestJson(
                status: 'PENDING_APPROVAL',
                items: [
                  {
                    'materialRequestItemId': rebarId,
                    'materialId': cementId,
                    'materialName': 'Fixture cement',
                    'requestedQuantity': initial ? '1.000' : '2.000',
                    'unit': 'bag',
                    'specification': null,
                  },
                ],
              ),
              initial ? requestTag : freshTag,
            );
          }
          if (write++ == 0) throw const ResourceFailure(status: 412);
          return ResourceResponse(requestJson(status: 'REJECTED'), resultTag);
        };
      await mount(tester, fixture);
      await tester.tap(
        find.byWidgetPredicate((widget) => widget is DropdownButtonFormField),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.text('Reject').last);
      await tester.pumpAndSettle();
      await tapText(tester, 'Submit decision');
      expect(find.text('Enter a reason for this decision.'), findsOneWidget);
      expect(
        tester
            .widget<EditableText>(find.byType(EditableText))
            .focusNode
            .hasFocus,
        isTrue,
      );
      expect(write, 0);
      await tester.enterText(find.byType(TextField), '  Check the grade 🌍  ');
      await tapText(tester, 'Submit decision');
      expect(find.text('2.000 bag'), findsOneWidget);
      expect(find.text('  Check the grade 🌍  '), findsOneWidget);
      expect(write, 1);
      await tapText(tester, 'Submit decision again');
      expect(find.text('Current status Rejected'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
      final writes = fixture.calls.where((call) => call.method == 'POST');
      expect(writes.map((call) => call.ifMatch), [requestTag, freshTag]);
      expect(writes.map((call) => call.body), [
        {'comments': 'Check the grade 🌍'},
        {'comments': 'Check the grade 🌍'},
      ]);
    },
  );

  testWidgets(
    'unchanged revision blocks retry and revoked access clears the draft',
    (tester) async {
      var reads = 0;
      final fixture = ApprovalFixture()
        ..respond = (_, method) {
          if (method == 'POST') throw const ResourceFailure(status: 412);
          if (++reads == 3) throw const ResourceFailure(status: 404);
          return ResourceResponse(
            requestJson(status: 'PENDING_APPROVAL'),
            requestTag,
          );
        };
      await mount(tester, fixture);
      await tester.enterText(find.byType(TextField), 'Private draft');
      await tapText(tester, 'Submit decision');
      expect(
        tester
            .widget<FilledButton>(
              find.widgetWithText(FilledButton, 'Submit decision again'),
            )
            .onPressed,
        isNull,
      );
      await tapText(tester, 'Reload latest data');
      expect(find.byType(TextField), findsNothing);
      expect(find.text('Reload latest data'), findsNothing);
      expect(
        fixture.calls.where((call) => call.method == 'POST'),
        hasLength(1),
      );
    },
  );

  testWidgets(
    'requester history clears a previously visible reason on revoked access',
    (tester) async {
      var reads = 0;
      final fixture = ApprovalFixture()
        ..respond = (_, _) {
          if (++reads == 2) throw const ResourceFailure(status: 404);
          return const ResourceResponse({
            'data': [
              {
                'materialRequestDecisionId': cementId,
                'materialRequestId': requestId,
                'decidedByUserId': userId,
                'decision': 'MODIFICATION_REQUESTED',
                'comments': 'Correct the grade',
                'decidedAt': '2026-11-23T10:05:00Z',
              },
            ],
            'page': {'number': 1, 'size': 25, 'totalItems': 1, 'totalPages': 1},
          }, null);
        };
      await mount(tester, fixture, history: true);
      expect(find.text('Modification requested'), findsOneWidget);
      expect(find.textContaining('Correct the grade'), findsOneWidget);
      await tapText(tester, 'Refresh decision history');
      expect(find.textContaining('Correct the grade'), findsNothing);
      expect(find.text('Reload latest data'), findsNothing);
      expect(fixture.calls.map((call) => call.method), ['GET', 'GET']);
    },
  );

  testWidgets(
    'auth logout cancels an in-flight decision and ignores its response',
    (tester) async {
      final held = Completer<ResourceResponse>();
      final fixture = ApprovalFixture()
        ..respond = (_, method) => method == 'POST'
            ? held.future
            : ResourceResponse(
                requestJson(status: 'PENDING_APPROVAL'),
                requestTag,
              );
      final auth = await mount(tester, fixture);
      await tester.enterText(find.byType(TextField), 'Private draft');
      await tapText(tester, 'Submit decision');
      final pending = fixture.requests.last;
      expect(pending.isCancelled, isFalse);
      expect(find.text('Submitting…'), findsOneWidget);
      await tapText(tester, 'Sign out');
      expect(auth.status, AuthStatus.anonymous);
      expect(pending.isCancelled, isTrue);
      held.complete(
        ResourceResponse(requestJson(status: 'APPROVED'), freshTag),
      );
      await tester.pumpAndSettle();
      expect(find.text('Signed out'), findsOneWidget);
      expect(find.text('Current status Approved'), findsNothing);
      expect(find.byType(TextField), findsNothing);
    },
  );
}
