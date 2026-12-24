import 'dart:async';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/core/l10n/app_language.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_api.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import 'material_request_mutation_support.dart';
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
  String path, {
  LanguageStore? languageStore,
}) async {
  final auth = AuthController(api, FakeStore()..value = fixtureSecret);
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(
      authController: auth,
      initialRoute: path,
      languageStore: languageStore,
    ),
  );
  await tester.pumpAndSettle();
}

Iterable<String?> writeTags(MaterialRequestFakeApi api) => api.calls
    .where(
      (call) => call.method != 'GET' && !call.path.startsWith('/projects/'),
    )
    .map((call) => call.ifMatch);

void main() {
  const completedNotice =
      'This Project is completed. Material Requests are read-only.';

  MaterialRequestFakeApi apiWithDraft() => MaterialRequestFakeApi(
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

  void expectReadOnlyDraft() {
    expect(find.text(completedNotice), findsOneWidget);
    expect(find.text('Synthetic cement'), findsOneWidget);
    expect(find.text('5 bag'), findsOneWidget);
    expect(find.byTooltip('Change required date'), findsNothing);
    expect(find.byTooltip('Change linked Task'), findsNothing);
    expect(find.byTooltip('Edit Synthetic cement'), findsNothing);
    expect(find.byTooltip('Remove Synthetic cement'), findsNothing);
    expect(find.text('Add item'), findsNothing);
    expect(find.text('Save item'), findsNothing);
    expect(find.text('Submit for approval'), findsNothing);
  }

  testWidgets('BP-04 Project completed before opening Material Requests', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(390, 1000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final api = apiWithDraft();
    api.projects.single['status'] = 'COMPLETED';

    await start(tester, api, '/projects/$projectId/material-requests');
    expect(find.text(completedNotice), findsOneWidget);
    expect(find.text('New Material Request'), findsNothing);
    expect(find.text('Create draft'), findsNothing);
    await tester.tap(find.text('Request by Synthetic Engineer'));
    await tester.pumpAndSettle();

    expectReadOnlyDraft();
    expect(api.calls.where((call) => call.method != 'GET'), isEmpty);
  });

  testWidgets('BP-04 Project completes while a draft item is being edited', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(390, 1000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final api = apiWithDraft();
    final draftRevision = api.requests.single['etag'];

    await start(tester, api, '/projects/$projectId/material-requests');
    expect(find.text('New Material Request'), findsOneWidget);
    await tester.tap(find.text('Request by Synthetic Engineer'));
    await tester.pumpAndSettle();
    expect(
      tester
          .widget<FilledButton>(
            find.widgetWithText(FilledButton, 'Submit for approval'),
          )
          .onPressed,
      isNotNull,
    );
    await tapTooltip(tester, 'Edit Synthetic cement');
    await tester.enterText(
      find.widgetWithText(TextField, 'Quantity in bag'),
      '42.125',
    );

    api.projects.single['status'] = 'COMPLETED';
    await tapText(tester, 'Save item');

    expect(find.text(completedNotice), findsOneWidget);
    final quantity = tester.widget<TextField>(
      find.widgetWithText(TextField, 'Quantity in bag'),
    );
    expect(quantity.controller!.text, '42.125');
    expect(quantity.enabled, isFalse);
    expect(
      tester
          .widget<FilledButton>(find.widgetWithText(FilledButton, 'Save item'))
          .onPressed,
      isNull,
    );
    expect(find.text('Submit for approval'), findsNothing);
    expect(api.calls.last.path, '/projects/$projectId');
    expect(api.calls.where((call) => call.method != 'GET'), isEmpty);
    expect(api.requests.single['etag'], draftRevision);

    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.text(completedNotice), findsOneWidget);
    expect(find.text('New Material Request'), findsNothing);
  });

  testWidgets('BP-04 handles completion between active preflight and create', (
    tester,
  ) async {
    final api = MaterialRequestFakeApi();
    const project = '/projects/$projectId';
    const list = '$project/material-requests';
    await start(tester, api, list, languageStore: _ArabicLanguage());
    await tapText(tester, 'طلب مواد جديد');
    api.nextRequestFailure = const ResourceFailure(
      status: 409,
      code: 'MATERIAL_REQUEST_INVALID_TRANSITION',
    );
    api.beforeFailure = () {
      expect(api.projects.single['status'], 'ACTIVE');
      expect(api.calls[api.calls.length - 2].path, project);
      api.projects.single['status'] = 'COMPLETED';
    };
    final first = api.calls.length;
    await tapText(tester, 'إنشاء مسودة');
    expect(api.calls.skip(first).map((call) => (call.method, call.path)), [
      ('GET', project),
      ('POST', list),
      ('GET', project),
    ]);
    expect(
      find.text('اكتمل هذا المشروع. طلبات المواد للقراءة فقط.'),
      findsOneWidget,
    );
    expect(
      tester
          .widget<FilledButton>(
            find.widgetWithText(FilledButton, 'إنشاء مسودة'),
          )
          .onPressed,
      isNull,
    );
    expect(find.widgetWithText(FilledButton, 'طلب مواد جديد'), findsNothing);
    expect(api.requests, isEmpty);
  });

  testWidgets(
    'BP-04 unavailable Project status preserves draft and waits for an explicit save',
    (tester) async {
      tester.view.physicalSize = const Size(390, 1000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = apiWithDraft();
      final tag = api.requests.single['etag'];
      await start(tester, api, '/material-requests/$requestId');
      await tapTooltip(tester, 'Edit Synthetic cement');
      final quantity = find.widgetWithText(TextField, 'Quantity in bag');
      await tester.enterText(quantity, '42.125');
      api.nextFailure = const ResourceFailure(
        status: 503,
        code: 'PROJECT_UNAVAILABLE',
      );
      await tapText(tester, 'Save item');
      expect(
        find.text('Project status could not be checked. Reload and try again.'),
        findsOneWidget,
      );
      expect(tester.widget<TextField>(quantity).controller!.text, '42.125');
      expect(tester.widget<TextField>(quantity).enabled, isFalse);
      expect(writeTags(api), isEmpty);

      await tapText(tester, 'Reload latest data');
      expect(tester.widget<TextField>(quantity).enabled, isTrue);
      expect(writeTags(api), isEmpty);
      await tapText(tester, 'Save item');
      expect(writeTags(api), [tag]);
      expect(find.text('42.125 bag'), findsOneWidget);
    },
  );

  testWidgets(
    'BP-04 mixed-role Manager keeps a review comment when the Project completes',
    (tester) async {
      tester.view.physicalSize = const Size(390, 1000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = MaterialRequestFakeApi(
        roles: ['MANAGER', 'SITE_ENGINEER'],
        seed: [
          requestJson(
            status: 'PENDING_APPROVAL',
            owner: '019a2f32-1234-7000-8000-000000000077',
          ),
        ],
      );
      await start(tester, api, '/material-requests/$requestId');
      final comment = find.widgetWithText(TextField, 'Comment (optional)');
      await tester.ensureVisible(comment);
      await tester.enterText(comment, 'Checked the quantities');
      expect(
        tester.widget<TextField>(comment).controller!.text,
        'Checked the quantities',
      );
      api.projects.single['status'] = 'COMPLETED';
      await tapText(tester, 'Submit decision');
      expect(
        tester.widget<TextField>(comment).controller!.text,
        'Checked the quantities',
      );
      expect(tester.widget<TextField>(comment).enabled, isFalse);
      expect(
        tester
            .widget<FilledButton>(
              find.widgetWithText(FilledButton, 'Submit decision'),
            )
            .onPressed,
        isNull,
      );
      expect(writeTags(api), isEmpty);
    },
  );

  testWidgets(
    'Arabic draft editing preserves a mixed-script item and its tag',
    (tester) async {
      final api = apiWithDraft();
      const name = 'أسمنت Cement A-42';
      (api.requests.single['items'] as List).single['materialName'] = name;
      final initialTag = api.requests.single['etag'];
      await start(
        tester,
        api,
        '/material-requests/$requestId',
        languageStore: _ArabicLanguage(),
      );
      expect(find.text(name), findsOneWidget);
      expect(
        Directionality.of(tester.element(find.text(name))),
        TextDirection.rtl,
      );
      await tapTooltip(tester, 'تعديل $name');
      final quantity = find.widgetWithText(TextField, 'الكمية بوحدة bag');
      expect(
        tester
            .widget<EditableText>(
              find.descendant(
                of: quantity,
                matching: find.byType(EditableText),
              ),
            )
            .focusNode
            .hasFocus,
        isTrue,
      );
      await tester.enterText(quantity, '12.125');
      final button = find.widgetWithText(FilledButton, 'حفظ البند');
      await tester.ensureVisible(button);
      expect(tester.getSize(button).height, greaterThanOrEqualTo(48));
      await tapText(tester, 'حفظ البند');
      expect(writeTags(api), [initialTag]);
      expect(find.text('12.125 bag'), findsOneWidget);
      await tester.scrollUntilVisible(
        find.bySemanticsLabel('دورة حياة الطلب، مسودة'),
        150,
      );
      expect(find.bySemanticsLabel('دورة حياة الطلب، مسودة'), findsOneWidget);
      expect(find.bySemanticsLabel('Request lifecycle: Draft'), findsNothing);
    },
  );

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

  testWidgets(
    'compact draft mutations synchronize on persisted state and fresh UI',
    (tester) async {
      tester.view.physicalSize = const Size(390, 740);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      addTearDown(tester.view.resetViewInsets);

      final api = _CompactMaterialRequestApi();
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
      Future<VersionedMaterialRequest> detail() =>
          requests.detail(requestId, RequestCancellation());
      var previous = await detail();
      final writes = api.calls.where((call) => call.method != 'GET');
      final expectedItems = <(String, String, String, String?)>[];
      const requestPath = '/material-requests/$requestId';

      Future<void> settle() async {
        await tester.pumpAndSettle();
      }

      Future<void> waitFor(bool Function() ready) async {
        await settle();
        expect(ready(), isTrue);
      }

      Future<void> tapDetail(Finder matching) async {
        final target = inMaterialRequestDetail(matching);
        await revealMaterialRequestTarget(tester, target, settle: settle);
        await tester.tap(target);
        await settle();
      }

      Future<void> showKeyboard() async {
        tester.view.viewInsets = const FakeViewPadding(bottom: 300);
        await settle();
      }

      Future<void> dismissKeyboard() async {
        tester.view.resetViewInsets();
        await settle();
      }

      Future<void> checkOffscreenNotice(String message) async {
        // Recreate an offset left by a form submission on a short viewport.
        // The fake keyboard does not drive Android's automatic viewport movement.
        final detailScroll = inMaterialRequestDetail(find.byType(Scrollable))
            .first;
        await tester.drag(detailScroll, const Offset(0, -600));
        await settle();
        expect(materialRequestNotice(message).hitTestable(), findsNothing);
      }

      void checkItems(VersionedMaterialRequest version) {
        expect(
          version.request.items.map(
            (row) => (
              row.materialName,
              row.requestedQuantity,
              row.unit,
              row.specification,
            ),
          ),
          unorderedEquals(expectedItems),
        );
      }

      void checkDispatch(int count, String method, String path, String tag) {
        expect(writes, hasLength(count + 1));
        expect(writes.last.method, method);
        expect(writes.last.path, path);
        expect(writes.last.ifMatch, tag);
      }

      Future<VersionedMaterialRequest> checkWrite(
        int count,
        String method,
        String path,
      ) async {
        checkDispatch(count, method, path, previous.etag);
        final after = await detail();
        expect(after.etag, isNot(previous.etag));
        checkItems(after);
        return after;
      }

      Future<void> verifySuccess(
        MaterialRequestItem item,
        String message, {
        String? removedItem,
        bool readOnly = false,
      }) => revealMaterialRequestSuccess(
        tester,
        item,
        message,
        waitFor: waitFor,
        settle: settle,
        removedItem: removedItem,
        readOnly: readOnly,
      );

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
        await tapDetail(find.widgetWithText(OutlinedButton, 'Add item'));
        await tester.enterText(
          find.widgetWithText(TextField, 'Search Materials'),
          search,
        );
        await tapDetail(find.byTooltip('Search'));
        expect(find.text(name), findsOneWidget);
        await tapDetail(find.widgetWithText(TextButton, 'Choose'));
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
        if (writes.isNotEmpty) {
          expect(materialRequestNotice('Item added.'), findsOneWidget);
        }
        expect(materialRequestSuccessNotice('Item added.'), findsNothing);
        await showKeyboard();

        final count = writes.length;
        await tapDetail(find.widgetWithText(FilledButton, 'Add item'));
        expectedItems.add((name, quantity, unit, specification));
        final after = await checkWrite(count, 'POST', '$requestPath/items');
        final item = after.request.items.singleWhere(
          (item) => item.materialId == materialId,
        );
        if (count == 1) await checkOffscreenNotice('Item added.');
        await verifySuccess(item, 'Item added.');
        await dismissKeyboard();
        expect(find.widgetWithText(FilledButton, 'Add item'), findsNothing);
        expect(find.text('Choose another Material'), findsNothing);
        expect(writes, hasLength(count + 1));
        previous = after;
      }

      final firstItem = previous.request.items.singleWhere(
        (item) => item.materialId == cementId,
      );
      final secondItem = previous.request.items.singleWhere(
        (item) => item.materialId == rebarId,
      );
      final firstItemPath = '/material-request-items/${firstItem.id}';
      final secondItemPath = '/material-request-items/${secondItem.id}';

      Future<void> openEditor(String quantity) async {
        await tapDetail(find.byTooltip('Edit ${firstItem.materialName}'));
        expect(materialRequestNotice('Item saved.'), findsNothing);
        await tester.enterText(
          find.widgetWithText(TextField, 'Quantity in kg'),
          quantity,
        );
        await showKeyboard();
      }

      Future<void> confirm(String title, String label, int count) async {
        final dialog = find.widgetWithText(AlertDialog, title);
        expect(dialog.hitTestable(), findsOneWidget);
        expect(writes, hasLength(count));
        final confirm = find.descendant(
          of: dialog,
          matching: find.widgetWithText(FilledButton, label),
        );
        expect(confirm.hitTestable(), findsOneWidget);
        await tester.tap(confirm);
        await settle();
      }

      await openEditor('13.25');
      var count = writes.length;
      await tapDetail(find.widgetWithText(FilledButton, 'Save item'));
      expectedItems[0] = (firstItem.materialName, '13.25', 'kg', 'Grade A');
      var after = await checkWrite(count, 'PATCH', firstItemPath);
      expect(
        after.request.items.map((item) => item.id),
        unorderedEquals([firstItem.id, secondItem.id]),
      );
      // The write completed while the compact keyboard inset still constrains
      // the scrolled detail list. The old wait cannot see the new notice.
      await checkOffscreenNotice('Item saved.');
      await verifySuccess(
        after.request.items.singleWhere((item) => item.id == firstItem.id),
        'Item saved.',
      );
      await dismissKeyboard();
      expect(writes, hasLength(count + 1));
      previous = after;

      count = writes.length;
      await tapDetail(find.byTooltip('Remove ${secondItem.materialName}'));
      await confirm('Remove item?', 'Remove item', count);
      expectedItems.removeLast();
      after = await checkWrite(count, 'DELETE', secondItemPath);
      expect(after.request.items.single.id, firstItem.id);
      await verifySuccess(
        after.request.items.single,
        'Item removed.',
        removedItem: secondItem.materialName,
      );
      expect(writes, hasLength(count + 1));
      previous = after;

      await openEditor('20');
      const date = '2027-04-01';
      count = writes.length;
      final changed = await requests.updateRequiredDate(
        requestId,
        date,
        previous.etag,
        RequestCancellation(),
      );
      final concurrent = await checkWrite(count, 'PATCH', requestPath);
      expect(concurrent.etag, changed.etag);
      expect(concurrent.request.requiredDate, date);

      final refreshGate = api.holdNextRefresh();
      addTearDown(() {
        if (!refreshGate.isCompleted) refreshGate.complete();
      });
      count = writes.length;
      await tapDetail(find.widgetWithText(FilledButton, 'Save item'));
      checkDispatch(count, 'PATCH', firstItemPath, previous.etag);
      expect(api.refreshStarted, isTrue);
      expect(api.lastConflict, (412, 'MATERIAL_REQUEST_VERSION_CONFLICT'));
      await revealMaterialRequestTarget(
        tester,
        materialRequestNotice('Your unsaved input is kept'),
        settle: settle,
      );
      final dateTile = inMaterialRequestDetail(
        find.widgetWithText(ListTile, 'Required date'),
      );
      await revealMaterialRequestTarget(tester, dateTile, settle: settle);
      expect(
        find.descendant(of: dateTile, matching: find.text('Not set')),
        findsOneWidget,
      );
      expect(api.calls.last.path, '/projects/$projectId');
      for (final label in ['Save item', 'Submit for approval']) {
        final action = find.widgetWithText(FilledButton, label);
        await revealMaterialRequestTarget(
          tester,
          inMaterialRequestDetail(action),
          settle: settle,
        );
        expect(tester.widget<FilledButton>(action).onPressed, isNull);
        await tester.tap(action);
        await settle();
      }
      expect(writes, hasLength(count + 1));
      after = await detail();
      expect(after.etag, concurrent.etag);
      expect(after.request.requiredDate, date);
      checkItems(after);
      expect(writes, hasLength(count + 1));

      refreshGate.complete();
      await revealMaterialRequestConflict(
        tester,
        date,
        '20',
        waitFor: waitFor,
        settle: settle,
      );
      expect(materialRequestNotice('Item saved.'), findsNothing);
      expect(writes, hasLength(count + 1));
      previous = concurrent;

      count = writes.length;
      await tapDetail(find.widgetWithText(FilledButton, 'Save item'));
      expectedItems[0] = (firstItem.materialName, '20', 'kg', 'Grade A');
      after = await checkWrite(count, 'PATCH', firstItemPath);
      expect(after.request.items.single.id, firstItem.id);
      expect(after.request.requiredDate, date);
      await dismissKeyboard();
      await verifySuccess(after.request.items.single, 'Item saved.');
      expect(writes, hasLength(count + 1));
      previous = after;

      count = writes.length;
      await tapDetail(find.widgetWithText(FilledButton, 'Submit for approval'));
      await confirm('Submit for approval?', 'Submit request', count);
      after = await checkWrite(count, 'POST', '$requestPath/submit');
      expect(after.request.status, 'PENDING_APPROVAL');
      expect(after.request.requiredDate, date);
      expect(after.request.items.single.id, firstItem.id);
      await verifySuccess(
        after.request.items.single,
        'Submitted for approval. The request is now read-only.',
        readOnly: true,
      );
      expect(writes, hasLength(count + 1));

      for (final (method, path, action) in [
        (
          'POST',
          '$requestPath/submit',
          () => requests.submit(requestId, after.etag, RequestCancellation()),
        ),
        (
          'PATCH',
          firstItemPath,
          () => requests.changeItem(
            requestId,
            firstItem.id,
            {'requestedQuantity': '21'},
            after.etag,
            RequestCancellation(),
          ),
        ),
      ]) {
        count = writes.length;
        await expectLater(
          action(),
          throwsA(
            isA<MaterialRequestFailure>()
                .having((failure) => failure.status, 'status', 409)
                .having(
                  (failure) => failure.code,
                  'code',
                  'MATERIAL_REQUEST_INVALID_TRANSITION',
                ),
          ),
        );
        checkDispatch(count, method, path, after.etag);
        final unchanged = await detail();
        expect(unchanged.etag, after.etag);
        expect(unchanged.request.status, 'PENDING_APPROVAL');
        expect(unchanged.request.requiredDate, date);
        checkItems(unchanged);
      }
      expect(tester.takeException(), isNull);
    },
  );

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

class _ArabicLanguage implements LanguageStore {
  @override
  Future<String?> read() async => 'ar';

  @override
  Future<void> write(String code) async {}
}

class _CompactMaterialRequestApi extends MaterialRequestFakeApi {
  _CompactMaterialRequestApi() : super(seed: [requestJson()]);

  Completer<void>? _refreshGate;
  bool refreshStarted = false;
  (int?, String)? lastConflict;

  Completer<void> holdNextRefresh() => _refreshGate = Completer<void>();

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    if (method == 'GET' &&
        path == '/material-requests/$requestId' &&
        _refreshGate != null) {
      final gate = _refreshGate!;
      _refreshGate = null;
      refreshStarted = true;
      await gate.future;
    }
    try {
      return await super.resource(
        secret,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
    } on ResourceFailure catch (failure) {
      if (failure.status == 412) lastConflict = (failure.status, failure.code);
      rethrow;
    }
  }
}
