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
import 'package:flutter/foundation.dart' show mapEquals;
import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';
import 'package:integration_test/integration_test.dart';

import '../test/material_requests/material_request_mutation_support.dart';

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

      MaterialRequestMutationTrace? activeMutation;
      MobileAuthApi authApi() => MaterialRequestTracingAuthApi(
        baseUrl: base,
        client: IOClient(
          HttpClient(
            context: SecurityContext(withTrustedRoots: false)
              ..setTrustedCertificatesBytes(base64Decode(ca)),
          ),
        ),
        active: () => activeMutation,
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

      Finder button(String label) => find.ancestor(
        of: find.text(label),
        matching: find.byWidgetPredicate(
          (widget) => widget is ButtonStyleButton,
        ),
      );

      Future<void> tapButton(String label) => tapTarget(button(label).last);

      Future<void> tapDetail(Finder matching) async {
        final target = inMaterialRequestDetail(matching);
        await revealMaterialRequestTarget(tester, target, settle: settle);
        await tester.tap(target);
        await settle();
      }

      Future<void> enter(String label, String value) async {
        final field = inMaterialRequestDetail(
          find.widgetWithText(TextField, label),
        );
        await revealMaterialRequestTarget(tester, field, settle: settle);
        await tester.enterText(field, value);
        await tester.pump();
      }

      Future<void> confirm(
        String title,
        String label,
        MaterialRequestMutationTrace trace,
      ) async {
        final dialog = find.widgetWithText(AlertDialog, title);
        expect(dialog, findsOneWidget);
        expect(
          trace.mutations,
          0,
          reason: 'Opening a confirmation must not write.',
        );
        await tapTarget(find.descendant(of: dialog, matching: button(label)));
      }

      Future<T> observeMutation<T>({
        required String method,
        required String path,
        required String? revision,
        required int status,
        String? code,
        String? notice,
        required Future<void> Function(MaterialRequestMutationTrace) action,
        required Future<T> Function(MaterialRequestMutationTrace) verify,
      }) async {
        final trace = activeMutation = MaterialRequestMutationTrace(
          method,
          path,
          revision,
        );
        Map<String, Object?>? beforeScroll;
        var verified = false;
        try {
          await action(trace);
          await waitFor(() => trace.finished || trace.transportFailed);
          expect(
            trace.intended,
            1,
            reason: 'Expected exactly one intended dispatch.',
          );
          expect(trace.mutations, 1);
          expect(trace.revisionSentAsExpected, isTrue);
          expect(trace.status, status, reason: 'Unexpected write HTTP result.');
          expect(trace.errorCode, code);
          expect(trace.finished, isTrue);
          beforeScroll = materialRequestUiDiagnostics(tester, notice);
          final result = await verify(trace);
          expect(trace.intended, 1);
          expect(
            trace.mutations,
            1,
            reason: 'Synchronization must not repeat the write.',
          );
          verified = true;
          return result;
        } finally {
          activeMutation = null;
          debugPrint(
            'E2E Material Requests mutation diagnostic: ${jsonEncode({'phase': phase, ...trace.diagnostics, 'verified': verified, 'beforeScroll': beforeScroll, 'finalUi': materialRequestUiDiagnostics(tester, notice)})}',
          );
        }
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
          await tapButton('Sign in');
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
        expect(await owner.store.read() == null, isTrue);
        expect(find.text('Sign in to BuildPro').hitTestable(), findsOneWidget);
      }

      Future<void> expectFailure(
        Future<Object?> Function() action,
        int status,
        String code,
      ) async {
        try {
          await action();
          fail('The real Backend unexpectedly accepted a denied request.');
        } on MaterialRequestFailure catch (failure) {
          expect(failure.status, status);
          expect(
            failure.code == code,
            isTrue,
            reason: 'Expected safe error code $code.',
          );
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

        final engineer = await session('siteEngineer', throughUi: true);
        phase = 'Site Engineer opens the authorized Project';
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
        final draft = await observeMutation(
          method: 'POST',
          path: '/projects/${member.id}/material-requests',
          revision: null,
          status: HttpStatus.created,
          action: (_) => tapButton('Create draft'),
          verify: (trace) async {
            await waitForText('Submit for approval');
            await settle();
            expect(find.text('Draft'), findsWidgets);
            expect(find.text('Create draft'), findsNothing);
            final listed = await requests.list(
              member.id,
              RequestCancellation(),
            );
            expect(listed.totalItems, 1);
            expect(listed.data.single.status, 'DRAFT');
            final created = await requests.detail(
              listed.data.single.id,
              RequestCancellation(),
            );
            expect(trace.matchesReadBack(created), isTrue);
            expect(created.request.status, 'DRAFT');
            expect(created.request.items, isEmpty);
            return created;
          },
        );
        final requestId = draft.request.id;
        final requestPath = '/material-requests/$requestId';

        Future<VersionedMaterialRequest> readBack() async {
          try {
            return await requests.detail(requestId, RequestCancellation());
          } on MaterialRequestFailure catch (failure) {
            throw TestFailure(
              'Authenticated Material Request read-back failed (status ${failure.status}).',
            );
          }
        }

        void expectState(
          VersionedMaterialRequest actual,
          VersionedMaterialRequest baseline, {
          Map<String, MaterialRequestItemState>? items,
          String? requiredDate,
          String? status,
        }) {
          final state = materialRequestState(actual.request);
          final expected = materialRequestState(baseline.request);
          expect(
            mapEquals(
              state.remove('items') as Map<String, MaterialRequestItemState>,
              items ??
                  expected['items'] as Map<String, MaterialRequestItemState>,
            ),
            isTrue,
            reason: 'Persisted item identities and content must match.',
          );
          expected.remove('items');
          if (requiredDate != null) expected['date'] = requiredDate;
          if (status != null) expected['status'] = status;
          expect(
            mapEquals(state, expected),
            isTrue,
            reason: 'Unrelated aggregate fields must remain unchanged.',
          );
        }

        Future<void> verifyUnchanged(VersionedMaterialRequest before) async {
          final after = await readBack();
          expect(after.etag == before.etag, isTrue);
          expectState(after, before);
        }

        Future<VersionedMaterialRequest> writeAndRead({
          required String method,
          required String path,
          required VersionedMaterialRequest before,
          required String notice,
          int status = HttpStatus.ok,
          required Future<void> Function(MaterialRequestMutationTrace) action,
          required MaterialRequestItem Function(VersionedMaterialRequest)
          verifyState,
          String? removedItem,
          bool readOnly = false,
        }) => observeMutation(
          method: method,
          path: path,
          revision: before.etag,
          status: status,
          notice: notice,
          action: action,
          verify: (trace) async {
            final after = await readBack();
            final changed = after.etag != before.etag;
            final matched = trace.matchesReadBack(after);
            debugPrint(
              'E2E Material Requests read-back diagnostic: ${jsonEncode({'phase': phase, 'revisionChanged': changed, 'responseRevisionMatched': matched})}',
            );
            expect(
              changed,
              isTrue,
              reason: 'The aggregate revision must advance.',
            );
            expect(
              matched,
              isTrue,
              reason: 'Read-back must match the write revision.',
            );
            final item = verifyState(after);
            debugPrint(
              'E2E Material Requests: $phase persisted state verified',
            );
            await revealMaterialRequestSuccess(
              tester,
              item,
              notice,
              waitFor: waitFor,
              settle: settle,
              removedItem: removedItem,
              readOnly: readOnly,
            );
            return after;
          },
        );

        Map<String, MaterialRequestItemState> itemsOf(
          VersionedMaterialRequest detail,
        ) => {
          for (final item in detail.request.items)
            item.id: materialRequestItemState(item),
        };

        Future<VersionedMaterialRequest> addItem(
          int addition,
          VersionedMaterialRequest before,
          String search,
          String name,
          String unit,
          String quantity,
          String? specification,
        ) async {
          phase = 'add real Catalog item $addition';
          final material = (await requests.materials(
            search,
            RequestCancellation(),
          )).where((choice) => choice.name == name && choice.unit == unit);
          expect(
            material.length,
            1,
            reason: 'Expected one matching Catalog material.',
          );
          final materialId = material.single.id;
          expect(
            before.request.items.any((item) => item.materialId == materialId),
            isFalse,
          );

          await tapDetail(button('Add item'));
          await enter('Search Materials', search);
          await tapDetail(find.byTooltip('Search'));
          final choice = find.descendant(
            of: find.widgetWithText(ListTile, name),
            matching: find.widgetWithText(TextButton, 'Choose'),
          );
          await waitFor(() => choice.evaluate().isNotEmpty);
          await tapDetail(choice);
          await enter('Quantity in $unit', quantity);
          if (specification != null) {
            await enter('Specification (optional)', specification);
          }
          expect(materialRequestSuccessNotice('Item added.'), findsNothing);

          return writeAndRead(
            method: 'POST',
            path: '$requestPath/items',
            before: before,
            notice: 'Item added.',
            status: HttpStatus.created,
            action: (_) =>
                tapDetail(find.widgetWithText(FilledButton, 'Add item')),
            verifyState: (after) {
              final matching = after.request.items.where(
                (item) => item.materialId == materialId,
              );
              expect(
                matching.length,
                1,
                reason: 'Expected one persisted new item.',
              );
              final item = matching.single;
              final expectedItems = itemsOf(before);
              expect(expectedItems.containsKey(item.id), isFalse);
              expectedItems[item.id] = (
                item.id,
                materialId,
                name,
                quantity,
                unit,
                specification?.trim(),
              );
              expectState(after, before, items: expectedItems);
              return item;
            },
          );
        }

        final first = await addItem(
          1,
          draft,
          'Search Target',
          'Search Target Aggregate',
          'kg',
          '12.500',
          '  Grade A  ',
        );
        final both = await addItem(
          2,
          first,
          'Fixture Material 03',
          'Catalog Fixture Material 03',
          'ton',
          '3',
          null,
        );

        final firstItem = first.request.items.single;
        final secondItem = both.request.items.singleWhere(
          (item) => item.id != firstItem.id,
        );
        final firstItemPath = '/material-request-items/${firstItem.id}';

        Future<void> openItemEditor(String quantity) async {
          await tapDetail(find.byTooltip('Edit ${firstItem.materialName}'));
          expect(materialRequestNotice('Item saved.'), findsNothing);
          await enter('Quantity in kg', quantity);
        }

        Future<VersionedMaterialRequest> saveItem(
          VersionedMaterialRequest before,
          String quantity,
        ) => writeAndRead(
          method: 'PATCH',
          path: firstItemPath,
          before: before,
          notice: 'Item saved.',
          action: (_) => tapDetail(button('Save item')),
          verifyState: (after) {
            final edited = after.request.items.singleWhere(
              (item) => item.id == firstItem.id,
            );
            final expectedItems = itemsOf(before);
            expectedItems[firstItem.id] = (
              firstItem.id,
              firstItem.materialId,
              firstItem.materialName,
              quantity,
              firstItem.unit,
              firstItem.specification,
            );
            expectState(after, before, items: expectedItems);
            return edited;
          },
        );

        phase = 'edit first item';
        await openItemEditor('13.25');
        final edited = await saveItem(both, '13.25');

        phase = 'remove second item';
        final remaining = await writeAndRead(
          method: 'DELETE',
          path: '/material-request-items/${secondItem.id}',
          before: edited,
          notice: 'Item removed.',
          removedItem: secondItem.materialName,
          action: (trace) async {
            await tapDetail(
              find.byTooltip('Remove ${secondItem.materialName}'),
            );
            await confirm('Remove item?', 'Remove item', trace);
          },
          verifyState: (after) {
            expectState(
              after,
              edited,
              items: itemsOf(edited)..remove(secondItem.id),
            );
            return after.request.items.single;
          },
        );
        expect(
          RegExp(r'^"mr-v1\.[A-Za-z0-9_-]{43}"$').hasMatch(remaining.etag),
          isTrue,
        );

        phase = 'open stale editor';
        await openItemEditor('20');
        const concurrentDate = '2027-04-01';
        phase = 'intentional concurrent date change';
        final concurrent = await observeMutation(
          method: 'PATCH',
          path: requestPath,
          revision: remaining.etag,
          status: HttpStatus.ok,
          action: (_) async {
            await requests.updateRequiredDate(
              requestId,
              concurrentDate,
              remaining.etag,
              RequestCancellation(),
            );
          },
          verify: (trace) async {
            final after = await readBack();
            expect(after.etag != remaining.etag, isTrue);
            expect(trace.matchesReadBack(after), isTrue);
            expectState(after, remaining, requiredDate: concurrentDate);
            return after;
          },
        );

        phase = 'reject stale item save and keep input';
        await observeMutation(
          method: 'PATCH',
          path: firstItemPath,
          revision: remaining.etag,
          status: HttpStatus.preconditionFailed,
          code: 'MATERIAL_REQUEST_VERSION_CONFLICT',
          notice: 'Your unsaved input is kept',
          action: (_) => tapDetail(button('Save item')),
          verify: (_) async {
            await revealMaterialRequestConflict(
              tester,
              concurrentDate,
              '20',
              waitFor: waitFor,
              settle: settle,
            );
            await verifyUnchanged(concurrent);
            expect(materialRequestSuccessNotice('Item saved.'), findsNothing);
          },
        );

        phase = 'explicit item save with refreshed revision';
        final retried = await saveItem(concurrent, '20');
        expect(retried.request.requiredDate, concurrentDate);

        phase = 'reject stale date change';
        await observeMutation(
          method: 'PATCH',
          path: requestPath,
          revision: remaining.etag,
          status: HttpStatus.preconditionFailed,
          code: 'MATERIAL_REQUEST_VERSION_CONFLICT',
          action: (_) => expectFailure(
            () => requests.updateRequiredDate(
              requestId,
              null,
              remaining.etag,
              RequestCancellation(),
            ),
            HttpStatus.preconditionFailed,
            'MATERIAL_REQUEST_VERSION_CONFLICT',
          ),
          verify: (_) => verifyUnchanged(retried),
        );

        phase = 'submit for approval';
        final submitted = await writeAndRead(
          method: 'POST',
          path: '$requestPath/submit',
          before: retried,
          notice: 'Submitted for approval. The request is now read-only.',
          readOnly: true,
          action: (trace) async {
            await tapDetail(button('Submit for approval'));
            await confirm('Submit for approval?', 'Submit request', trace);
          },
          verifyState: (after) {
            expectState(after, retried, status: 'PENDING_APPROVAL');
            return after.request.items.single;
          },
        );

        phase = 'reject repeated submission';
        await observeMutation(
          method: 'POST',
          path: '$requestPath/submit',
          revision: submitted.etag,
          status: HttpStatus.conflict,
          code: 'MATERIAL_REQUEST_INVALID_TRANSITION',
          action: (_) => expectFailure(
            () => requests.submit(
              requestId,
              submitted.etag,
              RequestCancellation(),
            ),
            HttpStatus.conflict,
            'MATERIAL_REQUEST_INVALID_TRANSITION',
          ),
          verify: (_) => verifyUnchanged(submitted),
        );

        phase = 'reject an edit after submission';
        await observeMutation(
          method: 'PATCH',
          path: firstItemPath,
          revision: submitted.etag,
          status: HttpStatus.conflict,
          code: 'MATERIAL_REQUEST_INVALID_TRANSITION',
          action: (_) => expectFailure(
            () => requests.changeItem(
              requestId,
              firstItem.id,
              {'requestedQuantity': '21'},
              submitted.etag,
              RequestCancellation(),
            ),
            HttpStatus.conflict,
            'MATERIAL_REQUEST_INVALID_TRANSITION',
          ),
          verify: (_) => verifyUnchanged(submitted),
        );

        phase = 'Project scope';
        debugPrint('E2E Material Requests: $phase');
        await expectFailure(
          () => requests.list(other.id, RequestCancellation()),
          404,
          'RESOURCE_NOT_FOUND',
        );
        await observeMutation(
          method: 'POST',
          path: '/projects/${other.id}/material-requests',
          revision: null,
          status: HttpStatus.notFound,
          code: 'RESOURCE_NOT_FOUND',
          action: (_) => expectFailure(
            () => requests.create(other.id, null, RequestCancellation()),
            HttpStatus.notFound,
            'RESOURCE_NOT_FOUND',
          ),
          verify: (_) => verifyUnchanged(submitted),
        );
        unawaited(
          Navigator.of(tester.element(find.text('Pending approval').first))
              .pushNamed('/projects/${other.id}/material-requests'),
        );
        await waitFor(
          () =>
              find
                  .textContaining('unavailable or outside your access')
                  .hitTestable()
                  .evaluate()
                  .length ==
              1,
        );
        expect(find.text('New Material Request'), findsNothing);

        phase = 'revoked bearer replay';
        final issued = await engineer.store.read();
        expect(issued != null, isTrue);
        await logout(engineer);
        final replay = authApi();
        try {
          await expectLater(
            replay.resource(
              issued!,
              requestPath,
              cancellation: RequestCancellation(),
            ),
            throwsA(
              isA<ResourceFailure>()
                  .having((e) => e.status, 'status', HttpStatus.unauthorized)
                  .having(
                    (e) => e.code == 'AUTH_REQUIRED',
                    'has expected safe code',
                    true,
                  ),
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
          'RESOURCE_NOT_FOUND',
        );
        await logout(procurement);
        final reader = await session('manager');
        final managerApi = MaterialRequestApi(reader.auth.request);
        final managerRead = await managerApi.detail(
          requestId,
          RequestCancellation(),
        );
        expect(managerRead.request.status, 'PENDING_APPROVAL');
        expect(managerRead.etag == submitted.etag, isTrue);
        expectState(managerRead, submitted);
        expect(
          (await managerApi.list(other.id, RequestCancellation())).totalItems,
          0,
        );
        phase = 'reject Manager draft creation';
        await observeMutation(
          method: 'POST',
          path: '/projects/${member.id}/material-requests',
          revision: null,
          status: HttpStatus.forbidden,
          code: 'ACCESS_DENIED',
          action: (_) => expectFailure(
            () => managerApi.create(member.id, null, RequestCancellation()),
            HttpStatus.forbidden,
            'ACCESS_DENIED',
          ),
          verify: (_) async {
            final listed = await managerApi.list(
              member.id,
              RequestCancellation(),
            );
            expect(listed.totalItems, 1);
            final after = await managerApi.detail(
              requestId,
              RequestCancellation(),
            );
            expect(after.etag == submitted.etag, isTrue);
            expectState(after, submitted);
          },
        );
        await logout(reader);
        final supplier = await session('supplier');
        await expectFailure(
          () =>
              MaterialRequestApi(supplier.auth.request)
                  .detail(requestId, RequestCancellation()),
          403,
          'ACCESS_DENIED',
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
