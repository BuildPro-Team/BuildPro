import 'package:buildpro_mobile/features/material_management/data/material_catalog_etag.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  final digest = 'A'.padRight(43, 'A');

  test('accepts exact strong resource-specific ETags', () {
    expect(
      StrongCatalogEtag.parse(
        '"mc-v1.$digest"',
        CatalogResourceKind.category,
      ).value,
      '"mc-v1.$digest"',
    );
    expect(
      StrongCatalogEtag.parse(
        '"m-v1.$digest"',
        CatalogResourceKind.material,
      ).value,
      '"m-v1.$digest"',
    );
  });

  test(
    'rejects weak wildcard multiple unquoted malformed and wrong-kind ETags',
    () {
      for (final value in [
        'W/"m-v1.$digest"',
        '*',
        '"m-v1.$digest","m-v1.$digest"',
        'm-v1.$digest',
        '"m-v1.short"',
        '"mc-v1.$digest"',
      ]) {
        expect(
          () => StrongCatalogEtag.parse(value, CatalogResourceKind.material),
          throwsFormatException,
          reason: value,
        );
      }
    },
  );
}
