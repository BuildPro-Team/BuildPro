import 'catalog_transport.dart';
import 'material_catalog_etag.dart';
import 'material_catalog_failure.dart';
import 'material_catalog_models.dart';
import 'material_catalog_patch.dart';
import 'material_catalog_query.dart';

abstract interface class MaterialCatalogApi {
  Future<CatalogPage<MaterialCategoryDto>> getCategories(
    CategoryQuery query,
    CatalogCancellation cancellation,
  );

  Future<VersionedResource<MaterialCategoryDto>> getCategory(
    String categoryId,
    CatalogCancellation cancellation,
  );

  Future<VersionedResource<MaterialCategoryDto>> createCategory(
    CreateCategoryInput input,
    CatalogCancellation cancellation,
  );

  Future<VersionedResource<MaterialCategoryDto>> patchCategory(
    String categoryId,
    VersionedResource<MaterialCategoryDto> current,
    CategoryPatch patch,
    CatalogCancellation cancellation,
  );

  Future<CatalogPage<MaterialDto>> getMaterials(
    MaterialQuery query,
    CatalogCancellation cancellation,
  );

  Future<VersionedResource<MaterialDto>> getMaterial(
    String materialId,
    CatalogCancellation cancellation,
  );

  Future<VersionedResource<MaterialDto>> createMaterial(
    CreateMaterialInput input,
    CatalogCancellation cancellation,
  );

  Future<VersionedResource<MaterialDto>> patchMaterial(
    String materialId,
    VersionedResource<MaterialDto> current,
    MaterialPatch patch,
    CatalogCancellation cancellation,
  );
}

final class HttpMaterialCatalogApi implements MaterialCatalogApi {
  const HttpMaterialCatalogApi(this._transport);

  final CatalogTransport _transport;

