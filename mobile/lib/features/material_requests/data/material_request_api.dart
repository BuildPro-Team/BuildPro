import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';
import 'material_request_models.dart';

/// Bearer requests go only through the auth owner's [AuthenticatedRequest]; no token is stored here.
class MaterialRequestApi {
  MaterialRequestApi(this._request);
  final AuthenticatedRequest _request;

  String _id(String value) {
    if (!projectIdPattern.hasMatch(value)) {
      throw const MaterialRequestFailure(
        status: 400,
        code: 'MATERIAL_REQUEST_INVALID_REQUEST',
      );
    }
    return value.toLowerCase();
  }

  void _tag(String etag) {
    if (!strongProjectTag(etag, 'mr-v1')) {
      throw const MaterialRequestFailure(
        status: 428,
        code: 'MATERIAL_REQUEST_PRECONDITION_REQUIRED',
      );
    }
  }

  Future<ResourceResponse> _call(
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    RequestCancellation? cancellation,
  }) async {
    try {
      return await _request(
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
    } on RequestCancelled {
      rethrow;
    } on ResourceFailure catch (error) {
      throw MaterialRequestFailure(
        status: error.status,
        code: error.code,
        fields: error.fields,
      );
    } catch (_) {
      throw const MaterialRequestFailure();
    }
  }

  VersionedMaterialRequest _version(
    ResourceResponse response, {
    String? requestId,
    String? projectId,
  }) {
    if (!strongProjectTag(response.etag, 'mr-v1')) {
      invalidMaterialRequestResponse();
    }
    final value = MaterialRequest.fromJson(response.data);
    if (requestId != null && value.id != requestId.toLowerCase() ||
        projectId != null && value.projectId != projectId.toLowerCase()) {
      invalidMaterialRequestResponse();
    }
    return VersionedMaterialRequest(value, response.etag!);
  }

  Future<VersionedMaterialRequest> _write(
    String path,
    String method,
    Map<String, Object?>? body,
    String etag,
    String requestId,
    RequestCancellation cancellation,
  ) async {
    _tag(etag);
    return _version(
      await _call(
        path,
        method: method,
        body: body,
        ifMatch: etag,
        cancellation: cancellation,
      ),
      requestId: requestId,
    );
  }

  Future<ProjectPage<MaterialRequest>> list(
    String projectId,
    RequestCancellation cancellation, {
    int page = 1,
    int pageSize = 25,
    String status = '',
  }) async {
    if (page < 1 ||
        pageSize < 1 ||
        pageSize > 100 ||
        status.isNotEmpty && !materialRequestStatuses.contains(status)) {
      throw const MaterialRequestFailure(
        status: 400,
        code: 'MATERIAL_REQUEST_INVALID_REQUEST',
      );
    }
    final query = Uri(
      queryParameters: {
        'page': '$page',
        'pageSize': '$pageSize',
        if (status.isNotEmpty) 'status': status,
      },
    ).query;
    final response = await _call(
      '/projects/${_id(projectId)}/material-requests?$query',
      cancellation: cancellation,
    );
    try {
      final result = ProjectPage.fromJson(
        response.data,
        MaterialRequest.summaryFromJson,
      );
      if (result.data.any(
        (row) =>
            row.projectId != projectId.toLowerCase() ||
            status.isNotEmpty && row.status != status,
      )) {
        invalidMaterialRequestResponse();
      }
      return result;
    } on MaterialRequestFailure {
      rethrow;
    } on ProjectFailure {
      invalidMaterialRequestResponse();
    }
  }

  Future<VersionedMaterialRequest> detail(
    String requestId,
    RequestCancellation cancellation,
  ) async => _version(
    await _call(
      '/material-requests/${_id(requestId)}',
      cancellation: cancellation,
    ),
    requestId: requestId,
  );

  Future<VersionedMaterialRequest> create(
    String projectId,
    String? requiredDate,
    RequestCancellation cancellation, {
    String? taskId,
  }) async => _version(
    await _call(
      '/projects/${_id(projectId)}/material-requests',
      method: 'POST',
      body: {
        'requiredDate': requiredDate,
        if (taskId != null) 'taskId': _id(taskId),
      },
      cancellation: cancellation,
    ),
    projectId: projectId,
  );

  Future<VersionedMaterialRequest> updateRequiredDate(
    String requestId,
    String? requiredDate,
    String etag,
    RequestCancellation cancellation,
  ) => _write(
    '/material-requests/${_id(requestId)}',
    'PATCH',
    {'requiredDate': requiredDate},
    etag,
    requestId,
    cancellation,
  );

  Future<VersionedMaterialRequest> updateTask(
    String requestId,
    String? taskId,
    String etag,
    RequestCancellation cancellation,
  ) => _write(
    '/material-requests/${_id(requestId)}',
    'PATCH',
    {'taskId': taskId == null ? null : _id(taskId)},
    etag,
    requestId,
    cancellation,
  );

  Future<VersionedMaterialRequest> addItem(
    String requestId, {
    required String materialId,
    required String requestedQuantity,
    required String? specification,
    required String etag,
    required RequestCancellation cancellation,
  }) => _write(
    '/material-requests/${_id(requestId)}/items',
    'POST',
    {
      'materialId': _id(materialId),
      'requestedQuantity': requestedQuantity,
      'specification': specification,
    },
    etag,
    requestId,
    cancellation,
  );

  /// Only present keys are sent: an omitted field is unchanged, `null` clears.
  Future<VersionedMaterialRequest> changeItem(
    String requestId,
    String itemId,
    Map<String, Object?> changes,
    String etag,
    RequestCancellation cancellation,
  ) {
    if (changes.isEmpty ||
        changes.keys.any(
          (key) => !const ['requestedQuantity', 'specification'].contains(key),
        )) {
      throw const MaterialRequestFailure(
        status: 400,
        code: 'MATERIAL_REQUEST_INVALID_REQUEST',
      );
    }
    return _write(
      '/material-request-items/${_id(itemId)}',
      'PATCH',
      changes,
      etag,
      requestId,
      cancellation,
    );
  }

  Future<VersionedMaterialRequest> removeItem(
    String requestId,
    String itemId,
    String etag,
    RequestCancellation cancellation,
  ) => _write(
    '/material-request-items/${_id(itemId)}',
    'DELETE',
    null,
    etag,
    requestId,
    cancellation,
  );

  Future<VersionedMaterialRequest> submit(
    String requestId,
    String etag,
    RequestCancellation cancellation,
  ) => _write(
    '/material-requests/${_id(requestId)}/submit',
    'POST',
    null,
    etag,
    requestId,
    cancellation,
  );

  Future<List<CatalogChoice>> materials(
    String search,
    RequestCancellation cancellation,
  ) async {
    final query = Uri(
      queryParameters: {
        'page': '1',
        'pageSize': '25',
        'sort': 'name',
        'direction': 'asc',
        if (trimProjectText(search).isNotEmpty)
          'search': trimProjectText(search),
      },
    ).query;
    final response = await _call(
      '/materials?$query',
      cancellation: cancellation,
    );
    final value = response.data;
    if (value is! Map<String, dynamic> || value['data'] is! List) {
      invalidMaterialRequestResponse();
    }
    return List.unmodifiable(
      (value['data'] as List).map(CatalogChoice.fromJson),
    );
  }
}

