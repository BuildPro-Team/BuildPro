import '../../authentication/data/auth_models.dart';
import '../../project_management/data/project_models.dart';

/// Exact server grammar (contract §11, PROPOSED): quantities stay strings, never doubles.
final quantityPattern = RegExp(r'^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$');
final requiredDatePattern = RegExp(r'^\d{4}-\d{2}-\d{2}$');
const specificationLimit = 2000;
const materialRequestStatuses = [
  'DRAFT',
  'PENDING_APPROVAL',
  'MODIFICATION_REQUESTED',
  'APPROVED',
  'REJECTED',
];
const editableMaterialRequestStatuses = ['DRAFT', 'MODIFICATION_REQUESTED'];

String? quantityError(String? value) =>
    value == null ||
        !quantityPattern.hasMatch(value) ||
        !value.contains(RegExp('[1-9]'))
    ? 'Enter a quantity greater than 0 with up to 15 whole digits and 3 decimal places.'
    : null;

String? normalizeSpecification(String? value) {
  final text = trimProjectText(value ?? '');
  return text.isEmpty ? null : text;
}

String? specificationError(String? value) {
  final text = normalizeSpecification(value);
  if (text == null) return null;
  if (!wellFormed(text) || text.contains('\u0000')) {
    return 'Use valid text without null characters.';
  }
  return text.runes.length > specificationLimit
      ? 'Use up to $specificationLimit characters.'
      : null;
}

String? requiredDateError(String? value) {
  if (value == null || value.isEmpty) return null;
  if (!requiredDatePattern.hasMatch(value)) {
    return 'Enter a date as YYYY-MM-DD.';
  }
  final parts = value.split('-').map(int.parse).toList();
  final date = DateTime.utc(parts[0], parts[1], parts[2]);
  return parts[0] >= 1 &&
          date.year == parts[0] &&
          date.month == parts[1] &&
          date.day == parts[2]
      ? null
      : 'Enter a real calendar date.';
}

String formatRequiredDate(DateTime date) =>
    '${date.year.toString().padLeft(4, '0')}-${date.month.toString().padLeft(2, '0')}-${date.day.toString().padLeft(2, '0')}';

// UI hints only; the server re-checks membership, ownership and Project state on every write.
bool canReadMaterialRequests(CurrentSession session) =>
    canReadProjects(session);
bool canCreateMaterialRequests(CurrentSession session) =>
    session.organizationId != null && session.roles.contains('SITE_ENGINEER');
bool canEditMaterialRequest(CurrentSession session, MaterialRequest request) =>
    canCreateMaterialRequests(session) &&
    request.requestedByUserId == session.id.toLowerCase() &&
    editableMaterialRequestStatuses.contains(request.status);

String materialRequestStatusLabel(String status) =>
    const {
      'DRAFT': 'Draft',
      'PENDING_APPROVAL': 'Pending approval',
      'MODIFICATION_REQUESTED': 'Modification requested',
      'APPROVED': 'Approved',
      'REJECTED': 'Rejected',
    }[status] ??
    'Unknown';

/// Shares the Project read/write owners; only messages differ.
class MaterialRequestFailure extends ProjectFailure {
  const MaterialRequestFailure({super.status, super.code, super.fields});
  @override
  String get message {
    if (code == 'HTTPS_REQUIRED') {
      return 'Material Requests require a trusted HTTPS API address.';
    }
    if (code == 'INVALID_RESPONSE') {
      return 'The server response could not be verified. Reload the latest data.';
    }
    if (code == 'MATERIAL_REQUEST_ITEM_EXISTS') {
      return 'This Material is already in the request. Change the existing line instead.';
    }
    if (code == 'MATERIAL_REQUEST_EMPTY') {
      return 'Add at least one item before submitting.';
    }
    return switch (status) {
      400 => 'The request could not be accepted. Check your input or reload.',
      401 => 'Your session has ended. Sign in again.',
      403 => 'You can view this request but cannot change it.',
      404 => 'This Material Request, item or Project is unavailable or outside your access.',
      412 || 428 => 'This request changed. The latest version is being loaded; review your input and try again.',
      409 => 'This request or its Project can no longer be edited. Reload the latest details.',
      422 => 'Check the highlighted fields and try again.',
      413 => 'The request is too large. Use a shorter specification.',
      503 => 'Material Requests are temporarily unavailable. Your saved sign-in has been kept.',
      _ => 'We could not confirm the result. Reload before another action; a submitted change may have completed.',
    };
  }

