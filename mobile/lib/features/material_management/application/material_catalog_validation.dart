final class CatalogValidationException implements Exception {
  const CatalogValidationException(this.field, this.message);

  final String field;
  final String message;

  @override
  String toString() => 'Catalog validation failed for $field.';
}

abstract final class MaterialCatalogValidation {
  static String categoryName(String value) =>
      _requiredText(value, field: 'name', maximumScalars: 100);

  static String materialName(String value) =>
      _requiredText(value, field: 'name', maximumScalars: 200);

  static String defaultUnit(String value) {
    _validUnicode(value, 'defaultUnit');
    for (final scalar in value.runes) {
      if (scalar <= 0x1f || (scalar >= 0x7f && scalar <= 0x9f)) {
        throw const CatalogValidationException(
          'defaultUnit',
          'Control characters are not allowed.',
        );
      }
    }
    return _requiredText(value, field: 'defaultUnit', maximumScalars: 32);
  }

  static String? specification(String? value) {
    if (value == null) return null;
    _validUnicode(value, 'specification');
    final normalized = _boundaryTrim(value);
    if (normalized.isEmpty) return null;
    _maximum(normalized, 'specification', 2000);
    return normalized;
  }

  static String? categorySearch(String? value) => _search(value, 'search', 100);

  static String? materialSearch(String? value) => _search(value, 'search', 200);

  static String _requiredText(
    String value, {
    required String field,
    required int maximumScalars,
  }) {
    _validUnicode(value, field);
    final normalized = _boundaryTrim(value);
    if (normalized.isEmpty) {
      throw CatalogValidationException(field, 'A value is required.');
    }
    _maximum(normalized, field, maximumScalars);
    return normalized;
  }

  static String? _search(String? value, String field, int maximumScalars) {
    if (value == null) return null;
    _validUnicode(value, field);
    final normalized = _boundaryTrim(value);
    if (normalized.isEmpty) return null;
    _maximum(normalized, field, maximumScalars);
    return normalized;
  }

  static void _maximum(String value, String field, int maximum) {
    if (value.runes.length > maximum) {
      throw CatalogValidationException(
        field,
        'Must not exceed $maximum Unicode scalar values.',
      );
    }
  }

  static void _validUnicode(String value, String field) {
    final units = value.codeUnits;
    for (var index = 0; index < units.length; index++) {
      final unit = units[index];
      if (unit == 0) {
        throw CatalogValidationException(
          field,
          'The null character is not allowed.',
        );
      }
      if (unit >= 0xd800 && unit <= 0xdbff) {
        if (index + 1 >= units.length ||
            units[index + 1] < 0xdc00 ||
            units[index + 1] > 0xdfff) {
          throw CatalogValidationException(
            field,
            'Valid Unicode text is required.',
          );
        }
        index++;
      } else if (unit >= 0xdc00 && unit <= 0xdfff) {
        throw CatalogValidationException(
          field,
          'Valid Unicode text is required.',
        );
      }
    }
  }

  static String _boundaryTrim(String value) {
    final scalars = value.runes.toList(growable: false);
    var start = 0;
    while (start < scalars.length && _boundaryWhitespace(scalars[start])) {
      start++;
    }
    var end = scalars.length;
    while (end > start && _boundaryWhitespace(scalars[end - 1])) {
      end--;
    }
    return String.fromCharCodes(scalars.sublist(start, end));
  }

  static bool _boundaryWhitespace(int scalar) =>
      (scalar >= 0x0009 && scalar <= 0x000d) ||
      scalar == 0x0020 ||
      scalar == 0x0085 ||
      scalar == 0x00a0 ||
      scalar == 0x1680 ||
      (scalar >= 0x2000 && scalar <= 0x200a) ||
      scalar == 0x2028 ||
      scalar == 0x2029 ||
      scalar == 0x202f ||
      scalar == 0x205f ||
      scalar == 0x3000;
}
