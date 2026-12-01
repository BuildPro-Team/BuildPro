import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_api.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:buildpro_mobile/features/project_management/data/project_api.dart';
import 'package:buildpro_mobile/features/project_management/data/project_models.dart';
import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';
import 'package:integration_test/integration_test.dart';

import '../test/material_requests/material_request_add_support.dart';

// Issue #34 on a real Android device against the disposable HTTPS API.
// TLS: the auth-owned client trusts only the disposable CI CA (no system roots,
// no bad-certificate callback); the certificate SAN covers 10.0.2.2.
// Bearer: issued to and held by AuthController / DeviceCredentialStore only;
// the Material Request feature calls through AuthController.request.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets(
    'Android Material Requests: real HTTPS draft, items, stale revision, submit and scope',
    (tester) async {
      const base = String.fromEnvironment('BUILDPRO_E2E_API');
      const ca = String.fromEnvironment('BUILDPRO_E2E_CA_BASE64');
      const accounts = <String, _Account>{
        'manager': _Account(
          String.fromEnvironment('BUILDPRO_E2E_CATALOG_MANAGER_EMAIL'),
          String.fromEnvironment('BUILDPRO_E2E_CATALOG_MANAGER_PASSWORD'),
        ),
        'siteEngineer': _Account(
          String.fromEnvironment('BUILDPRO_E2E_CATALOG_SITEENGINEER_EMAIL'),
          String.fromEnvironment('BUILDPRO_E2E_CATALOG_SITEENGINEER_PASSWORD'),
        ),
        'procurementOfficer': _Account(
          String.fromEnvironment(
            'BUILDPRO_E2E_CATALOG_PROCUREMENTOFFICER_EMAIL',
          ),
          String.fromEnvironment(
            'BUILDPRO_E2E_CATALOG_PROCUREMENTOFFICER_PASSWORD',
          ),
        ),
        'supplier': _Account(
          String.fromEnvironment('BUILDPRO_E2E_CATALOG_SUPPLIER_EMAIL'),
          String.fromEnvironment('BUILDPRO_E2E_CATALOG_SUPPLIER_PASSWORD'),
        ),
      };
      // Fail clearly when the isolated fixture is missing; never skip.
      expect(
        const String.fromEnvironment('BUILDPRO_E2E_DISPOSABLE'),
        'buildpro_test_clients18',
      );
      expect(Uri.parse(base).scheme, 'https');
      expect(Uri.parse(base).host, '10.0.2.2');
      expect(ca, isNotEmpty);
      expect(
        accounts.values.every((a) => a.email.endsWith('@buildpro.test')),
        isTrue,
      );
      expect(accounts.values.every((a) => a.password.length >= 32), isTrue);

      MaterialRequestAddTrace? activeAdd;
      MobileAuthApi authApi() => MobileAuthApi(
        baseUrl: base,
        client: MaterialRequestAddClient(
          IOClient(
            HttpClient(
              context: SecurityContext(withTrustedRoots: false)
                ..setTrustedCertificatesBytes(base64Decode(ca)),
            ),
          ),
          () => activeAdd,
        ),
      );
      final controllers = <AuthController>[];
      final stores = <DeviceCredentialStore>[];
      var phase = 'startup';

      Future<void> settle() => tester.pumpAndSettle(
        const Duration(milliseconds: 100),
        EnginePhase.sendSemanticsUpdate,
        const Duration(seconds: 30),
      );

      Future<void> waitFor(bool Function() done) async {
        for (var i = 0; i < 600; i++) {
          await tester.pump(const Duration(milliseconds: 100));
          if (done()) return;
        }
        throw TestFailure(
          'Native Material Request phase deadline exceeded during $phase. Sensitive diagnostics suppressed.',
        );
      }

      Future<void> waitForText(String text) =>
          waitFor(() => find.textContaining(text).evaluate().isNotEmpty);

      Future<void> tapTarget(Finder target) async {
        await tester.ensureVisible(target);
        await settle();
        expect(target.hitTestable(), findsOneWidget);
        await tester.tap(target);
        await settle();
      }

      Future<void> tapButton(String label) {
        final target = find
            .ancestor(
              of: find.text(label),
              matching: find.byWidgetPredicate(
                (widget) => widget is ButtonStyleButton,
              ),
            )
            .last;
        return tapTarget(target);
      }

      Future<void> tapTooltip(String tooltip) async {
        final target = find.byTooltip(tooltip).first;
        await tester.ensureVisible(target);
        await settle();
        await tester.tap(target);
        await settle();
      }

      Future<void> enter(String label, String value) async {
        final field = find.widgetWithText(TextField, label);
        await tester.ensureVisible(field);
        await tester.enterText(field, value);
        await tester.pump();
      }

      Future<({AuthController auth, DeviceCredentialStore store})> session(
        String role, {
        bool throughUi = false,
      }) async {
        phase = '$role session';
        debugPrint('E2E Material Requests: $phase');
        final storage = FlutterSecureStorage(
          aOptions: AndroidOptions(
            resetOnError: false,
            storageNamespace:
                'buildpro_mr_${role}_${DateTime.now().microsecondsSinceEpoch}',
          ),
        );
        final store = DeviceCredentialStore(storage: storage, apiBaseUrl: base);
        final auth = AuthController(authApi(), store);
        stores.add(store);
        controllers.add(auth);
        await tester.pumpWidget(const SizedBox.shrink());
        await tester.pump();
        await tester.pumpWidget(BuildProApp(authController: auth));
        await waitFor(() => auth.status != AuthStatus.checking);
        await settle();
        final account = accounts[role]!;
        if (throughUi) {
          await tester.enterText(
            find.widgetWithText(TextFormField, 'Email address'),
            account.email,
          );
          await tester.enterText(
            find.widgetWithText(TextFormField, 'Password'),
            account.password,
          );
          await tester.tap(find.text('Sign in'));
          await waitFor(() => !auth.pending);
        } else {
          expect(await auth.login(account.email, account.password), isTrue);
        }
        await settle();
        expect(auth.status, AuthStatus.authenticated);
        return (auth: auth, store: store);
      }

      Future<void> logout(
        ({AuthController auth, DeviceCredentialStore store}) owner,
      ) async {
        await owner.auth.logout();
        await settle();
        expect(owner.auth.status, AuthStatus.anonymous);
        expect(await owner.store.read(), isNull);
      }

      Future<void> expectFailure(
        Future<Object?> Function() action,
        int status, [
        String? code,
      ]) async {
        try {
          await action();
          fail('The real Backend unexpectedly accepted a denied request.');
        } on MaterialRequestFailure catch (failure) {
          expect(failure.status, status);
          if (code != null) expect(failure.code, code);
        }
      }

      try {
        // Setup through the real Project API as the Manager: two Projects, the
        // Site Engineer is a member of only one of them.
        final stamp = DateTime.now().millisecondsSinceEpoch;
        final manager = await session('manager');
        final projects = ProjectApi(manager.auth.request);
        final member = (await projects.create(
          'MR Android member $stamp',
          RequestCancellation(),
        )).project;
        final other = (await projects.create(
          'MR Android other $stamp',
          RequestCancellation(),
        )).project;
        final eligible = await projects.eligible(
          member.id,
          const ProjectQuery(search: 'Catalog Site Engineer Fixture'),
          RequestCancellation(),
        );
        await projects.add(
          member.id,
          eligible.data
              .singleWhere((u) => u.fullName == 'Catalog Site Engineer Fixture')
              .userId,
          RequestCancellation(),
        );
        await logout(manager);

        phase = 'Site Engineer opens the authorized Project';
        final engineer = await session('siteEngineer', throughUi: true);
        final requests = MaterialRequestApi(engineer.auth.request);
        await tapButton('Projects');
        await waitForText('Open Project');
        expect(find.text('MR Android member $stamp'), findsOneWidget);
        expect(find.text('MR Android other $stamp'), findsNothing);
        await tapButton('Open Project');
        await waitForText('Material Requests');
        await tapButton('Material Requests');
        await waitForText('No Material Requests found.');

        phase = 'create draft';
        debugPrint('E2E Material Requests: $phase');
        await tapButton('New Material Request');
        await tapButton('Create draft');
        await waitForText('Submit for approval');
        expect(find.text('Draft'), findsWidgets);
        final listed = await requests.list(member.id, RequestCancellation());
        expect(listed.totalItems, 1);
        final requestId = listed.data.single.id;
        expect(listed.data.single.status, 'DRAFT');

        Future<void> addItem(
          int addition,
          String search,
          String name,
          String unit,
          String quantity,
          String? specification,
        ) async {
          phase = 'add real Catalog items (item $addition)';
          debugPrint('E2E Material Requests: $phase');
          final trace = activeAdd = MaterialRequestAddTrace(requestId);
          bool? revisionChanged;
          bool? itemReadBack;
          int? readBackErrorStatus;
          Map<String, Object?>? beforeScroll;
          try {
            final before = await requests.detail(
              requestId,
              RequestCancellation(),
            );
            final material =
                (await requests.materials(search, RequestCancellation()))
                    .where(
                      (choice) => choice.name == name && choice.unit == unit,
                    )
                    .toList();
            expect(
              material.length,
              1,
              reason: 'Expected one matching Catalog material.',
            );
            final materialId = material.single.id;
            expect(
              before.request.items.any((item) => item.materialId == materialId),
              isFalse,
              reason: 'This add must introduce a new item.',
            );

            await tapButton('Add item');
            await enter('Search Materials', search);
            await tapTooltip('Search');
            final choice = find.descendant(
              of: find.widgetWithText(ListTile, name),
              matching: find.widgetWithText(TextButton, 'Choose'),
            );
            await waitFor(() => choice.evaluate().isNotEmpty);
            await tapTarget(choice);
            await enter('Quantity in $unit', quantity);
            if (specification != null) {
              await enter('Specification (optional)', specification);
            }

            await tapTarget(find.widgetWithText(FilledButton, 'Add item'));
            await waitFor(() => trace.finished);
            expect(trace.itemPosts, 1);
            expect(trace.mutations, 1);
            expect(
              trace.status,
              HttpStatus.created,
              reason: 'The item POST must succeed before scrolling.',
            );

            final VersionedMaterialRequest after;
            try {
              after = await requests.detail(requestId, RequestCancellation());
            } on MaterialRequestFailure catch (failure) {
              readBackErrorStatus = failure.status;
              throw TestFailure('Authenticated add-item read-back failed.');
            }
            revisionChanged = after.etag != before.etag;
            final matching = after.request.items
                .where((item) => item.materialId == materialId)
                .toList();
            itemReadBack =
                matching.length == 1 &&
                matching.single.materialName == name &&
                matching.single.requestedQuantity == quantity &&
                matching.single.unit == unit &&
                matching.single.specification == specification?.trim();
            expect(
              revisionChanged,
              isTrue,
              reason: 'The aggregate revision must advance.',
            );
            expect(
              itemReadBack,
              isTrue,
              reason: 'The exact new item must be persisted.',
            );
            expect(after.request.items.length, before.request.items.length + 1);
            final afterItemIds = after.request.items
                .map((item) => item.id)
                .toSet();
            expect(
              before.request.items.every(
                (item) => afterItemIds.contains(item.id),
              ),
              isTrue,
              reason: 'Existing items must remain in the aggregate.',
            );

            await tester.pump();
            beforeScroll = materialRequestAddUiDiagnostics(tester);
            await revealMaterialRequestAddedNotice(
              tester,
              matching.single,
              waitFor: waitFor,
            );
            expect(
              trace.mutations,
              1,
              reason: 'Synchronization must not repeat the mutation.',
            );
          } finally {
            activeAdd = null;
            debugPrint(
              'E2E Material Requests add diagnostic: ${jsonEncode({'addition': addition, ...trace.diagnostics, 'revisionChanged': revisionChanged, 'itemReadBack': itemReadBack, 'readBackErrorStatus': readBackErrorStatus, 'beforeScroll': beforeScroll, 'finalUi': materialRequestAddUiDiagnostics(tester)})}',
            );
          }
        }

        await addItem(
          1,
          'Search Target',
          'Search Target Aggregate',
          'kg',
          '12.500',
          '  Grade A  ',
        );
        await addItem(
          2,
          'Fixture Material 03',
          'Catalog Fixture Material 03',
          'ton',
          '3',
          null,
        );

        phase = 'edit and remove items';
        debugPrint('E2E Material Requests: $phase');
        await tapTooltip('Edit Search Target Aggregate');
        await enter('Quantity in kg', '13.25');
        await tapButton('Save item');
        await waitForText('Item saved.');
        await tapTooltip('Remove Catalog Fixture Material 03');
        await tapButton('Remove item');
        await waitForText('Item removed.');
        var detail = await requests.detail(requestId, RequestCancellation());
        expect(
          detail.request.items.map(
            (i) => [
              i.materialName,
              i.requestedQuantity,
              i.unit,
              i.specification,
            ],
          ),
          [
            ['Search Target Aggregate', '13.25', 'kg', 'Grade A'],
          ],
        );
        expect(
          RegExp(r'^"mr-v1\.[A-Za-z0-9_-]{43}"$').hasMatch(detail.etag),
          isTrue,
        );

        phase = 'stale revision keeps input and retries deliberately';
        debugPrint('E2E Material Requests: $phase');
        await tapTooltip('Edit Search Target Aggregate');
        await enter('Quantity in kg', '20');
        final concurrent = await requests.updateRequiredDate(
          requestId,
          '2027-04-01',
          detail.etag,
          RequestCancellation(),
        );
        await tapButton('Save item');
        await waitForText('Your unsaved input is kept');
        expect(find.widgetWithText(TextField, '20'), findsOneWidget);
        await tapButton('Save item');
        await waitForText('Item saved.');
        await expectFailure(
          () => requests.updateRequiredDate(
            requestId,
            null,
            detail.etag,
            RequestCancellation(),
          ),
          412,
          'MATERIAL_REQUEST_VERSION_CONFLICT',
        );
        detail = await requests.detail(requestId, RequestCancellation());
        expect(detail.etag, isNot(concurrent.etag));
        expect(detail.request.requiredDate, '2027-04-01');
        expect(detail.request.items.single.requestedQuantity, '20');

        phase = 'submit';
        debugPrint('E2E Material Requests: $phase');
        await tapButton('Submit for approval');
        await tapButton('Submit request');
        await waitForText('Pending approval');
        expect(find.text('Submit for approval'), findsNothing);
        expect(find.byTooltip('Edit Search Target Aggregate'), findsNothing);
        detail = await requests.detail(requestId, RequestCancellation());
        expect(detail.request.status, 'PENDING_APPROVAL');
        await expectFailure(
          () => requests.submit(requestId, detail.etag, RequestCancellation()),
          409,
          'MATERIAL_REQUEST_INVALID_TRANSITION',
        );

        phase = 'Project scope';
        debugPrint('E2E Material Requests: $phase');
        await expectFailure(
          () => requests.list(other.id, RequestCancellation()),
          404,
        );
        await expectFailure(
          () => requests.create(other.id, null, RequestCancellation()),
          404,
        );
        unawaited(
          Navigator.of(tester.element(find.text('Pending approval').first))
              .pushNamed('/projects/${other.id}/material-requests'),
        );
        await waitForText('unavailable or outside your access');
        expect(find.text('New Material Request'), findsNothing);

        phase = 'revoked bearer replay';
        final issued = await engineer.store.read();
        expect(issued, isNotNull);
        await logout(engineer);
        final replay = authApi();
        try {
          await expectLater(
            replay.resource(
              issued!,
              '/api/v1/material-requests/$requestId',
              cancellation: RequestCancellation(),
            ),
            throwsA(
              isA<ResourceFailure>().having((e) => e.status, 'status', 401),
            ),
          );
        } finally {
          replay.close();
        }

        phase = 'role scope';
        debugPrint('E2E Material Requests: $phase');
        final procurement = await session('procurementOfficer');
        await expectFailure(
          () =>
              MaterialRequestApi(procurement.auth.request)
                  .detail(requestId, RequestCancellation()),
          404,
        );
        await logout(procurement);
        final reader = await session('manager');
        final managerApi = MaterialRequestApi(reader.auth.request);
        expect(
          (await managerApi.detail(
            requestId,
            RequestCancellation(),
          )).request.status,
          'PENDING_APPROVAL',
        );
        await expectFailure(
          () => managerApi.create(member.id, null, RequestCancellation()),
          403,
          'ACCESS_DENIED',
        );
        await logout(reader);
        final supplier = await session('supplier');
        await expectFailure(
          () =>
              MaterialRequestApi(supplier.auth.request)
                  .detail(requestId, RequestCancellation()),
          403,
        );
        await logout(supplier);
      } finally {
        await tester.pumpWidget(const SizedBox());
        for (final controller in controllers) {
          controller.dispose();
        }
        for (final store in stores) {
          try {
            await store.delete();
          } catch (_) {}
        }
      }
    },
    timeout: const Timeout(Duration(minutes: 12)),
  );
}

final class _Account {
  const _Account(this.email, this.password);
  final String email;
  final String password;
}