  @override
  String toString() => 'Material Request failed ($status).';
}

Never invalidMaterialRequestResponse() =>
    throw const MaterialRequestFailure(status: 503, code: 'INVALID_RESPONSE');

T _guard<T>(T Function() parse) {
  try {
    return parse();
  } on MaterialRequestFailure {
    rethrow;
  } catch (_) {
    invalidMaterialRequestResponse();
  }
}

String _status(Object? value) =>
    value is String && materialRequestStatuses.contains(value)
    ? value
    : invalidMaterialRequestResponse();
String? _day(Object? value) => value == null
    ? null
    : value is String && requiredDatePattern.hasMatch(value)
    ? value
    : invalidMaterialRequestResponse();
String? _nullableText(Object? value) => value == null
    ? null
    : value is String
    ? value
    : invalidMaterialRequestResponse();

class MaterialRequestItem {
  const MaterialRequestItem({
    required this.id,
    required this.materialId,
    required this.materialName,
    required this.requestedQuantity,
    required this.unit,
    required this.specification,
  });
  final String id, materialId, materialName, requestedQuantity, unit;
  final String? specification;
  factory MaterialRequestItem.fromJson(Object? json) => _guard(() {
    final value = object(json);
    final quantity = value['requestedQuantity'];
    if (quantity is! String || !quantityPattern.hasMatch(quantity)) {
      invalidMaterialRequestResponse();
    }
    return MaterialRequestItem(
      id: uuid(value['materialRequestItemId']),
      materialId: uuid(value['materialId']),
      materialName: text(value['materialName']),
      requestedQuantity: quantity,
      unit: text(value['unit']),
      specification: _nullableText(value['specification']),
    );
  });
}

class MaterialRequest {
  const MaterialRequest({
    required this.id,
    required this.projectId,
    required this.requestedByUserId,
    required this.requestedByName,
    required this.status,
    required this.requiredDate,
    required this.createdAt,
    required this.items,
    this.itemCount,
  });
  final String id, projectId, requestedByUserId, requestedByName, status;
  final String? requiredDate;
  final DateTime createdAt;
  final List<MaterialRequestItem> items;
  final int? itemCount;

  static MaterialRequest _header(
    Map<String, dynamic> value,
    List<MaterialRequestItem> items,
    int? count,
  ) => MaterialRequest(
    id: uuid(value['materialRequestId']),
    projectId: uuid(value['projectId']),
    requestedByUserId: uuid(value['requestedByUserId']),
    requestedByName: text(value['requestedByName']),
    status: _status(value['status']),
    requiredDate: _day(value['requiredDate']),
    createdAt: utcDate(value['createdAt']),
    items: items,
    itemCount: count,
  );

  factory MaterialRequest.fromJson(Object? json) => _guard(() {
    final value = object(json);
    final rows = value['items'];
    if (rows is! List) invalidMaterialRequestResponse();
    final items = List<MaterialRequestItem>.unmodifiable(
      rows.map(MaterialRequestItem.fromJson),
    );
    if (items.map((item) => item.materialId).toSet().length != items.length) {
      invalidMaterialRequestResponse();
    }
    return _header(value, items, null);
  });

  factory MaterialRequest.summaryFromJson(Object? json) => _guard(() {
    final value = object(json);
    final count = value['itemCount'];
    if (count is! int || count < 0) invalidMaterialRequestResponse();
    return _header(value, const [], count);
  });
}

class VersionedMaterialRequest {
  const VersionedMaterialRequest(this.request, this.etag);
  final MaterialRequest request;
  final String etag;
}

class CatalogChoice {
  const CatalogChoice(this.id, this.name, this.unit, this.category);
  final String id, name, unit, category;
  factory CatalogChoice.fromJson(Object? json) => _guard(() {
    final value = object(json);
    return CatalogChoice(
      uuid(value['materialId']),
      text(value['name']),
      text(value['defaultUnit']),
      text(value['materialCategoryName']),
    );
  });
}
