import 'dart:async';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/core/routing/app_routes.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';

const _supplier = '019a2f32-1234-7000-8000-000000000001';
const _material = '019a2f32-1234-7000-8000-000000000002';
const _listing = '019a2f32-1234-7000-8000-000000000003';
const _category = '019a2f32-1234-7000-8000-000000000004';
final _profileTag = '"sc-v1.${'A' * 43}"';
final _newTag = '"sc-v1.${'B' * 42}A"';
final _listingTag = '"sc-v1.${'C' * 42}A"';
final _materialTag = '"m-v1.${'A' * 43}"';
final _materialJson = {
  'materialId': _material,
  'materialCategoryId': _category,
  'materialCategoryName': 'Metals',
  'name': 'Steel bar',
  'defaultUnit': 'kg',
  'specification': null,
};

void main() {
  testWidgets(
    'owner creates, preserves a stale draft, creates a listing and keeps it on deactivation',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final fake = _SupplierAuth('SUPPLIER');
      await _start(tester, fake, AppRoutes.supplierCatalog);
      await _tap(tester, 'Create profile');
      expect(find.text('A display name is required.'), findsWidgets);
      await tester.enterText(find.byType(TextField).first, 'North Supplier');
      await _tap(tester, 'Create profile');
      expect(find.text('Supplier profile created.'), findsOneWidget);

      fake.stale = true;
      await tester.enterText(find.byType(TextField).first, 'Unsaved name');
      await _tap(tester, 'Save display name');
      expect(find.text('Unsaved name'), findsOneWidget);
      expect(find.textContaining('This record changed'), findsOneWidget);
      expect(
        fake.mutations.where((item) => item.method == 'PATCH'),
        hasLength(1),
      );
      await _tap(tester, 'Save display name');
      expect(
        fake.mutations
            .where((item) => item.method == 'PATCH')
            .map((item) => item.tag),
        [_profileTag, _newTag],
      );

      await _tap(tester, 'Add listing');
      await _tap(tester, 'Choose material (required)');
      await _tap(tester, 'Steel bar');
      await tester.enterText(find.byType(TextField).first, 'SKU-1');
      await _tap(tester, 'Save listing');
      await _scrollTo(tester, find.text('Steel bar'), 180);
      expect(find.textContaining('Unspecified'), findsWidgets);
      expect(fake.mutations.last.body, {
        'materialId': _material,
        'supplierProductCode': 'SKU-1',
      });

      await _scrollTo(tester, find.text('Deactivate profile'), -160);
      await _tap(tester, 'Deactivate profile');
      await _tap(tester, 'Deactivate');
      expect(find.text('Inactive'), findsOneWidget);
      expect(find.text('Add listing'), findsNothing);
      expect(fake.mutations.last.body, {
        'expectedSupplierRevision': _newTag.substring(1, _newTag.length - 1),
      });
      expect(fake.mutations.last.tag, isNull);
      await _scrollTo(tester, find.text('Steel bar'), 170);
      expect(find.text('Steel bar'), findsOneWidget);
    },
  );

  testWidgets(
    'owner listing edit loads its own ETag and sends only touched metadata',
    (tester) async {
      final fake = _SupplierAuth('SUPPLIER')
        ..profile = {
          'supplierId': _supplier,
          'companyName': 'North Supplier',
          'status': 'ACTIVE',
        }
        ..listing = {
          'supplierMaterialId': _listing,
          'materialId': _material,
          'supplierProductCode': 'FIXTURE-SKU',
          'availabilityStatus': 'AVAILABLE',
          'productDescription': 'Saved description',
        };
      await _start(tester, fake, AppRoutes.supplierCatalog);
      final edit = find.byTooltip('Edit listing: Steel bar');
      await _scrollTo(tester, edit, 140);
      await tester.tap(edit);
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byType(TextField).last,
        '  Revised supplier text  ',
      );
      await _tap(tester, 'Save listing');
      expect(fake.paths, contains('/suppliers/me/materials/$_listing'));
      expect(fake.mutations.single.method, 'PATCH');
      expect(fake.mutations.single.tag, _listingTag);
      expect(fake.mutations.single.body, {
        'productDescription': 'Revised supplier text',
      });
    },
  );

  testWidgets(
    'buyer sees only public fields, account switch cancels a delayed directory',
    (tester) async {
      final fake = _SupplierAuth('PROCUREMENT_OFFICER');
      final auth = await _start(tester, fake, AppRoutes.home);
      await _tap(tester, 'Find Suppliers');
      await _tap(tester, 'North Supplier');
      expect(find.text('Steel bar'), findsOneWidget);
      expect(find.textContaining('PRIVATE-MARKER'), findsNothing);
      await tester.pageBack();
      await tester.pumpAndSettle();
      final late = Completer<ResourceResponse>();
      fake.directoryResponse = late.future;
      await tester.enterText(find.byType(TextField).first, 'obsolete');
      await tester.tap(find.text('Apply filters'));
      await tester.pump();
      expect(fake.paths.any((path) => path.contains('obsolete')), isTrue);
      await auth.logout();
      fake.useRole('MANAGER');
      await auth.login('manager@example.test', 'synthetic');
      await tester.pumpAndSettle();
      late.complete(
        _page([
          {'supplierId': _supplier, 'companyName': 'Old private result'},
        ]),
      );
      await tester.pumpAndSettle();
      expect(find.text('Old private result'), findsNothing);
      expect(find.text('Find Suppliers'), findsNothing);
    },
  );

  testWidgets('manager deep link is denied without Supplier API calls', (
    tester,
  ) async {
    final fake = _SupplierAuth('MANAGER');
    await _start(tester, fake, '${AppRoutes.supplierDirectory}/$_supplier');
    expect(find.text('Supplier Catalog unavailable'), findsOneWidget);
    expect(fake.paths, isEmpty);
  });
}

