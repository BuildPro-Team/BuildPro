import '../../authentication/data/auth_models.dart';
import '../../material_management/data/material_catalog_models.dart';

bool canManageSupplierCatalog(CurrentSession session) =>
    session.organizationId != null && session.roles.contains('SUPPLIER');

bool canDiscoverSuppliers(CurrentSession session) =>
    session.organizationId != null &&
    session.roles.contains('PROCUREMENT_OFFICER');

enum SupplierAvailability {
  available('AVAILABLE', 'Available'),
  unavailable('UNAVAILABLE', 'Unavailable');

  const SupplierAvailability(this.code, this.label);
  final String code;
  final String label;

  static SupplierAvailability? parse(Map<String, Object?> data) =>
      switch (data['availabilityStatus']) {
        'AVAILABLE' => available,
        'UNAVAILABLE' => unavailable,
        null when data.containsKey('availabilityStatus') => null,
        _ => throw const FormatException('Invalid availability.'),
      };
}

final class OwnSupplier {
  const OwnSupplier(this.id, this.name, this.active);
  factory OwnSupplier.fromJson(Object? value) {
    final json = requireJsonObject(value);
    final active = switch (json['status']) {
      'ACTIVE' => true,
      'INACTIVE' => false,
      _ => throw const FormatException('Invalid supplier status.'),
    };
    return OwnSupplier(
      requireUuid(json, 'supplierId'),
      requireString(json, 'companyName'),
      active,
    );
  }
  final String id;
  final String name;
  final bool active;
}

final class OwnSupplierListing {
  const OwnSupplierListing({
    required this.id,
    required this.materialId,
    required this.sku,
    required this.availability,
    required this.description,
  });
  factory OwnSupplierListing.fromJson(Object? value) {
    final json = requireJsonObject(value);
    return OwnSupplierListing(
      id: requireUuid(json, 'supplierMaterialId'),
      materialId: requireUuid(json, 'materialId'),
      sku: _nullableText(json, 'supplierProductCode'),
      availability: SupplierAvailability.parse(json),
      description: _nullableText(json, 'productDescription'),
    );
  }
  final String id;
  final String materialId;
  final String? sku;
  final SupplierAvailability? availability;
  final String? description;
}

final class BuyerSupplier {
  const BuyerSupplier(this.id, this.name);
  factory BuyerSupplier.fromJson(Object? value) {
    final json = requireJsonObject(value);
    return BuyerSupplier(
      requireUuid(json, 'supplierId'),
      requireString(json, 'companyName'),
    );
  }
  final String id;
  final String name;
}

final class BuyerSupplierMaterial {
  const BuyerSupplierMaterial({
    required this.materialId,
    required this.categoryId,
    required this.categoryName,
    required this.name,
    required this.unit,
    required this.availability,
  });
  factory BuyerSupplierMaterial.fromJson(Object? value) {
    final json = requireJsonObject(value);
    return BuyerSupplierMaterial(
      materialId: requireUuid(json, 'materialId'),
      categoryId: requireUuid(json, 'materialCategoryId'),
      categoryName: requireString(json, 'materialCategoryName'),
      name: requireString(json, 'name'),
      unit: requireString(json, 'defaultUnit'),
      availability: SupplierAvailability.parse(json),
    );
  }
  final String materialId;
  final String categoryId;
  final String categoryName;
  final String name;
  final String unit;
  final SupplierAvailability? availability;
}

String? _nullableText(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is String) return value;
  if (value == null && json.containsKey(key)) return null;
  throw const FormatException('Invalid supplier text.');
}

final class SupplierRevision {
  SupplierRevision(this.path, String? tag)
    : etag = tag != null && _strong.hasMatch(tag)
          ? tag
          : throw const FormatException('Invalid supplier ETag.');
  static final _strong = RegExp(
    r'^"sc-v1\.[A-Za-z0-9_-]{42}[AEIMQUYcgkosw048]"$',
  );
  final String path;
  final String etag;
  String parentToken() => etag.substring(1, etag.length - 1);
}

final class VersionedSupplier<T> {
  const VersionedSupplier(this.resource, this.revision);
  final T resource;
  final SupplierRevision revision;
}

typedef CatalogChoice = ({String id, String name});
typedef NamedSupplierListing = ({
  OwnSupplierListing listing,
  String materialName,
});
