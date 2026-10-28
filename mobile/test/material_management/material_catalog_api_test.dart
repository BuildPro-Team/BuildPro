import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_api.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_etag.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_failure.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_models.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_patch.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_query.dart';
import 'package:flutter_test/flutter_test.dart';

import 'catalog_transport_fakes.dart';

const categoryId = '11111111-1111-7111-8111-111111111111';
const otherCategoryId = '33333333-3333-7333-8333-333333333333';
const materialId = '22222222-2222-7222-8222-222222222222';

void main() {
  late FakeCatalogTransport transport;
  late HttpMaterialCatalogApi api;
  late CatalogCancellationSignal cancellation;

  setUp(() {
    transport = FakeCatalogTransport();
    api = HttpMaterialCatalogApi(transport);
    cancellation = CatalogCancellationSignal();
  });

  test(
    'implements category list detail create and conditional patch',
    () async {
      transport.outcomes.addAll([
        _response(200, _categoryPage),
        _response(200, _category, etag: _categoryEtag),
        _response(201, _category, etag: _categoryEtag),
        _response(200, {..._category, 'name': 'Concrete'}, etag: _categoryEtag),
      ]);

      final page = await api.getCategories(
        CategoryQuery(search: 'cement'),
        cancellation,
      );
      final detail = await api.getCategory(categoryId, cancellation);
      await api.createCategory(
        const CreateCategoryInput(name: 'Cement'),
        cancellation,
      );
      await api.patchCategory(
        categoryId,
        detail,
        CategoryPatch(name: const PatchField.value('Concrete')),
        cancellation,
      );

      expect(page.data.single.name, 'Cement');
      expect(transport.requests.map((request) => request.method), [
        CatalogHttpMethod.get,
        CatalogHttpMethod.get,
        CatalogHttpMethod.post,
        CatalogHttpMethod.patch,
      ]);
      expect(transport.requests[0].query['search'], 'cement');
      expect(transport.requests[2].jsonBody, {'name': 'Cement'});
      expect(transport.requests[3].ifMatch, _categoryEtag);
    },
  );

  test(
    'implements material list detail create and conditional patch',
    () async {
      transport.outcomes.addAll([
        _response(200, _materialPage),
        _response(200, _material, etag: _materialEtag),
        _response(201, _material, etag: _materialEtag),
        _response(200, {
          ..._material,
          'specification': null,
        }, etag: _materialEtag),
      ]);

      final page = await api.getMaterials(
        MaterialQuery(
          materialCategoryId: categoryId,
          sort: MaterialSort.categoryName,
        ),
        cancellation,
      );
      final detail = await api.getMaterial(materialId, cancellation);
      await api.createMaterial(
        CreateMaterialInput(
          materialCategoryId: categoryId,
          name: 'Portland cement',
          defaultUnit: 'bag',
          specification: 'Type I',
        ),
        cancellation,
      );
      await api.patchMaterial(
        materialId,
        detail,
        MaterialPatch(specification: const PatchField<String?>.value(null)),
        cancellation,
      );

      expect(page.data.single.materialCategoryName, 'Cement');
      expect(transport.requests, hasLength(4));
      expect(transport.requests[0].query['sort'], 'categoryName');
      expect(transport.requests[2].jsonBody?['materialCategoryId'], categoryId);
      expect(
        transport.requests[3].jsonBody?.containsKey('specification'),
        isTrue,
      );
      expect(transport.requests[3].jsonBody?['specification'], isNull);
      expect(transport.requests[3].ifMatch, _materialEtag);
    },
  );

  test(
    'rejects malformed DTOs, missing ETags and mismatched response identities',
    () async {
      transport.outcomes.addAll([
        _response(200, {'data': 'wrong', 'page': _page}),
        _response(200, _category),
        _response(200, {
          ..._material,
          'materialId': otherCategoryId,
        }, etag: _materialEtag),
      ]);

      await expectLater(
        api.getCategories(CategoryQuery(), cancellation),
        _failure(MaterialCatalogFailureKind.invalidResponse),
      );
      await expectLater(
        api.getCategory(categoryId, cancellation),
        _failure(MaterialCatalogFailureKind.invalidResponse),
      );
      await expectLater(
        api.getMaterial(materialId, cancellation),
        _failure(MaterialCatalogFailureKind.invalidResponse),
      );
    },
  );

  test(
    'requires PATCH target identity to match the versioned representation',
    () async {
      final current = VersionedResource(
        value: MaterialCategoryDto.fromJson(_category),
        etag: StrongCatalogEtag.parse(
          _categoryEtag,
          CatalogResourceKind.category,
        ),
      );
      expect(
        () => api.patchCategory(
          otherCategoryId,
          current,
          CategoryPatch(name: const PatchField.value('Other')),
          cancellation,
        ),
        throwsArgumentError,
      );
      expect(transport.requests, isEmpty);
    },
  );

  test(
    'maps approved HTTP errors and preserves only allowlisted field keys',
    () async {
      final cases = <int, MaterialCatalogFailureKind>{
        400: MaterialCatalogFailureKind.invalidRequest,
        401: MaterialCatalogFailureKind.unauthorized,
        403: MaterialCatalogFailureKind.forbidden,
        404: MaterialCatalogFailureKind.notFound,
        409: MaterialCatalogFailureKind.conflict,
        412: MaterialCatalogFailureKind.preconditionFailed,
        413: MaterialCatalogFailureKind.payloadTooLarge,
        415: MaterialCatalogFailureKind.unsupportedMediaType,
        422: MaterialCatalogFailureKind.validation,
        428: MaterialCatalogFailureKind.preconditionRequired,
        503: MaterialCatalogFailureKind.unavailable,
      };
      for (final entry in cases.entries) {
        transport.outcomes.add(
          _response(entry.key, {
            'code': entry.key == 422
                ? 'CATALOG_VALIDATION_FAILED'
                : 'UNKNOWN_INTERNAL_CODE',
            'detail': 'Untrusted database information',
            'errors': {
              'name': ['Untrusted raw message'],
              'internalColumn': ['secret'],
            },
          }),
        );
        try {
          await api.getCategories(CategoryQuery(), cancellation);
          fail('Expected status ${entry.key}.');
        } on MaterialCatalogFailure catch (failure) {
          expect(failure.kind, entry.value);
          expect(failure.fieldErrors.keys, ['name']);
          expect(failure.fieldErrors['name'], [
            'The supplied value is invalid.',
          ]);
          expect(failure.toString(), isNot(contains('database')));
          expect(failure.toString(), isNot(contains('secret')));
        }
      }
    },
  );

  test('maps timeout and cancellation without retrying writes', () async {
    transport.outcomes.add(
      const CatalogTransportException(CatalogTransportErrorKind.timeout),
    );
    await expectLater(
      api.createCategory(
        const CreateCategoryInput(name: 'Cement'),
        cancellation,
      ),
      throwsA(
        isA<MaterialCatalogFailure>()
            .having(
              (failure) => failure.kind,
              'kind',
              MaterialCatalogFailureKind.timeout,
            )
            .having(
              (failure) => failure.writeOutcomeMayBeUnknown,
              'ambiguous',
              isTrue,
            ),
      ),
    );
    expect(transport.requests, hasLength(1));

    cancellation.cancel();
    await expectLater(
      api.getCategories(CategoryQuery(), cancellation),
      _failure(MaterialCatalogFailureKind.cancelled),
    );
    expect(transport.requests, hasLength(1));
  });

  test('transport contract rejects absolute and scheme-relative paths', () {
    for (final path in [
      'https://example.test/api/v1/materials',
      '//example.test/api/v1/materials',
      '/materials',
      '/api/v1/../auth/me',
      '/api/v1/materials?secret=value',
      '/api/v1/materials%2fother',
    ]) {
      expect(
        () =>
            CatalogTransportRequest(method: CatalogHttpMethod.get, path: path),
        throwsArgumentError,
      );
    }
    expect(
      () => CatalogTransportRequest(
        method: CatalogHttpMethod.patch,
        path: '/api/v1/materials/$materialId',
        ifMatch: 'W/"m-v1.$_digest"',
      ),
      throwsArgumentError,
    );
  });
}

Matcher _failure(MaterialCatalogFailureKind kind) => throwsA(
  isA<MaterialCatalogFailure>().having((failure) => failure.kind, 'kind', kind),
);

CatalogTransportResponse _response(int status, Object? json, {String? etag}) =>
    CatalogTransportResponse(statusCode: status, json: json, etag: etag);

final _digest = 'A'.padRight(43, 'A');
final _categoryEtag = '"mc-v1.$_digest"';
final _materialEtag = '"m-v1.$_digest"';

const _category = {'materialCategoryId': categoryId, 'name': 'Cement'};
const _material = {
  'materialId': materialId,
  'materialCategoryId': categoryId,
  'materialCategoryName': 'Cement',
  'name': 'Portland cement',
  'defaultUnit': 'bag',
  'specification': 'Type I',
};
const _page = {'number': 1, 'size': 25, 'totalItems': 1, 'totalPages': 1};
const _categoryPage = {
  'data': [_category],
  'page': _page,
};
const _materialPage = {
  'data': [_material],
  'page': _page,
};
