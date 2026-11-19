import '../../authentication/data/authenticated_transport.dart';
import '../../material_management/data/material_catalog_models.dart';
import 'supplier_input.dart';
import 'supplier_models.dart';

final class SupplierCatalogApi {
  const SupplierCatalogApi(this._request);
  final AuthenticatedRequest _request;
  static const _root = '/suppliers';
  static const _me = '$_root/me';
  static const _listings = '$_me/materials';

  Future<VersionedSupplier<OwnSupplier>?> profile(
    RequestCancellation cancel,
  ) async {
    try {
      return await _profile(cancel);
    } on ResourceFailure catch (error) {
      if (error.status == 404) return null;
      rethrow;
    }
  }

  Future<VersionedSupplier<OwnSupplier>> createProfile(
    String name,
    RequestCancellation cancel,
  ) => _profile(
    cancel,
    method: 'POST',
    body: {'companyName': SupplierInput.name(name)},
  );

  Future<VersionedSupplier<OwnSupplier>> renameProfile(
    String name,
    SupplierRevision revision,
    RequestCancellation cancel,
  ) => _profile(
    cancel,
    method: 'PATCH',
    body: {'companyName': SupplierInput.name(name)},
    ifMatch: _checkedRevision(_me, revision).etag,
  );

  Future<VersionedSupplier<OwnSupplier>> setActive(
    bool active,
    SupplierRevision revision,
    RequestCancellation cancel,
  ) => _profile(
    cancel,
    path: active ? '$_me/activate' : '$_me/deactivate',
    method: 'POST',
    body: {
      'expectedSupplierRevision': _checkedRevision(_me, revision).parentToken(),
    },
  );

  Future<VersionedSupplier<OwnSupplier>> _profile(
    RequestCancellation cancel, {
    String path = _me,
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
  }) => _call(
    path,
    cancel,
    (response) => VersionedSupplier(
      OwnSupplier.fromJson(response.data),
      SupplierRevision(_me, response.etag),
    ),
    method: method,
    body: body,
    ifMatch: ifMatch,
  );

  Future<CatalogPage<OwnSupplierListing>> listings(
    SupplierQuery query,
    RequestCancellation cancel,
  ) => _page(_listings, query, cancel, OwnSupplierListing.fromJson);

  Future<VersionedSupplier<OwnSupplierListing>> listing(
    String id,
    RequestCancellation cancel,
  ) {
    final canonical = SupplierInput.id(id, 'supplierMaterialId');
    return _call(
      '$_listings/$canonical',
      cancel,
      (response) => _listing(response, expectedId: canonical),
    );
  }

  Future<VersionedSupplier<OwnSupplierListing>> createListing(
    String? material,
    Map<String, Object?> draft,
    RequestCancellation cancel,
  ) {
    final materialId = SupplierInput.id(material, 'materialId');
    return _call(
      _listings,
      cancel,
      (response) {
        final created = _listing(response);
        if (created.resource.materialId != materialId) {
          throw const FormatException('Unexpected material.');
        }
        return created;
      },
      method: 'POST',
      body: {'materialId': materialId, ...SupplierInput.listing(draft)},
    );
  }

  Future<VersionedSupplier<OwnSupplierListing>> editListing(
    String id,
    Map<String, Object?> draft,
    VersionedSupplier<OwnSupplierListing> current,
    RequestCancellation cancel,
  ) {
    final canonical = SupplierInput.id(id, 'supplierMaterialId');
    final path = '$_listings/$canonical';
    final tag = _checkedRevision(path, current.revision).etag;
    final body = SupplierInput.listing(draft, original: current.resource);
    if (body.isEmpty) {
      throw const SupplierInputError(
        'listing',
        'There are no changes to save.',
      );
    }
    return _call(
      path,
      cancel,
      (response) => _listing(response, expectedId: canonical),
      method: 'PATCH',
      body: body,
      ifMatch: tag,
    );
  }

  VersionedSupplier<OwnSupplierListing> _listing(
    ResourceResponse response, {
    String? expectedId,
  }) {
    final listing = OwnSupplierListing.fromJson(response.data);
    if (expectedId != null && listing.id != expectedId) {
      throw const FormatException('Unexpected listing.');
    }
    return VersionedSupplier(
      listing,
      SupplierRevision('$_listings/${listing.id}', response.etag),
    );
  }

  Future<CatalogPage<BuyerSupplier>> directory(
    SupplierQuery query,
    RequestCancellation cancel,
  ) => _page(_root, query, cancel, BuyerSupplier.fromJson);

  Future<BuyerSupplier> buyerProfile(String id, RequestCancellation cancel) {
    final canonical = SupplierInput.id(id, 'supplierId');
    return _call('$_root/$canonical', cancel, (response) {
      final profile = BuyerSupplier.fromJson(response.data);
      if (profile.id != canonical) {
        throw const FormatException('Unexpected supplier.');
      }
      return profile;
    });
  }

  Future<CatalogPage<BuyerSupplierMaterial>> buyerMaterials(
    String id,
    SupplierQuery query,
    RequestCancellation cancel,
  ) => _page(
    '$_root/${SupplierInput.id(id, 'supplierId')}/materials',
    query,
    cancel,
    BuyerSupplierMaterial.fromJson,
  );

  Future<CatalogPage<T>> _page<T>(
    String path,
    SupplierQuery query,
    RequestCancellation cancel,
    T Function(Object?) parse,
  ) => _call(
    Uri(path: path, queryParameters: query.parameters()).toString(),
    cancel,
    (response) {
      final result = CatalogPage<T>.fromJson(response.data, parse);
      if (result.page.number > 10000 || result.data.length > result.page.size) {
        throw const FormatException('Invalid supplier page.');
      }
      return result;
    },
  );

  Future<T> _call<T>(
    String path,
    RequestCancellation cancel,
    T Function(ResourceResponse) parse, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
  }) async {
    cancel.check();
    final response = await _request(
      path,
      method: method,
      body: body,
      ifMatch: ifMatch,
      cancellation: cancel,
    );
    cancel.check();
    try {
      return parse(response);
    } on FormatException {
      throw const ResourceFailure(code: 'INVALID_RESPONSE');
    }
  }

  SupplierRevision _checkedRevision(String path, SupplierRevision revision) {
    if (revision.path != path) {
      throw const SupplierInputError(
        'revision',
        'Reload this resource before saving.',
      );
    }
    return revision;
  }
}
