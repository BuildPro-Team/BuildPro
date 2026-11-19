import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import 'material_request_fakes.dart';

Future<void> tapText(WidgetTester tester, String text) async {
  final target = find
      .ancestor(
        of: find.text(text),
        matching: find.byWidgetPredicate(
          (widget) => widget is ButtonStyleButton,
        ),
      )
      .last;
  await tester.ensureVisible(target);
  await tester.pumpAndSettle();
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<void> tapTooltip(WidgetTester tester, String tooltip) async {
  final target = find.byTooltip(tooltip).first;
  // The detail ListView builds lazily; return to the top so item rows exist.
  if (target.evaluate().isEmpty) {
    await tester.drag(find.byType(Scrollable).first, const Offset(0, 3000));
    await tester.pumpAndSettle();
  }
  await tester.ensureVisible(target);
  await tester.pumpAndSettle();
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<void> start(
  WidgetTester tester,
  MaterialRequestFakeApi api,
  String path,
) async {
  final auth = AuthController(api, FakeStore()..value = fixtureSecret);
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(authController: auth, initialRoute: path),
  );
  await tester.pumpAndSettle();
}

Iterable<String?> writeTags(MaterialRequestFakeApi api) => api.calls
    .where(
      (call) => call.method != 'GET' && !call.path.startsWith('/projects/'),
    )
    .map((call) => call.ifMatch);

void main() {
  for (final width in [320.0, 390.0]) {
    testWidgets(
      'Site Engineer drafts, edits and submits at ${width.toInt()}px',
      (tester) async {
        tester.view.physicalSize = Size(width, 900);
        tester.view.devicePixelRatio = 1;
        addTearDown(tester.view.resetPhysicalSize);
        addTearDown(tester.view.resetDevicePixelRatio);
        final api = MaterialRequestFakeApi();
        await start(tester, api, '/projects/$projectId/material-requests');
        expect(find.text('No Material Requests found.'), findsOneWidget);
        await tapText(tester, 'New Material Request');
        await tapText(tester, 'Create draft');
        expect(find.text('Draft'), findsWidgets);
        expect(
          tester
              .widget<FilledButton>(
                find.widgetWithText(FilledButton, 'Submit for approval'),
              )
              .onPressed,
          isNull,
        );

        await tapText(tester, 'Add item');
        await tester.enterText(
          find.widgetWithText(TextField, 'Search Materials'),
          'cement',
        );
        await tapTooltip(tester, 'Search');
        await tapText(tester, 'Choose');
        await tester.enterText(
          find.widgetWithText(TextField, 'Quantity in bag'),
          '1e3',
        );
        await tapText(tester, 'Add item');
        expect(
          find.textContaining('Enter a quantity greater than 0'),
          findsOneWidget,
        );
        expect(
          api.calls.where((call) => call.path.endsWith('/items')),
          isEmpty,
        );
        await tester.enterText(
          find.widgetWithText(TextField, 'Quantity in bag'),
          '12.500',
        );
        await tester.enterText(
          find.widgetWithText(TextField, 'Specification (optional)'),
          '  Type I  ',
        );
        await tapText(tester, 'Add item');
        expect(find.text('Item added.'), findsOneWidget);
        expect(find.textContaining('12.500 bag'), findsOneWidget);
        expect(api.calls.lastWhere((c) => c.path.endsWith('/items')).body, {
          'materialId': cementId,
          'requestedQuantity': '12.500',
          'specification': 'Type I',
        });

        await tapText(tester, 'Add item');
        expect(find.text('Already requested'), findsOneWidget);
        await tapText(tester, 'Cancel');

        await tapTooltip(tester, 'Edit Synthetic cement');
        await tester.enterText(
          find.widgetWithText(TextField, 'Quantity in bag'),
          '13',
        );
        await tapText(tester, 'Save item');
        expect(find.textContaining('13 bag'), findsOneWidget);
        expect(api.calls.last.body, {'requestedQuantity': '13'});

        await tapText(tester, 'Submit for approval');
        expect(find.text('Submit for approval?'), findsOneWidget);
        await tapText(tester, 'Submit request');
        expect(find.text('Pending approval'), findsOneWidget);
        expect(find.text('Submit for approval'), findsNothing);
        expect(find.byTooltip('Edit Synthetic cement'), findsNothing);
        expect(
          writeTags(api).every(
            (tag) =>
                RegExp(r'^"mr-v1\.[A-Za-z0-9_-]{43}"$').hasMatch(tag ?? ''),
          ),
          isTrue,
        );
        expect(tester.takeException(), isNull);
      },
    );
  }

  for (final role in ['MANAGER', 'PROCUREMENT_OFFICER']) {
    testWidgets('$role has read-only Material Request access', (tester) async {
      final api = MaterialRequestFakeApi(
        roles: [role],
        seed: [
          requestJson(
            owner: '019a2f32-1234-7000-8000-000000000077',
            items: [
              {
                'materialRequestItemId': '019a2f32-1234-7000-8000-000000000031',
                'materialId': cementId,
                'materialName': 'Synthetic cement',
                'requestedQuantity': '5',
                'unit': 'bag',
                'specification': null,
              },
            ],
          ),
        ],
      );
      await start(tester, api, '/projects/$projectId/material-requests');
      expect(find.textContaining('Your access is read-only.'), findsOneWidget);
      expect(find.text('New Material Request'), findsNothing);
      await tester.tap(find.text('Request by Synthetic Engineer'));
      await tester.pumpAndSettle();
      expect(
        find.text('You have read-only access to this request.'),
        findsOneWidget,
      );
      expect(find.text('Submit for approval'), findsNothing);
      expect(find.byTooltip('Edit Synthetic cement'), findsNothing);
      expect(api.calls.where((call) => call.method != 'GET'), isEmpty);
    });
  }

  testWidgets('submitted, approved and rejected requests are immutable', (
    tester,
  ) async {
    for (final status in ['PENDING_APPROVAL', 'APPROVED', 'REJECTED']) {
      final api = MaterialRequestFakeApi(seed: [requestJson(status: status)]);
      await start(tester, api, '/material-requests/$requestId');
      expect(find.textContaining('content is read-only'), findsOneWidget);
      expect(find.text('Add item'), findsNothing);
      await tester.pumpWidget(const SizedBox.shrink());
    }
  });

  testWidgets(
    'a stale revision keeps the unsaved quantity and retries with the new tag',
    (tester) async {
      final api = MaterialRequestFakeApi(
        seed: [
          requestJson(
            items: [
              {
                'materialRequestItemId': '019a2f32-1234-7000-8000-000000000031',
                'materialId': cementId,
                'materialName': 'Synthetic cement',
                'requestedQuantity': '5',
                'unit': 'bag',
                'specification': null,
              },
            ],
          ),
        ],
      );
      await start(tester, api, '/material-requests/$requestId');
      await tapTooltip(tester, 'Edit Synthetic cement');
      await tester.enterText(
        find.widgetWithText(TextField, 'Quantity in bag'),
        '42.125',
      );
      api.nextRequestFailure = const ResourceFailure(
        status: 412,
        code: 'MATERIAL_REQUEST_VERSION_CONFLICT',
      );
      String? refreshed;
      api.beforeFailure = () =>
          refreshed = api.requests.first['etag'] = api.revision('mr-v1');
      await tapText(tester, 'Save item');
      expect(find.textContaining('Your unsaved input is kept'), findsOneWidget);
      expect(find.widgetWithText(TextField, '42.125'), findsOneWidget);
      await tapText(tester, 'Save item');
      expect(find.textContaining('42.125 bag'), findsOneWidget);
      expect(api.calls.last.ifMatch, refreshed);
    },
  );

  testWidgets('Supplier is denied Material Request routes without API calls', (
    tester,
  ) async {
    final api = MaterialRequestFakeApi(roles: ['SUPPLIER']);
    await start(tester, api, '/material-requests/$requestId');
    expect(find.text('Project access unavailable'), findsOneWidget);
    expect(
      api.calls.where((call) => call.path.contains('material-request')),
      isEmpty,
    );
  });
}
