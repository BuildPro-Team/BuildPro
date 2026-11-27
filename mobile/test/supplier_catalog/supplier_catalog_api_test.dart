import 'dart:async';

import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/supplier_catalog/application/supplier_task.dart';
import 'package:buildpro_mobile/features/supplier_catalog/data/supplier_catalog_api.dart';
import 'package:buildpro_mobile/features/supplier_catalog/data/supplier_input.dart';
import 'package:buildpro_mobile/features/supplier_catalog/data/supplier_models.dart';
import 'package:flutter_test/flutter_test.dart';

const profileId = '019a2f32-1234-7000-8000-000000000001';
const materialId = '019a2f32-1234-7000-8000-000000000002';
const listingId = '019a2f32-1234-7000-8000-000000000003';
const categoryId = '019a2f32-1234-7000-8000-000000000004';
final tag = '"sc-v1.${'A' * 43}"';
const profile = {
  'supplierId': profileId,
  'companyName': 'Fixture',
  'status': 'ACTIVE',
};
const listing = {
  'supplierMaterialId': listingId,
  'materialId': materialId,
  'supplierProductCode': 'PRIVATE',
  'availabilityStatus': 'AVAILABLE',
  'productDescription': null,
};

void main() {
  test('validates original Unicode controls, bounds and nullable values', () {
    expect(SupplierInput.name(' ${'😀' * 200}　'), '😀' * 200);
    expect(
      () => SupplierInput.name('😀' * 201),
      throwsA(isA<SupplierInputError>()),
    );
    for (final invalid in [
      '',
      '\nFixture',
      'a\u0085b',
      String.fromCharCode(0xd800),
    ]) {
      expect(
        () => SupplierInput.name(invalid),
        throwsA(isA<SupplierInputError>()),
      );
    }
    expect(() => SupplierInput.sku(' \t '), throwsA(isA<SupplierInputError>()));
    expect(SupplierInput.description(' a\t\nb '), 'a\t\nb');
    expect(
      () => SupplierInput.description('a\rb'),
      throwsA(isA<SupplierInputError>()),
    );
    expect(
      SupplierInput.listing({
        'availabilityStatus': null,
      }, original: OwnSupplierListing.fromJson(listing)),
      {'availabilityStatus': null},
    );
    expect(
      SupplierInput.listing({
        'supplierProductCode': ' PRIVATE ',
      }, original: OwnSupplierListing.fromJson(listing)),
      isEmpty,
    );
    expect(
      const SupplierQuery(
        search: ' 100%_ ',
        availability: 'UNSPECIFIED',
        categoryId: categoryId,
      ).parameters(),
      {
        'search': '100%_',
        'availabilityStatus': 'UNSPECIFIED',
        'materialCategoryId': categoryId,
        'page': '1',
        'pageSize': '25',
      },
    );
    expect(
      () => const SupplierQuery(page: 10001).parameters(),
      throwsA(isA<SupplierInputError>()),
    );
  });

  test(
    'keeps resource-bound strong tags, correct endpoints and parent revisions',
    () async {
      final requests =
          <
            ({
              String method,
              String path,
              Map<String, Object?>? body,
              String? tag,
            })
          >[];
      final api = SupplierCatalogApi((
        path, {
        method = 'GET',
        body,
        ifMatch,
        cancellation,
      }) async {
        requests.add((method: method, path: path, body: body, tag: ifMatch));
        return ResourceResponse(
          path.contains('/materials') ? listing : profile,
          tag,
        );
      });
      final cancel = RequestCancellation();
      final owned = (await api.profile(cancel))!;
      await api.createProfile(' Fixture ', cancel);
      await api.renameProfile('New display', owned.revision, cancel);
      await api.setActive(false, owned.revision, cancel);
      final entry = await api.listing(listingId, cancel);
      await api.createListing(materialId, {'availabilityStatus': null}, cancel);
      await api.editListing(
        listingId,
        {'availabilityStatus': null},
        entry,
        cancel,
      );
      final writes = requests.where((call) => call.method != 'GET').toList();
      expect(writes.map((call) => call.path), [
        '/suppliers/me',
        '/suppliers/me',
        '/suppliers/me/deactivate',
        '/suppliers/me/materials',
        '/suppliers/me/materials/$listingId',
      ]);
      expect(writes[1].tag, tag);
      expect(writes[2].body, {
        'expectedSupplierRevision': tag.substring(1, tag.length - 1),
      });
      expect(writes[2].tag, isNull);
      expect(writes[3].body, {
        'materialId': materialId,
        'availabilityStatus': null,
      });
      expect(writes[4].tag, tag);
      expect(writes[4].body, {'availabilityStatus': null});
      expect(
        () => api.renameProfile('No', entry.revision, cancel),
        throwsA(isA<SupplierInputError>()),
      );
      expect(
        () => SupplierRevision('/suppliers/me', 'W/$tag'),
        throwsFormatException,
      );
      expect(
        () => SupplierRevision('/suppliers/me', '"sc-v1.${'B' * 43}"'),
        throwsFormatException,
      );
    },
  );

  test('buyer query and projection stay public, and a conflict has no automatic replay', () async {
    final requests = <String>[];
    final api = SupplierCatalogApi((
      path, {
      method = 'GET',
      body,
      ifMatch,
      cancellation,
    }) async {
      requests.add('$method $path');
      if (method == 'PATCH') {
        throw const ResourceFailure(
          status: 412,
          code: 'SUPPLIER_VERSION_CONFLICT',
        );
      }
      if (path == '/suppliers/me') return ResourceResponse(profile, tag);
      final json = path.contains('/materials')
          ? {
              ...listing,
              'materialCategoryId': categoryId,
              'materialCategoryName': 'Metals',
              'name': 'Steel',
              'defaultUnit': 'kg',
            }
          : {...profile, 'productDescription': 'PRIVATE'};
      if (!path.contains('?')) return ResourceResponse(json, null);
      return ResourceResponse({
        'data': [json],
        'page': {'number': 1, 'size': 25, 'totalItems': 1, 'totalPages': 1},
      }, null);
    });
    final cancel = RequestCancellation();
    final directory = await api.directory(
      const SupplierQuery(search: ' a% ', availability: 'UNSPECIFIED'),
      cancel,
    );
    expect(directory.data.single.name, 'Fixture');
    expect((await api.buyerProfile(profileId, cancel)).id, profileId);
    expect(
      (await api.buyerMaterials(
        profileId,
        const SupplierQuery(),
        cancel,
      )).data.single.name,
      'Steel',
    );
    expect(
      Uri.parse(requests.first.substring(4)).queryParameters['search'],
      'a%',
    );
    final current = (await api.profile(cancel))!;
    await expectLater(
      api.renameProfile('No', current.revision, cancel),
      throwsA(
        isA<ResourceFailure>().having(
          supplierNeedsRefresh,
          'refresh required',
          true,
        ),
      ),
    );
    expect(
      requests.where((request) => request.startsWith('PATCH')),
      hasLength(1),
    );
  });

  test('new reads cancel and suppress earlier completions', () async {
    final task = SupplierTask<String>();
    final response = Completer<String>();
    RequestCancellation? previous;
    final obsolete = task.run((cancel) {
      previous = cancel;
      return response.future;
    });
    await task.run((_) async => 'current');
    expect(previous!.isCancelled, isTrue);
    response.complete('obsolete');
    await obsolete;
    expect(task.data, 'current');
    task.dispose();
  });
}
