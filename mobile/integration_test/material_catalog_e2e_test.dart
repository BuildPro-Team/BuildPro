import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/material_management/data/authenticated_catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_api.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_failure.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_models.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_patch.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_query.dart';
import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';
import 'package:integration_test/integration_test.dart';

void main() {
  debugPrint('ANDROID_CATALOG_STARTUP: ENTRYPOINT_REACHED');
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  debugPrint('ANDROID_CATALOG_STARTUP: BINDING_INITIALIZED');

  testWidgets(
    'Android Material Catalog uses real trusted HTTPS, persistence, concurrency and SEC-08',
    (tester) async {
      debugPrint('ANDROID_CATALOG_STARTUP: FIRST_TEST_STARTED');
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
        'systemAdministrator': _Account(
          String.fromEnvironment(
            'BUILDPRO_E2E_CATALOG_SYSTEMADMINISTRATOR_EMAIL',
          ),
          String.fromEnvironment(
            'BUILDPRO_E2E_CATALOG_SYSTEMADMINISTRATOR_PASSWORD',
          ),
        ),
      };
      expect(
        const String.fromEnvironment('BUILDPRO_E2E_DISPOSABLE'),
        'buildpro_test_clients18',
      );
      expect(Uri.parse(base).scheme, 'https');
      expect(Uri.parse(base).host, '10.0.2.2');
      expect(
        accounts.values.every((a) => a.email.endsWith('@buildpro.test')),
        isTrue,
      );
      expect(accounts.values.every((a) => a.password.length >= 32), isTrue);

      MobileAuthApi authApi() => MobileAuthApi(
        baseUrl: base,
        client: IOClient(
          HttpClient(
            context: SecurityContext(withTrustedRoots: false)
              ..setTrustedCertificatesBytes(base64Decode(ca)),
          ),
        ),
      );
      final controllers = <AuthController>[];
      final stores = <DeviceCredentialStore>[];

      Future<({AuthController auth, DeviceCredentialStore store})> session(
        String role, {
        bool throughUi = false,
      }) async {
        final storage = FlutterSecureStorage(
          aOptions: AndroidOptions(
            resetOnError: false,
            storageNamespace:
                'buildpro_catalog_${role}_${DateTime.now().microsecondsSinceEpoch}',
          ),
        );
        final store = DeviceCredentialStore(storage: storage, apiBaseUrl: base);
        final auth = AuthController(authApi(), store);
        stores.add(store);
        controllers.add(auth);
        // Each injected AuthController owns one root application lifetime.
        // Otherwise Flutter can retain BuildProApp's State (same type and key)
        // and therefore keep its original late-final controller.
        await tester.pumpWidget(const SizedBox.shrink());
        await tester.pump();
        await tester.pumpWidget(BuildProApp(authController: auth));
        await _waitFor(
          tester,
          () => auth.status != AuthStatus.checking,
          '$role anonymous startup',
        );
        await _settle(tester);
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
          final signIn = find.text('Sign in');
          await tester.ensureVisible(signIn);
          await _settle(tester);
          expect(signIn.hitTestable(), findsOneWidget);
          await tester.tap(signIn);
          await _waitFor(tester, () => !auth.pending, '$role login');
        } else {
          expect(await auth.login(account.email, account.password), isTrue);
        }
        await _settle(tester);
        expect(auth.status, AuthStatus.authenticated);
        return (auth: auth, store: store);
      }

      HttpMaterialCatalogApi catalog(AuthController auth) =>
          HttpMaterialCatalogApi(AuthenticatedCatalogTransport(auth.request));

      Future<void> logout(
        ({AuthController auth, DeviceCredentialStore store}) owner,
      ) async {
        await owner.auth.logout();
        await _settle(tester);
        expect(owner.auth.status, AuthStatus.anonymous);
        expect(await owner.store.read(), isNull);
      }

      try {
        debugPrint('E2E Catalog: Procurement Officer login and navigation');
        final procurement = await session(
          'procurementOfficer',
          throughUi: true,
        );
        await _tapText(tester, 'Material Catalog');
        await _waitFor(
          tester,
          () => find.byKey(const Key('materials-list')).evaluate().isNotEmpty,
          'initial Catalog data',
        );
        expect(find.text('Catalog Fixture Material 02'), findsOneWidget);
        expect(find.text('Create material'), findsOneWidget);
        final api = catalog(procurement.auth);

        debugPrint('E2E Catalog: real reads, search, filter and pagination');
        final categories = await api.getCategories(
          CategoryQuery(pageSize: 1),
          CatalogCancellationSignal(),
        );
        expect(categories.page.totalItems, greaterThanOrEqualTo(2));
        expect(categories.page.totalPages, greaterThanOrEqualTo(2));
        final secondCategoryPage = await api.getCategories(
          CategoryQuery(page: 2, pageSize: 1),
          CatalogCancellationSignal(),
        );
        expect(secondCategoryPage.data, hasLength(1));
        final firstCategory = await api.getCategory(
          categories.data.single.materialCategoryId,
          CatalogCancellationSignal(),
        );
        expect(firstCategory.etag.value, startsWith('"mc-v1.'));
        final materials = await api.getMaterials(
          MaterialQuery(pageSize: 10),
          CatalogCancellationSignal(),
        );
        expect(materials.page.totalItems, greaterThanOrEqualTo(30));
        expect(materials.page.totalPages, greaterThanOrEqualTo(3));
        expect(
          (await api.getMaterials(
            MaterialQuery(page: 2, pageSize: 10),
            CatalogCancellationSignal(),
          )).data,
          isNotEmpty,
        );
        final searched = await api.getMaterials(
          MaterialQuery(search: 'Fixture Material 30'),
          CatalogCancellationSignal(),
        );
        expect(searched.data.single.name, 'Catalog Fixture Material 30');
        final filtered = await api.getMaterials(
          MaterialQuery(
            materialCategoryId: firstCategory.value.materialCategoryId,
          ),
          CatalogCancellationSignal(),
        );
        expect(
          filtered.data.every(
            (m) =>
                m.materialCategoryId == firstCategory.value.materialCategoryId,
          ),
          isTrue,
        );
        final seededDetail = await api.getMaterial(
          searched.data.single.materialId,
          CatalogCancellationSignal(),
        );
        expect(seededDetail.etag.value, startsWith('"m-v1.'));

        debugPrint('E2E Catalog: real writes and read-after-write persistence');
        final createdCategory = await api.createCategory(
          const CreateCategoryInput(name: 'Android E2E Category'),
          CatalogCancellationSignal(),
        );
        final renamedCategory = await api.patchCategory(
          createdCategory.value.materialCategoryId,
          createdCategory,
          CategoryPatch(
            name: const PatchField.value('Android E2E Category Updated'),
          ),
          CatalogCancellationSignal(),
        );
        expect(renamedCategory.etag, isNot(createdCategory.etag));
        expect(
          (await api.getCategory(
            renamedCategory.value.materialCategoryId,
            CatalogCancellationSignal(),
          )).value.name,
          'Android E2E Category Updated',
        );
        final createdMaterial = await api.createMaterial(
          CreateMaterialInput(
            materialCategoryId: renamedCategory.value.materialCategoryId,
            name: 'Android E2E Material',
            defaultUnit: 'kg',
            specification: 'Initial specification',
          ),
          CatalogCancellationSignal(),
        );
        final updatedSpecification = await api.patchMaterial(
          createdMaterial.value.materialId,
          createdMaterial,
          MaterialPatch(
            specification: const PatchField.value('Updated specification'),
          ),
          CatalogCancellationSignal(),
        );
        expect(
          updatedSpecification.value.specification,
          'Updated specification',
        );
        final clearedSpecification = await api.patchMaterial(
          updatedSpecification.value.materialId,
          updatedSpecification,
          MaterialPatch(specification: const PatchField<String?>.value(null)),
          CatalogCancellationSignal(),
        );
        expect(clearedSpecification.value.specification, isNull);
        final editedMaterial = await api.patchMaterial(
          clearedSpecification.value.materialId,
          clearedSpecification,
          MaterialPatch(
            name: const PatchField.value('Android E2E Material Updated'),
            defaultUnit: const PatchField.value('ton'),
          ),
          CatalogCancellationSignal(),
        );
        final persisted = await api.getMaterial(
          editedMaterial.value.materialId,
          CatalogCancellationSignal(),
        );
        expect(persisted.value.name, 'Android E2E Material Updated');
        expect(persisted.value.defaultUnit, 'ton');
        expect(persisted.value.specification, isNull);

        debugPrint('E2E Catalog: stale If-Match rejection without replay');
        await _expectCatalogFailure(
          () => api.patchMaterial(
            createdMaterial.value.materialId,
            createdMaterial,
            MaterialPatch(
              name: const PatchField.value('Unsafe stale overwrite'),
            ),
            CatalogCancellationSignal(),
          ),
          MaterialCatalogFailureKind.preconditionFailed,
          412,
        );
        final afterStale = await api.getMaterial(
          editedMaterial.value.materialId,
          CatalogCancellationSignal(),
        );
        expect(afterStale.value.name, 'Android E2E Material Updated');
        expect(afterStale.etag, editedMaterial.etag);

        debugPrint('E2E Catalog: UI refreshes from persisted Backend state');
        final search = find.widgetWithText(TextField, 'Search materials');
        await tester.enterText(search, 'Android E2E Material Updated');
        await tester.testTextInput.receiveAction(TextInputAction.search);
        await _waitFor(
          tester,
          () => find.text('Android E2E Material Updated').evaluate().isNotEmpty,
          'persisted material UI refresh',
        );

        debugPrint('E2E Catalog: logout clears private Catalog state');
        final issued = await procurement.store.read();
        expect(issued, isNotNull);
        await logout(procurement);
        expect(
          find.text('Android E2E Material Updated', skipOffstage: false),
          findsNothing,
        );
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        final replay = authApi();
        try {
          await expectLater(
            replay.resource(
              issued!,
              '/api/v1/materials',
              cancellation: RequestCancellation(),
            ),
            throwsA(
              isA<ResourceFailure>().having((e) => e.status, 'status', 401),
            ),
          );
        } finally {
          replay.close();
        }

        debugPrint('E2E Catalog: SEC-08 read-only roles');
        for (final role in ['manager', 'siteEngineer', 'supplier']) {
          final owner = await session(role);
          expect(find.text('Material Catalog'), findsOneWidget);
          if (role == 'manager') {
            expect(find.text('Projects'), findsOneWidget);
          }
          await _tapText(tester, 'Material Catalog');
          await _waitFor(
            tester,
            () => find.byKey(const Key('materials-list')).evaluate().isNotEmpty,
            '$role Catalog read',
          );
          expect(find.text('Catalog Fixture Material 02'), findsOneWidget);
          expect(find.text('Create material'), findsNothing);
          expect(find.text('Create category'), findsNothing);
          final readOnlyApi = catalog(owner.auth);
          expect(
            (await readOnlyApi.getMaterials(
              MaterialQuery(pageSize: 1),
              CatalogCancellationSignal(),
            )).data,
            isNotEmpty,
          );
          final current = await readOnlyApi.getCategory(
            renamedCategory.value.materialCategoryId,
            CatalogCancellationSignal(),
          );
          await _expectCatalogFailure(
            () => readOnlyApi.createCategory(
              CreateCategoryInput(name: 'Forbidden $role category'),
              CatalogCancellationSignal(),
            ),
            MaterialCatalogFailureKind.forbidden,
            403,
          );
          await _expectCatalogFailure(
            () => readOnlyApi.patchCategory(
              current.value.materialCategoryId,
              current,
              CategoryPatch(name: PatchField.value('Forbidden $role rename')),
              CatalogCancellationSignal(),
            ),
            MaterialCatalogFailureKind.forbidden,
            403,
          );
          await logout(owner);
        }

        debugPrint('E2E Catalog: System Administrator has no implicit access');
        final administrator = await session('systemAdministrator');
        expect(find.text('Material Catalog'), findsNothing);
        await _expectCatalogFailure(
          () => catalog(administrator.auth).getMaterials(
            MaterialQuery(pageSize: 1),
            CatalogCancellationSignal(),
          ),
          MaterialCatalogFailureKind.forbidden,
          403,
        );
        await logout(administrator);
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
    timeout: const Timeout(Duration(minutes: 10)),
  );
  debugPrint('ANDROID_CATALOG_STARTUP: TEST_REGISTERED');
}

final class _Account {
  const _Account(this.email, this.password);
  final String email;
  final String password;
}

Future<void> _expectCatalogFailure(
  Future<Object?> Function() action,
  MaterialCatalogFailureKind kind,
  int status,
) async {
  try {
    await action();
    fail('The real Backend unexpectedly accepted a denied Catalog request.');
  } on MaterialCatalogFailure catch (failure) {
    expect(failure.kind, kind);
    expect(failure.status, status);
  }
}

Future<void> _tapText(WidgetTester tester, String label) async {
  final target = find.text(label).last;
  await tester.ensureVisible(target);
  await tester.tap(target);
  await _settle(tester);
}

Future<void> _settle(WidgetTester tester) => tester.pumpAndSettle(
  const Duration(milliseconds: 100),
  EnginePhase.sendSemanticsUpdate,
  const Duration(seconds: 30),
);

Future<void> _waitFor(
  WidgetTester tester,
  bool Function() complete,
  String phase,
) async {
  for (var i = 0; i < 600; i++) {
    await tester.pump(const Duration(milliseconds: 100));
    if (complete()) return;
  }
  throw TestFailure(
    'Native Material Catalog phase deadline exceeded during $phase. Sensitive diagnostics suppressed.',
  );
}