/// Material Request decision and history operations on the authenticated transport.
class MaterialRequestApprovalApi extends MaterialRequestApi {
  MaterialRequestApprovalApi(super.request);

  Future<VersionedMaterialRequest> decide(
    String requestId,
    MaterialRequestDecisionAction action,
    String? comments,
    String etag,
    RequestCancellation cancellation,
  ) async {
    final result = await _write(
      '/material-requests/${_id(requestId)}/${action.path}',
      'POST',
      {'comments': comments},
      etag,
      requestId,
      cancellation,
    );
    if (result.request.status != action.status || result.etag == etag) {
      invalidMaterialRequestResponse();
    }
    return result;
  }

  Future<ProjectPage<MaterialRequestDecision>> history(
    String requestId,
    RequestCancellation cancellation, {
    int page = 1,
    int pageSize = 25,
  }) async {
    if (page < 1 ||
        page > 2147483647 ||
        pageSize < 1 ||
        pageSize > 100 ||
        page - 1 > 2147483647 ~/ pageSize) {
      throw const MaterialRequestFailure(
        status: 400,
        code: 'MATERIAL_REQUEST_INVALID_REQUEST',
      );
    }
    final resource = _id(requestId);
    final response = await _call(
      '/material-requests/$resource/decisions?page=$page&pageSize=$pageSize',
      cancellation: cancellation,
    );
    try {
      final result = ProjectPage.fromJson(
        response.data,
        MaterialRequestDecision.fromJson,
      );
      final offset = (page - 1) * pageSize;
      final totalPages = result.totalItems == 0
          ? 0
          : (result.totalItems - 1) ~/ pageSize + 1;
      final count = (result.totalItems - offset).clamp(0, pageSize);
      if (result.number != page ||
          result.size != pageSize ||
          result.totalPages != totalPages ||
          result.data.length != count ||
          result.data.map((row) => row.id).toSet().length !=
              result.data.length ||
          result.data.any((row) => row.requestId != resource)) {
        invalidMaterialRequestResponse();
      }
      return result;
    } on MaterialRequestFailure {
      rethrow;
    } on ProjectFailure {
      invalidMaterialRequestResponse();
    }
  }
}