  @override
  Future<CatalogPage<MaterialCategoryDto>> getCategories(
    CategoryQuery query,
    CatalogCancellation cancellation,
  ) async {
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.get,
        path: '/api/v1/material-categories',
        query: query.toQueryParameters(),
      ),
      expectedStatus: 200,
      cancellation: cancellation,
    );
    return _parse(
      () => CatalogPage.fromJson(response.json, MaterialCategoryDto.fromJson),
    );
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> getCategory(
    String categoryId,
    CatalogCancellation cancellation,
  ) async {
    final id = normalizeUuid(categoryId);
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.get,
        path: '/api/v1/material-categories/$id',
      ),
      expectedStatus: 200,
      cancellation: cancellation,
    );
    return _versionedCategory(response, expectedId: id);
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> createCategory(
    CreateCategoryInput input,
    CatalogCancellation cancellation,
  ) async {
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.post,
        path: '/api/v1/material-categories',
        jsonBody: input.toJson(),
      ),
      expectedStatus: 201,
      cancellation: cancellation,
    );
    return _versionedCategory(response);
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> patchCategory(
    String categoryId,
    VersionedResource<MaterialCategoryDto> current,
    CategoryPatch patch,
    CatalogCancellation cancellation,
  ) async {
    final id = normalizeUuid(categoryId);
    _requireCurrent(id, current);
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.patch,
        path: '/api/v1/material-categories/$id',
        jsonBody: patch.toJson(),
        ifMatch: current.etag.value,
      ),
      expectedStatus: 200,
      cancellation: cancellation,
    );
    return _versionedCategory(response, expectedId: id);
  }

  @override
  Future<CatalogPage<MaterialDto>> getMaterials(
    MaterialQuery query,
    CatalogCancellation cancellation,
  ) async {
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.get,
        path: '/api/v1/materials',
        query: query.toQueryParameters(),
      ),
      expectedStatus: 200,
      cancellation: cancellation,
    );
    return _parse(
      () => CatalogPage.fromJson(response.json, MaterialDto.fromJson),
    );
  }

  @override
  Future<VersionedResource<MaterialDto>> getMaterial(
    String materialId,
    CatalogCancellation cancellation,
  ) async {
    final id = normalizeUuid(materialId);
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.get,
        path: '/api/v1/materials/$id',
      ),
      expectedStatus: 200,
      cancellation: cancellation,
    );
    return _versionedMaterial(response, expectedId: id);
  }

  @override
  Future<VersionedResource<MaterialDto>> createMaterial(
    CreateMaterialInput input,
    CatalogCancellation cancellation,
  ) async {
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.post,
        path: '/api/v1/materials',
        jsonBody: input.toJson(),
      ),
      expectedStatus: 201,
      cancellation: cancellation,
    );
    return _versionedMaterial(response);
  }

  @override
  Future<VersionedResource<MaterialDto>> patchMaterial(
    String materialId,
    VersionedResource<MaterialDto> current,
    MaterialPatch patch,
    CatalogCancellation cancellation,
  ) async {
    final id = normalizeUuid(materialId);
    _requireCurrent(id, current);
    final response = await _send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.patch,
        path: '/api/v1/materials/$id',
        jsonBody: patch.toJson(),
        ifMatch: current.etag.value,
      ),
      expectedStatus: 200,
      cancellation: cancellation,
    );
    return _versionedMaterial(response, expectedId: id);
  }

  Future<CatalogTransportResponse> _send(
    CatalogTransportRequest request, {
    required int expectedStatus,
    required CatalogCancellation cancellation,
  }) async {
    if (cancellation.isCancelled) throw _cancelled();
    final isWrite = request.method != CatalogHttpMethod.get;
    try {
      final response = await _transport.send(
        request,
        cancellation: cancellation,
      );
      if (cancellation.isCancelled) throw _cancelled();
      if (response.statusCode == expectedStatus) return response;
      if (response.statusCode >= 200 && response.statusCode < 300) {
        throw const MaterialCatalogFailure(
          kind: MaterialCatalogFailureKind.invalidResponse,
          code: 'CATALOG_INVALID_RESPONSE',
        );
      }
      throw _httpFailure(response);
    } on MaterialCatalogFailure {
      rethrow;
    } on CatalogRequestCancelled {
      throw _cancelled();
    } on CatalogTransportException catch (failure) {
      throw MaterialCatalogFailure(
        kind: failure.kind == CatalogTransportErrorKind.timeout
            ? MaterialCatalogFailureKind.timeout
            : MaterialCatalogFailureKind.unavailable,
        code: failure.kind == CatalogTransportErrorKind.timeout
            ? 'CATALOG_TIMEOUT'
            : 'CATALOG_UNAVAILABLE',
        writeOutcomeMayBeUnknown: isWrite,
      );
    } catch (_) {
      throw MaterialCatalogFailure(
        kind: MaterialCatalogFailureKind.unavailable,
        code: 'CATALOG_UNAVAILABLE',
        writeOutcomeMayBeUnknown: isWrite,
      );
    }
  }

  VersionedResource<MaterialCategoryDto> _versionedCategory(
    CatalogTransportResponse response, {
    String? expectedId,
  }) => _parse(() {
    final value = MaterialCategoryDto.fromJson(response.json);
    if (expectedId != null && value.materialCategoryId != expectedId) {
      throw const FormatException('Unexpected category identity.');
    }
    return VersionedResource(
      value: value,
      etag: StrongCatalogEtag.parse(
        response.etag,
        CatalogResourceKind.category,
      ),
    );
  });

  VersionedResource<MaterialDto> _versionedMaterial(
    CatalogTransportResponse response, {
    String? expectedId,
  }) => _parse(() {
    final value = MaterialDto.fromJson(response.json);
    if (expectedId != null && value.materialId != expectedId) {
      throw const FormatException('Unexpected material identity.');
    }
    return VersionedResource(
      value: value,
      etag: StrongCatalogEtag.parse(
        response.etag,
        CatalogResourceKind.material,
      ),
    );
  });

  T _parse<T>(T Function() parse) {
    try {
      return parse();
    } on MaterialCatalogFailure {
      rethrow;
    } catch (_) {
      throw const MaterialCatalogFailure(
        kind: MaterialCatalogFailureKind.invalidResponse,
        code: 'CATALOG_INVALID_RESPONSE',
      );
    }
  }

  void _requireCurrent<T extends CatalogResource>(
    String targetId,
    VersionedResource<T> current,
  ) {
    if (current.value.resourceId != targetId) {
      throw ArgumentError('The versioned resource does not match the target.');
    }
  }

  MaterialCatalogFailure _httpFailure(CatalogTransportResponse response) {
    final status = response.statusCode;
    var body = const <String, Object?>{};
    try {
      if (response.json is Map) body = requireJsonObject(response.json);
    } catch (_) {
      // Malformed error payloads never escape the sanitized status mapping.
    }
    final rawCode = body['code'];
    final code = rawCode is String && _knownCodes.contains(rawCode)
        ? rawCode
        : _defaultCode(status);
    return MaterialCatalogFailure(
      kind: _kind(status),
      code: code,
      status: status,
      fieldErrors: _safeFieldErrors(body['errors']),
    );
  }

  Map<String, List<String>> _safeFieldErrors(Object? value) {
    if (value is! Map) return const {};
    final result = <String, List<String>>{};
    for (final field in _allowedFields) {
      if (value.containsKey(field) && value[field] is List) {
        result[field] = const ['The supplied value is invalid.'];
      }
    }
    return Map.unmodifiable(result);
  }

  MaterialCatalogFailureKind _kind(int status) => switch (status) {
    400 => MaterialCatalogFailureKind.invalidRequest,
    401 => MaterialCatalogFailureKind.unauthorized,
    403 => MaterialCatalogFailureKind.forbidden,
    404 => MaterialCatalogFailureKind.notFound,
    409 => MaterialCatalogFailureKind.conflict,
    412 => MaterialCatalogFailureKind.preconditionFailed,
    413 => MaterialCatalogFailureKind.payloadTooLarge,
    415 => MaterialCatalogFailureKind.unsupportedMediaType,
    422 => MaterialCatalogFailureKind.validation,
    428 => MaterialCatalogFailureKind.preconditionRequired,
    503 => MaterialCatalogFailureKind.unavailable,
    _ => MaterialCatalogFailureKind.unavailable,
  };

  String _defaultCode(int status) => switch (status) {
    400 => 'CATALOG_INVALID_REQUEST',
    401 => 'AUTH_REQUIRED',
    403 => 'ACCESS_DENIED',
    404 => 'CATALOG_RESOURCE_NOT_FOUND',
    409 => 'CATALOG_CONFLICT',
    412 => 'CATALOG_PRECONDITION_FAILED',
    413 => 'CATALOG_PAYLOAD_TOO_LARGE',
    415 => 'CATALOG_UNSUPPORTED_MEDIA_TYPE',
    422 => 'CATALOG_VALIDATION_FAILED',
    428 => 'CATALOG_PRECONDITION_REQUIRED',
    _ => 'CATALOG_UNAVAILABLE',
  };

  MaterialCatalogFailure _cancelled() => const MaterialCatalogFailure(
    kind: MaterialCatalogFailureKind.cancelled,
    code: 'CATALOG_CANCELLED',
  );

  static const _allowedFields = {
    'request',
    'categoryId',
    'materialId',
    'materialCategoryId',
    'name',
    'defaultUnit',
    'specification',
    'search',
    'page',
    'pageSize',
    'sort',
    'direction',
    'If-Match',
  };

  static const _knownCodes = {
    'CATALOG_INVALID_REQUEST',
    'CATALOG_UNSUPPORTED_MEDIA_TYPE',
    'CATALOG_VALIDATION_FAILED',
    'ACCESS_DENIED',
    'CATALOG_RESOURCE_NOT_FOUND',
    'CATALOG_CATEGORY_INVALID',
    'MATERIAL_CATEGORY_NAME_CONFLICT',
    'MATERIAL_NAME_CONFLICT',
    'CATALOG_UNAVAILABLE',
    'CATALOG_PRECONDITION_REQUIRED',
    'CATALOG_PRECONDITION_FAILED',
    'MATERIAL_REFERENCED_IMMUTABLE',
    'MATERIAL_CATEGORY_REFERENCED_IMMUTABLE',
  };
}
