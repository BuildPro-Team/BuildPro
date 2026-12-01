import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_api.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import 'material_request_add_support.dart';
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

  testWidgets('two compact adds persist before revealing the fresh notice', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(390, 740);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    addTearDown(tester.view.resetViewInsets);

    final api = MaterialRequestFakeApi(seed: [requestJson()]);
    api.materials[0]['name'] = 'Search Target Aggregate';
    api.materials[0]['defaultUnit'] = 'kg';
    api.materials[1]['name'] = 'Catalog Fixture Material 03';
    final auth = AuthController(api, FakeStore()..value = fixtureSecret);
    addTearDown(auth.dispose);
    await tester.pumpWidget(
      BuildProApp(
        authController: auth,
        initialRoute: '/material-requests/$requestId',
      ),
    );
    await tester.pumpAndSettle();
    final requests = MaterialRequestApi(auth.request);
    var previous = await requests.detail(requestId, RequestCancellation());
    final posts = api.calls.where(
      (call) =>
          call.method == 'POST' &&
          call.path == '/material-requests/$requestId/items',
    );
    final expectedItems = <(String, String, String, String?)>[];

    for (final (search, name, unit, quantity, specification, materialId) in [
      (
        'Search Target',
        'Search Target Aggregate',
        'kg',
        '12.500',
        'Grade A',
        cementId,
      ),
      (
        'Fixture Material 03',
        'Catalog Fixture Material 03',
        'ton',
        '3',
        null,
        rebarId,
      ),
    ]) {
      expect(
        previous.request.items.any((item) => item.materialId == materialId),
        isFalse,
      );
      await tapText(tester, 'Add item');
      await tester.enterText(
        find.widgetWithText(TextField, 'Search Materials'),
        search,
      );
      await tapTooltip(tester, 'Search');
      expect(find.text(name), findsOneWidget);
      await tapText(tester, 'Choose');
      await tester.enterText(
        find.widgetWithText(TextField, 'Quantity in $unit'),
        quantity,
      );
      if (specification != null) {
        await tester.enterText(
          find.widgetWithText(TextField, 'Specification (optional)'),
          specification,
        );
      }
      tester.view.viewInsets = const FakeViewPadding(bottom: 300);
      await tester.pumpAndSettle();

      final count = posts.length;
      await tapText(tester, 'Add item');
      expect(posts, hasLength(count + 1));
      expect(posts.last.ifMatch, previous.etag);
      final after = await requests.detail(requestId, RequestCancellation());
      expect(after.etag, isNot(previous.etag));
      final item = after.request.items.singleWhere(
        (item) => item.materialId == materialId,
      );
      expectedItems.add((name, quantity, unit, specification));
      expect(
        after.request.items.map(
          (row) => (
            row.materialName,
            row.requestedQuantity,
            row.unit,
            row.specification,
          ),
        ),
        unorderedEquals(expectedItems),
      );

      tester.view.resetViewInsets();
      await tester.pumpAndSettle();
      if (count == 1) {
        // The old native predicate sees nothing even though both writes succeeded.
        expect(materialRequestAddedNotice(), findsNothing);
      }
      await revealMaterialRequestAddedNotice(
        tester,
        item,
        waitFor: (done) async {
          await tester.pumpAndSettle();
          expect(done(), isTrue);
        },
      );
      expect(find.widgetWithText(OutlinedButton, 'Add item'), findsOneWidget);
      expect(find.widgetWithText(FilledButton, 'Add item'), findsNothing);
      expect(find.text('Choose another Material'), findsNothing);
      expect(materialRequestAddedNotice().hitTestable(), findsOneWidget);
      expect(posts, hasLength(count + 1));
      previous = after;
    }
    expect(tester.takeException(), isNull);
  });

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
      if (role == 'MANAGER') {
        expect(find.text('No requests pending approval.'), findsOneWidget);
        await tester.tap(find.byType(DropdownButtonFormField<String>));
        await tester.pumpAndSettle();
        await tester.tap(find.text('All statuses').last);
        await tester.pumpAndSettle();
      }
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

  testWidgets('a dual-role Manager starts in the read-only pending queue', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(320, 900);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final api = MaterialRequestFakeApi(
      roles: const ['MANAGER', 'SITE_ENGINEER'],
      seed: [
        {
          ...requestJson(),
          'materialRequestId': '019a2f32-1234-7000-8000-000000000029',
          'requestedByName': 'Draft Engineer',
        },
        requestJson(status: 'PENDING_APPROVAL'),
      ],
    );
    await start(tester, api, '/projects/$projectId/material-requests');
    expect(find.text('Pending approval queue'), findsOneWidget);
    expect(find.text('Request by Synthetic Engineer'), findsOneWidget);
    expect(find.text('Request by Draft Engineer'), findsNothing);
    expect(find.text('New Material Request'), findsNothing);
    final queueRequest = Uri.parse(api.calls.single.path);
    expect(queueRequest.queryParameters['status'], 'PENDING_APPROVAL');

    await tapText(tester, 'Refresh pending requests');
    expect(
      Uri.parse(api.calls.last.path).queryParameters,
      queueRequest.queryParameters,
    );
    await tester.tap(find.text('Request by Synthetic Engineer'));
    await tester.pumpAndSettle();
    expect(find.textContaining('content is read-only'), findsOneWidget);
    expect(find.text('Add item'), findsNothing);
    expect(api.calls.every((call) => call.method == 'GET'), isTrue);
    expect(tester.takeException(), isNull);
  });

  testWidgets(
    'Manager approves through authenticated detail and refreshes history',
    (tester) async {
      final api = MaterialRequestFakeApi(
        roles: const ['MANAGER'],
        seed: [
          requestJson(
            status: 'PENDING_APPROVAL',
            owner: '019a2f32-1234-7000-8000-000000000077',
          ),
        ],
      );
      final pending = api.requests.single['etag'];
      await start(tester, api, '/material-requests/$requestId');

      await tapText(tester, 'Submit decision');
      expect(api.requests.single['status'], 'APPROVED');
      expect(api.requests.single['etag'], isNot(pending));
      final decision = api.calls.singleWhere(
        (call) => call.path.endsWith('/approve'),
      );
      expect(decision.ifMatch, pending);
      expect(find.text('Approved'), findsWidgets);
      expect(find.text('Submit decision'), findsNothing);
      expect(
        api.calls.where((call) => call.path.contains('/decisions?')),
        hasLength(2),
      );
    },
  );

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

  testWidgets('Manager queue clears denied rows and reloads current results', (
    tester,
  ) async {
    final api =
        MaterialRequestFakeApi(
            roles: const ['MANAGER'],
            seed: [requestJson(status: 'PENDING_APPROVAL')],
          )
          ..nextReadFailure = const ResourceFailure(
            status: 503,
            code: 'MATERIAL_REQUEST_UNAVAILABLE',
          );
    await start(tester, api, '/projects/$projectId/material-requests');
    expect(find.textContaining('temporarily unavailable'), findsOneWidget);
    expect(find.text('Request by Synthetic Engineer'), findsNothing);
    await tapText(tester, 'Reload latest data');
    expect(find.text('Request by Synthetic Engineer'), findsOneWidget);

    api.nextReadFailure = const ResourceFailure(
      status: 404,
      code: 'RESOURCE_NOT_FOUND',
    );
    await tapText(tester, 'Refresh pending requests');
    expect(find.textContaining('outside your access'), findsOneWidget);
    expect(find.text('Request by Synthetic Engineer'), findsNothing);
    api.requests.single['status'] = 'APPROVED';
    await tapText(tester, 'Reload latest data');
    expect(find.text('No requests pending approval.'), findsOneWidget);
    expect(find.text('Approve'), findsNothing);
    expect(find.text('Reject'), findsNothing);
    expect(find.text('Request modification'), findsNothing);
    expect(api.calls.every((call) => call.method == 'GET'), isTrue);
    expect(
      api.calls.any((call) => Uri.parse(call.path).path.endsWith('/decisions')),
      isFalse,
    );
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

  // F54-02: the contract allows any past or future required date; the picker
  // must not impose product bounds and must keep date-only semantics.
  Future<void> enterPickerDate(WidgetTester tester, String typed) async {
    await tester.tap(find.byTooltip('Switch to input'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField).last, typed);
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();
  }

  String two(int value) => value.toString().padLeft(2, '0');

  final today = DateTime.now();
  final todayWire =
      '${today.year.toString().padLeft(4, '0')}-${two(today.month)}-${two(today.day)}';
  for (final (label, typed, wire) in [
    ('historical', '03/15/1999', '1999-03-15'),
    ('current', null, todayWire),
    ('future', '07/04/2090', '2090-07-04'),
    ('earliest representable', '01/01/0001', '0001-01-01'),
    ('latest representable', '12/31/9999', '9999-12-31'),
  ]) {
    testWidgets('a $label required date can be chosen for a new draft', (
      tester,
    ) async {
      final api = MaterialRequestFakeApi();
      await start(tester, api, '/projects/$projectId/material-requests');
      await tapText(tester, 'New Material Request');
      await tapTooltip(tester, 'Choose required date');
      if (typed == null) {
        await tester.tap(find.text('OK')); // the initial date is today
        await tester.pumpAndSettle();
      } else {
        await enterPickerDate(tester, typed);
      }
      expect(tester.takeException(), isNull);
      await tapText(tester, 'Create draft');
      final create = api.calls.firstWhere(
        (call) =>
            call.method == 'POST' && call.path.endsWith('/material-requests'),
      );
      expect(create.body, {'requiredDate': wire});
    });
  }

  testWidgets(
    'a stored date outside any arbitrary window opens the picker and can be changed',
    (tester) async {
      final api = MaterialRequestFakeApi(
        seed: [
          {...requestJson(), 'requiredDate': '2001-02-03'},
        ],
      );
      await start(tester, api, '/material-requests/$requestId');
      expect(find.text('Feb 3, 2001'), findsOneWidget); // date-only, year shown
      await tapTooltip(tester, 'Change required date');
      expect(tester.takeException(), isNull);
      expect(find.text('Select date'), findsOneWidget);
      await enterPickerDate(tester, '12/31/2099');
      final patch = api.calls.lastWhere((call) => call.method == 'PATCH');
      expect(patch.body, {'requiredDate': '2099-12-31'});
      expect(patch.ifMatch, isNotNull);
      expect(find.text('Dec 31, 2099'), findsOneWidget);
    },
  );

  test(
    'stored required dates parse as calendar dates without time-zone shift',
    () {
      for (final value in [
        '0001-01-01',
        '1999-03-15',
        '2026-11-19',
        '9999-12-31',
      ]) {
        final parsed = parseRequiredDate(value);
        expect(parsed.isUtc, isFalse);
        expect(formatRequiredDate(parsed), value);
        expect(parsed.hour + parsed.minute + parsed.second, 0);
      }
      expect(
        initialRequiredDate(null, now: DateTime(2026, 11, 19, 23, 59)),
        DateTime(2026, 11, 19),
      );
      expect(firstRequiredDate, DateTime(1));
      expect(lastRequiredDate, DateTime(9999, 12, 31));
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
