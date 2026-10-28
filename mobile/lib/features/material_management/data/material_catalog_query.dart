enum CatalogSortDirection { asc, desc }

enum CategorySort { name }

enum MaterialSort { name, categoryName }

final class CategoryQuery {
  CategoryQuery({
    this.search,
    this.page = 1,
    this.pageSize = 25,
    this.sort = CategorySort.name,
    this.direction = CatalogSortDirection.asc,
  }) {
    _validatePage(page, pageSize);
  }

  final String? search;
  final int page;
  final int pageSize;
  final CategorySort sort;
  final CatalogSortDirection direction;

  Map<String, String> toQueryParameters() => {
    'search': ?search,
    'page': '$page',
    'pageSize': '$pageSize',
    'sort': sort.name,
    'direction': direction.name,
  };
}

final class MaterialQuery {
  MaterialQuery({
    this.search,
    String? materialCategoryId,
    this.page = 1,
    this.pageSize = 25,
    this.sort = MaterialSort.name,
    this.direction = CatalogSortDirection.asc,
  }) : materialCategoryId = materialCategoryId == null
           ? null
           : _normalizeFilterId(materialCategoryId) {
    _validatePage(page, pageSize);
  }

  final String? search;
  final String? materialCategoryId;
  final int page;
  final int pageSize;
  final MaterialSort sort;
  final CatalogSortDirection direction;

  Map<String, String> toQueryParameters() => {
    'search': ?search,
    'materialCategoryId': ?materialCategoryId,
    'page': '$page',
    'pageSize': '$pageSize',
    'sort': sort.name,
    'direction': direction.name,
  };
}

void _validatePage(int page, int pageSize) {
  if (page < 1) throw ArgumentError.value(page, 'page', 'Must be at least 1.');
  if (pageSize < 1 || pageSize > 100) {
    throw ArgumentError.value(
      pageSize,
      'pageSize',
      'Must be between 1 and 100.',
    );
  }
  if ((page - 1) * pageSize > 0x7fffffff) {
    throw ArgumentError.value(page, 'page', 'The requested page is too large.');
  }
}

String _normalizeFilterId(String value) {
  final pattern = RegExp(
    r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$',
  );
  if (!pattern.hasMatch(value) ||
      value == '00000000-0000-0000-0000-000000000000') {
    throw ArgumentError.value(
      value,
      'materialCategoryId',
      'A non-empty UUID is required.',
    );
  }
  return value.toLowerCase();
}
