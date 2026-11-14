import 'package:buildpro_mobile/features/material_management/application/material_catalog_validation.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  test('category and material limits count Unicode scalar values', () {
    final astral = String.fromCharCode(0x1f3d7);
    expect(
      MaterialCatalogValidation.categoryName(astral * 100).runes.length,
      100,
    );
    expect(
      () => MaterialCatalogValidation.categoryName(astral * 101),
      throwsA(isA<CatalogValidationException>()),
    );
    expect(
      MaterialCatalogValidation.materialName(astral * 200).runes.length,
      200,
    );
    expect(
      () => MaterialCatalogValidation.materialName(astral * 201),
      throwsA(isA<CatalogValidationException>()),
    );
  });

  test(
    'uses the approved boundary whitespace without collapsing internals',
    () {
      expect(
        MaterialCatalogValidation.materialName('\u3000Steel  Bar\u00a0'),
        'Steel  Bar',
      );
      expect(
        MaterialCatalogValidation.specification('\u2007  grade A  \u202f'),
        'grade A',
      );
    },
  );

  test('default unit accepts 32 scalars and rejects controls or overflow', () {
    expect(MaterialCatalogValidation.defaultUnit('م' * 32).runes.length, 32);
    for (final value in ['m\u0001', 'm\u007f', 'm\u0085']) {
      expect(
        () => MaterialCatalogValidation.defaultUnit(value),
        throwsA(isA<CatalogValidationException>()),
      );
    }
    expect(
      () => MaterialCatalogValidation.defaultUnit('m' * 33),
      throwsA(isA<CatalogValidationException>()),
    );
  });

  test('specification normalizes blank to null and enforces 2000 scalars', () {
    expect(MaterialCatalogValidation.specification(null), isNull);
    expect(MaterialCatalogValidation.specification('\u3000\u0020'), isNull);
    expect(MaterialCatalogValidation.specification('x' * 2000)?.length, 2000);
    expect(
      () => MaterialCatalogValidation.specification('x' * 2001),
      throwsA(isA<CatalogValidationException>()),
    );
  });

  test('rejects NUL and invalid surrogate sequences', () {
    for (final value in [
      'bad\u0000value',
      String.fromCharCode(0xd800),
      String.fromCharCode(0xdc00),
    ]) {
      expect(
        () => MaterialCatalogValidation.materialName(value),
        throwsA(isA<CatalogValidationException>()),
      );
    }
  });

  test('search limits match category and material contracts', () {
    expect(MaterialCatalogValidation.categorySearch('  '), isNull);
    expect(MaterialCatalogValidation.categorySearch('c' * 100), hasLength(100));
    expect(
      () => MaterialCatalogValidation.categorySearch('c' * 101),
      throwsA(isA<CatalogValidationException>()),
    );
    expect(MaterialCatalogValidation.materialSearch('m' * 200), hasLength(200));
    expect(
      () => MaterialCatalogValidation.materialSearch('m' * 201),
      throwsA(isA<CatalogValidationException>()),
    );
  });
}
