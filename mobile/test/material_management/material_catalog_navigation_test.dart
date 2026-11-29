import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/core/routing/app_routes.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';

void main() {
  testWidgets('eligible session navigates to real catalog workspace', (
    tester,
  ) async {
    final api = _CatalogAuthApi(['MANAGER']);
    final auth = AuthController(api, FakeStore()..value = fixtureSecret);
    addTearDown(auth.dispose);
    await tester.pumpWidget(BuildProApp(authController: auth));
    await tester.pumpAndSettle();
    expect(find.text('Material Catalog'), findsOneWidget);
    expect(find.text('Projects'), findsOneWidget);
    await tester.ensureVisible(find.text('Material Catalog'));
    await tester.tap(find.text('Material Catalog'));
    await tester.pumpAndSettle();
    expect(find.text('Steel Bar'), findsOneWidget);
    expect(api.resourceCalls, contains(startsWith('/materials')));
    expect(api.resourceCalls, contains(startsWith('/material-categories')));
    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    expect(find.text('Metals'), findsOneWidget);
  });

  testWidgets(
    'supplier can browse while administrator alone has no catalog link',
    (tester) async {
      final supplierApi = _CatalogAuthApi(['SUPPLIER']);
      final supplier = AuthController(
        supplierApi,
        FakeStore()..value = fixtureSecret,
      );
      addTearDown(supplier.dispose);
      await tester.pumpWidget(BuildProApp(authController: supplier));
      await tester.pumpAndSettle();
      expect(find.text('Material Catalog'), findsOneWidget);
      expect(find.text('Projects'), findsNothing);

      await tester.pumpWidget(const SizedBox.shrink());
      final admin = AuthController(
        _CatalogAuthApi(['SYSTEM_ADMINISTRATOR']),
        FakeStore()..value = fixtureSecret,
      );
      addTearDown(admin.dispose);
      await tester.pumpWidget(BuildProApp(authController: admin));
      await tester.pumpAndSettle();
      expect(find.text('Material Catalog'), findsNothing);
    },
  );

  testWidgets('direct catalog route is denied after effective role removal', (
    tester,
  ) async {
    final api = _CatalogAuthApi(['SYSTEM_ADMINISTRATOR']);
    final auth = AuthController(api, FakeStore()..value = fixtureSecret);
    addTearDown(auth.dispose);
    await tester.pumpWidget(
      BuildProApp(
        authController: auth,
        initialRoute: AppRoutes.materialCatalog,
      ),
    );
    await tester.pumpAndSettle();
    expect(
      find.text('Your current roles do not include Material Catalog access.'),
      findsOneWidget,
    );
    expect(api.resourceCalls, isEmpty);
  });
}

final class _CatalogAuthApi extends FakeApi implements AuthenticatedApi {
  _CatalogAuthApi(List<String> roles) {
    final base = fixtureSession();
    session = CurrentSession(
      id: base.id,
      fullName: base.fullName,
      organizationId: base.organizationId,
      roles: roles,
      absoluteExpiresAt: base.absoluteExpiresAt,
      idleExpiresAt: base.idleExpiresAt,
    );
  }

  final resourceCalls = <String>[];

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
    resourceCalls.add(path);
    final uri = Uri.parse(path);
    if (uri.path == '/materials') {
      return ResourceResponse({
        'data': [
          {
            'materialId': '019a2f32-1234-7000-8000-000000000001',
            'materialCategoryId': '019a2f32-1234-7000-8000-000000000002',
            'materialCategoryName': 'Metals',
            'name': 'Steel Bar',
            'defaultUnit': 'kg',
            'specification': null,
          },
        ],
        'page': {'number': 1, 'size': 20, 'totalItems': 1, 'totalPages': 1},
      }, null);
    }
    if (uri.path == '/material-categories') {
      return ResourceResponse({
        'data': [
          {
            'materialCategoryId': '019a2f32-1234-7000-8000-000000000002',
            'name': 'Metals',
          },
        ],
        'page': {'number': 1, 'size': 20, 'totalItems': 1, 'totalPages': 1},
      }, null);
    }
    throw const ResourceFailure(
      status: 404,
      code: 'CATALOG_RESOURCE_NOT_FOUND',
    );
  }
}
