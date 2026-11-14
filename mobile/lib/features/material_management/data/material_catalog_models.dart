import 'material_catalog_etag.dart';

abstract interface class CatalogResource {
  String get resourceId;
  CatalogResourceKind get resourceKind;
}

final class MaterialCategoryDto implements CatalogResource {
  const MaterialCategoryDto({
    required this.materialCategoryId,
    required this.name,
  });

  factory MaterialCategoryDto.fromJson(Object? value) {
    final json = requireJsonObject(value);
    return MaterialCategoryDto(
      materialCategoryId: requireUuid(json, 'materialCategoryId'),
      name: requireString(json, 'name'),
    );
  }

  final String materialCategoryId;
  final String name;

  @override
  String get resourceId => materialCategoryId;

  @override
  CatalogResourceKind get resourceKind => CatalogResourceKind.category;
}

final class MaterialDto implements CatalogResource {
  const MaterialDto({
    required this.materialId,
    required this.materialCategoryId,
    required this.materialCategoryName,
    required this.name,
    required this.defaultUnit,
    required this.specification,
  });

  factory MaterialDto.fromJson(Object? value) {
    final json = requireJsonObject(value);
    if (!json.containsKey('specification')) {
      throw const FormatException('Missing specification.');
    }
    final specification = json['specification'];
    if (specification != null && specification is! String) {
      throw const FormatException('Invalid specification.');
    }
    return MaterialDto(
      materialId: requireUuid(json, 'materialId'),
      materialCategoryId: requireUuid(json, 'materialCategoryId'),
      materialCategoryName: requireString(json, 'materialCategoryName'),
      name: requireString(json, 'name'),
      defaultUnit: requireString(json, 'defaultUnit'),
      specification: specification as String?,
    );
  }

  final String materialId;
  final String materialCategoryId;
  final String materialCategoryName;
  final String name;
  final String defaultUnit;
  final String? specification;

  @override
  String get resourceId => materialId;

  @override
  CatalogResourceKind get resourceKind => CatalogResourceKind.material;
}

final class PageMetadata {
  PageMetadata({
    required this.number,
    required this.size,
    required this.totalItems,
    required this.totalPages,
  }) {
    if (number < 1 ||
        size < 1 ||
        size > 100 ||
        totalItems < 0 ||
        totalPages < 0) {
      throw const FormatException('Invalid page metadata.');
    }
  }

  factory PageMetadata.fromJson(Object? value) {
    final json = requireJsonObject(value);
    return PageMetadata(
      number: requireInt(json, 'number'),
      size: requireInt(json, 'size'),
      totalItems: requireInt(json, 'totalItems'),
      totalPages: requireInt(json, 'totalPages'),
    );
  }

  final int number;
  final int size;
  final int totalItems;
  final int totalPages;
}

final class CatalogPage<T> {
  const CatalogPage({required this.data, required this.page});

  factory CatalogPage.fromJson(
    Object? value,
    T Function(Object? value) parseItem,
  ) {
    final json = requireJsonObject(value);
    final data = json['data'];
    if (data is! List) throw const FormatException('Invalid page data.');
    return CatalogPage<T>(
      data: List.unmodifiable(data.map((item) => parseItem(item))),
      page: PageMetadata.fromJson(json['page']),
    );
  }

  final List<T> data;
  final PageMetadata page;
}

final class VersionedResource<T extends CatalogResource> {
  VersionedResource({required this.value, required this.etag}) {
    if (value.resourceKind != etag.kind) {
      throw ArgumentError('The ETag does not match the resource type.');
    }
  }

  final T value;
  final StrongCatalogEtag etag;
}

final class CreateCategoryInput {
  const CreateCategoryInput({required this.name});
  final String name;
  Map<String, Object?> toJson() => {'name': name};
}

final class CreateMaterialInput {
  CreateMaterialInput({
    required String materialCategoryId,
    required this.name,
    required this.defaultUnit,
    required this.specification,
  }) : materialCategoryId = normalizeUuid(materialCategoryId);

  final String materialCategoryId;
  final String name;
  final String defaultUnit;
  final String? specification;

  Map<String, Object?> toJson() => {
    'materialCategoryId': materialCategoryId,
    'name': name,
    'defaultUnit': defaultUnit,
    'specification': specification,
  };
}

Map<String, Object?> requireJsonObject(Object? value) {
  if (value is! Map) throw const FormatException('Expected a JSON object.');
  final result = <String, Object?>{};
  for (final entry in value.entries) {
    if (entry.key is! String) {
      throw const FormatException('Expected string JSON keys.');
    }
    result[entry.key as String] = entry.value;
  }
  return result;
}

String requireString(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is! String || value.isEmpty) throw FormatException('Invalid $key.');
  return value;
}

int requireInt(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is! int) throw FormatException('Invalid $key.');
  return value;
}

String requireUuid(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is! String) throw FormatException('Invalid $key.');
  return normalizeUuid(value);
}

final RegExp _uuid = RegExp(
  r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$',
);

String normalizeUuid(String value) {
  if (!_uuid.hasMatch(value) ||
      value == '00000000-0000-0000-0000-000000000000') {
    throw const FormatException('A non-empty UUID is required.');
  }
  return value.toLowerCase();
}
