enum CatalogResourceKind { category, material }

final class StrongCatalogEtag {
  const StrongCatalogEtag._(this.value, this.kind);

  final String value;
  final CatalogResourceKind kind;

  static final RegExp _category = RegExp(r'^"mc-v1\.[A-Za-z0-9_-]{43}"$');
  static final RegExp _material = RegExp(r'^"m-v1\.[A-Za-z0-9_-]{43}"$');

  static StrongCatalogEtag parse(String? value, CatalogResourceKind kind) {
    final pattern = kind == CatalogResourceKind.category
        ? _category
        : _material;
    if (value == null ||
        value.startsWith('W/') ||
        value == '*' ||
        value.contains(',') ||
        !pattern.hasMatch(value)) {
      throw const FormatException('A valid strong catalog ETag is required.');
    }
    return StrongCatalogEtag._(value, kind);
  }

  @override
  bool operator ==(Object other) =>
      other is StrongCatalogEtag && other.value == value && other.kind == kind;

  @override
  int get hashCode => Object.hash(value, kind);

  @override
  String toString() => 'StrongCatalogEtag(${kind.name})';
}
