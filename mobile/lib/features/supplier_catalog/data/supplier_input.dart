import '../../material_management/application/material_catalog_validation.dart';
import '../../material_management/data/material_catalog_models.dart';
import 'supplier_models.dart';

final class SupplierInputError implements Exception {
  const SupplierInputError(this.field, this.message);
  final String field;
  final String message;
  @override
  String toString() => 'Supplier input is invalid.';
}

abstract final class SupplierInput {
  static String name(String value) =>
      _text(value, 'companyName', 200) ??
      (throw const SupplierInputError(
        'companyName',
        'A display name is required.',
      ));

  static String? search(String? value) => _text(value, 'search', 200);
  static String? sku(String? value) => _text(value, 'supplierProductCode', 64);
  static String? description(String? value) =>
      _text(value, 'productDescription', 2000, allowDescriptionControls: true);

  static String id(String? value, String field) {
    try {
      return normalizeUuid(value ?? '');
    } on FormatException {
      throw SupplierInputError(field, 'Choose a valid item.');
    }
  }

  static Map<String, Object?> listing(
    Map<String, Object?> draft, {
    OwnSupplierListing? original,
  }) {
    final normalized = <String, Object?>{};
    if (draft.containsKey('supplierProductCode')) {
      final value = sku(draft['supplierProductCode'] as String?);
      if (original == null || original.sku != value) {
        normalized['supplierProductCode'] = value;
      }
    }
    if (draft.containsKey('productDescription')) {
      final value = description(draft['productDescription'] as String?);
      if (original == null || original.description != value) {
        normalized['productDescription'] = value;
      }
    }
    if (draft.containsKey('availabilityStatus')) {
      final value = draft['availabilityStatus'];
      if (value != null && value != 'AVAILABLE' && value != 'UNAVAILABLE') {
        throw const SupplierInputError(
          'availabilityStatus',
          'Choose an availability option.',
        );
      }
      if (original == null || original.availability?.code != value) {
        normalized['availabilityStatus'] = value;
      }
    }
    return normalized;
  }

  static String? _text(
    String? value,
    String field,
    int maximum, {
    bool allowDescriptionControls = false,
  }) {
    if (value == null) return null;
    final String? normalized;
    try {
      // Applies the shared boundary whitespace set and UTF-16 checks.
      normalized = MaterialCatalogValidation.specification(value);
    } on CatalogValidationException {
      throw SupplierInputError(
        field,
        'Enter valid Unicode text within $maximum characters.',
      );
    }
    for (final scalar in value.runes) {
      if ((scalar <= 0x1f || (scalar >= 0x7f && scalar <= 0x9f)) &&
          !(allowDescriptionControls && (scalar == 9 || scalar == 10))) {
        throw SupplierInputError(
          field,
          'Control characters are not allowed in this field.',
        );
      }
    }
    if (normalized != null && normalized.runes.length > maximum) {
      throw SupplierInputError(field, 'Use at most $maximum characters.');
    }
    return normalized;
  }
}

final class SupplierQuery {
  const SupplierQuery({
    this.search,
    this.materialId,
    this.categoryId,
    this.availability,
    this.page = 1,
    this.pageSize = 25,
  });

  final String? search;
  final String? materialId;
  final String? categoryId;
  // The filter can also be UNSPECIFIED, which selects a null listing status.
  final String? availability;
  final int page;
  final int pageSize;

  SupplierQuery withPage(int value) => SupplierQuery(
    search: search,
    materialId: materialId,
    categoryId: categoryId,
    availability: availability,
    page: value,
    pageSize: pageSize,
  );

  Map<String, String> parameters() {
    if (page < 1 || page > 10000 || pageSize < 1 || pageSize > 100) {
      throw const SupplierInputError(
        'page',
        'The requested page is out of range.',
      );
    }
    if (availability != null &&
        !const {
          'AVAILABLE',
          'UNAVAILABLE',
          'UNSPECIFIED',
        }.contains(availability)) {
      throw const SupplierInputError(
        'availabilityStatus',
        'Choose an availability filter.',
      );
    }
    return {
      'search': ?SupplierInput.search(search),
      if (materialId != null)
        'materialId': SupplierInput.id(materialId, 'materialId'),
      if (categoryId != null)
        'materialCategoryId': SupplierInput.id(
          categoryId,
          'materialCategoryId',
        ),
      'availabilityStatus': ?availability,
      'page': '$page',
      'pageSize': '$pageSize',
    };
  }
}
