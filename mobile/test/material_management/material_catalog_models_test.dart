import 'package:buildpro_mobile/features/material_management/data/material_catalog_etag.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_models.dart';
import 'package:flutter_test/flutter_test.dart';

const categoryId = '11111111-1111-7111-8111-111111111111';
const materialId = '22222222-2222-7222-8222-222222222222';

void main() {
  test('parses category and permits harmless unknown response properties', () {
    final category = MaterialCategoryDto.fromJson({
      'materialCategoryId': categoryId.toUpperCase(),
      'name': 'Cement',
      'futureProperty': true,
    });
    expect(category.materialCategoryId, categoryId);
    expect(category.name, 'Cement');
  });

  test('parses material with nullable specification', () {
    final material = MaterialDto.fromJson({
      'materialId': materialId,
      'materialCategoryId': categoryId,
      'materialCategoryName': 'Cement',
      'name': 'Portland cement',
      'defaultUnit': 'bag',
      'specification': null,
    });
    expect(material.specification, isNull);
    expect(material.defaultUnit, 'bag');
  });

  test('rejects missing fields wrong scalar types and empty UUIDs', () {
    expect(
      () => MaterialCategoryDto.fromJson({'materialCategoryId': categoryId}),
      throwsFormatException,
    );
    expect(
      () => MaterialCategoryDto.fromJson({
        'materialCategoryId': categoryId,
        'name': 2,
      }),
      throwsFormatException,
    );
    expect(
      () => MaterialCategoryDto.fromJson({
        'materialCategoryId': '00000000-0000-0000-0000-000000000000',
        'name': 'Invalid',
      }),
      throwsFormatException,
    );
  });

  test('parses valid pagination and rejects invalid boundaries', () {
    final page = CatalogPage<MaterialCategoryDto>.fromJson({
      'data': [
        {'materialCategoryId': categoryId, 'name': 'Cement'},
      ],
      'page': {'number': 1, 'size': 25, 'totalItems': 1, 'totalPages': 1},
    }, MaterialCategoryDto.fromJson);
    expect(page.data, hasLength(1));
    expect(page.page.totalItems, 1);
    expect(
      () => PageMetadata(number: 0, size: 25, totalItems: 0, totalPages: 0),
      throwsFormatException,
    );
    expect(
      () => PageMetadata.fromJson({
        'number': 1.0,
        'size': 25,
        'totalItems': 0,
        'totalPages': 0,
      }),
      throwsFormatException,
    );
  });

  test('binds a version to the correct resource type', () {
    final category = MaterialCategoryDto.fromJson({
      'materialCategoryId': categoryId,
      'name': 'Cement',
    });
    final materialEtag = StrongCatalogEtag.parse(
      '"m-v1.${'A'.padRight(43, 'A')}"',
      CatalogResourceKind.material,
    );
    expect(
      () => VersionedResource(value: category, etag: materialEtag),
      throwsArgumentError,
    );
  });
}
