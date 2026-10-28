import 'package:buildpro_mobile/features/material_management/data/material_catalog_query.dart';
import 'package:flutter_test/flutter_test.dart';

const categoryId = '11111111-1111-7111-8111-111111111111';

void main() {
  test(
    'category query applies approved defaults and encodes search safely',
    () {
      final query = CategoryQuery(search: 'حديد & إسمنت').toQueryParameters();
      expect(query, {
        'search': 'حديد & إسمنت',
        'page': '1',
        'pageSize': '25',
        'sort': 'name',
        'direction': 'asc',
      });
      final uri = Uri.https('localhost', '/api/v1/material-categories', query);
      expect(uri.query, contains('%26'));
    },
  );

  test(
    'material query exposes only supported categoryName sorting and filter',
    () {
      final query = MaterialQuery(
        materialCategoryId: categoryId.toUpperCase(),
        page: 2,
        pageSize: 100,
        sort: MaterialSort.categoryName,
        direction: CatalogSortDirection.desc,
      ).toQueryParameters();
      expect(query['materialCategoryId'], categoryId);
      expect(query['sort'], 'categoryName');
      expect(query['direction'], 'desc');
    },
  );

  test('pagination and category identifiers reject invalid boundaries', () {
    expect(() => CategoryQuery(page: 0), throwsArgumentError);
    expect(() => CategoryQuery(pageSize: 0), throwsArgumentError);
    expect(() => CategoryQuery(pageSize: 101), throwsArgumentError);
    expect(
      () => MaterialQuery(materialCategoryId: 'invalid'),
      throwsArgumentError,
    );
  });
}