Future<AuthController> _start(
  WidgetTester tester,
  _SupplierAuth fake,
  String route,
) async {
  final auth = AuthController(fake, FakeStore()..value = fixtureSecret);
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(authController: auth, initialRoute: route),
  );
  await tester.pumpAndSettle();
  return auth;
}

Future<void> _tap(WidgetTester tester, String text) async {
  final target = find.text(text);
  await tester.ensureVisible(target);
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<void> _scrollTo(WidgetTester tester, Finder target, double delta) async {
  final list = find.byType(ListView).last;
  final scrollable = find
      .descendant(of: list, matching: find.byType(Scrollable))
      .first;
  await tester.scrollUntilVisible(target, delta, scrollable: scrollable);
  await tester.pumpAndSettle();
}

ResourceResponse _page(List<Map<String, Object?>> data) => ResourceResponse({
  'data': data,
  'page': {
    'number': 1,
    'size': 25,
    'totalItems': data.length,
    'totalPages': data.isEmpty ? 0 : 1,
  },
}, null);

final class _SupplierAuth extends FakeApi implements AuthenticatedApi {
  _SupplierAuth(String role) {
    useRole(role);
  }
  void useRole(String role) {
    final base = fixtureSession();
    session = CurrentSession(
      id: role,
      fullName: base.fullName,
      organizationId: base.organizationId,
      roles: [role],
      absoluteExpiresAt: base.absoluteExpiresAt,
      idleExpiresAt: base.idleExpiresAt,
    );
  }

  bool stale = false;
  String revision = _profileTag;
  Map<String, Object?>? profile;
  Map<String, Object?>? listing;
  Future<ResourceResponse>? directoryResponse;
  final paths = <String>[];
  final mutations =
      <({String method, Map<String, Object?>? body, String? tag})>[];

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
    paths.add(path);
    if (method != 'GET') {
      mutations.add((method: method, body: body, tag: ifMatch));
    }
    final route = Uri.parse(path).path;
    if (route == '/suppliers/me') {
      if (method == 'GET') {
        if (profile == null) throw const ResourceFailure(status: 404);
      } else if (stale) {
        stale = false;
        profile!['companyName'] = 'Updated elsewhere';
        revision = _newTag;
        throw const ResourceFailure(
          status: 412,
          code: 'SUPPLIER_VERSION_CONFLICT',
        );
      } else {
        profile = {
          'supplierId': _supplier,
          'companyName': body!['companyName'],
          'status': 'ACTIVE',
        };
      }
      return ResourceResponse(profile, revision);
    }
    if (route == '/suppliers/me/deactivate') {
      profile!['status'] = 'INACTIVE';
      return ResourceResponse(profile, revision);
    }
    if (route == '/suppliers/me/materials') {
      if (method == 'GET') return _page([?listing]);
      listing = {
        'supplierMaterialId': _listing,
        'materialId': _material,
        'supplierProductCode': null,
        'availabilityStatus': null,
        'productDescription': null,
        ...body!,
      };
      return ResourceResponse(listing, _listingTag);
    }
    if (route == '/suppliers/me/materials/$_listing') {
      if (method == 'PATCH') listing = {...listing!, ...body!};
      return ResourceResponse(listing, _listingTag);
    }
    if (route == '/materials') return _page([_materialJson]);
    if (route == '/materials/$_material') {
      return ResourceResponse(_materialJson, _materialTag);
    }
    if (route == '/suppliers') {
      if (directoryResponse case final pending?) return pending;
      return _page([
        {'supplierId': _supplier, 'companyName': 'North Supplier'},
      ]);
    }
    if (route == '/suppliers/$_supplier') {
      return const ResourceResponse({
        'supplierId': _supplier,
        'companyName': 'North Supplier',
      }, null);
    }
    if (route == '/suppliers/$_supplier/materials') {
      return _page([
        {
          ..._materialJson,
          'availabilityStatus': null,
          'supplierProductCode': 'PRIVATE-MARKER',
          'productDescription': 'PRIVATE-MARKER',
        },
      ]);
    }
    throw const ResourceFailure(status: 404);
  }
}
