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

/// The single calendar rule for required dates (input, server responses and
/// the picker): exact `YYYY-MM-DD`, year 0001–9999, and a day that exists in
/// that month (leap years included). Returns a local date-only value, or null.
/// `DateTime` would silently normalize `2026-02-31` to March 3, so the parts
/// are compared after construction instead of trusting the constructor.
DateTime? tryParseRequiredDate(String value) {
  if (!requiredDatePattern.hasMatch(value)) return null;
  final parts = value.split('-').map(int.parse).toList();
  final (year, month, day) = (parts[0], parts[1], parts[2]);
  if (year < 1 || month < 1 || month > 12 || day < 1) return null;
  final probe = DateTime.utc(year, month, day);
  if (probe.year != year || probe.month != month || probe.day != day) {
    return null;
  }
  return DateTime(year, month, day);
}

String? requiredDateError(String? value) {
  if (value == null || value.isEmpty) return null;
  if (!requiredDatePattern.hasMatch(value)) {
    return 'Enter a date as YYYY-MM-DD.';
  }
  return tryParseRequiredDate(value) == null
      ? 'Enter a real calendar date.'
      : null;
}

/// Picker bounds are the representable range of the wire format (four-digit
/// `YYYY-MM-DD`, server `DateOnly`), not a product rule: the contract accepts
/// past and future required dates without further limits (F54-02).
final firstRequiredDate = DateTime(1);
final lastRequiredDate = DateTime(9999, 12, 31);

/// Date-only value from its components, as a local calendar date. Avoids
/// `DateTime.parse`, whose result depends on offsets in the input, so the
/// picked and displayed day can never shift across time zones.
/// Throws [FormatException] for anything that is not a real calendar date.
DateTime parseRequiredDate(String value) =>
    tryParseRequiredDate(value) ??
    (throw FormatException('Invalid required date', value));

/// Initial picker date: the stored value when present, otherwise today.
DateTime initialRequiredDate(String? value, {DateTime? now}) {
  if (value != null) return parseRequiredDate(value);
  final today = now ?? DateTime.now();
  return DateTime(today.year, today.month, today.day);
}

String formatRequiredDate(DateTime date) =>
    '${date.year.toString().padLeft(4, '0')}-${date.month.toString().padLeft(2, '0')}-${date.day.toString().padLeft(2, '0')}';

// UI hints only; the server re-checks membership, ownership and Project state on every write.
bool canReadMaterialRequests(CurrentSession session) =>
    canReadProjects(session);
bool canReviewMaterialRequests(CurrentSession session) =>
    session.organizationId != null && session.roles.contains('MANAGER');
bool canCreateMaterialRequests(CurrentSession session) =>
    session.organizationId != null &&
    session.roles.contains('SITE_ENGINEER') &&
    !canReviewMaterialRequests(session);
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
// Full calendar validation, not just the shape: a normalizable impossible date
// (2026-02-31, 0000-01-01) is an invalid response, never a shifted day.
String? _day(Object? value) => value == null
    ? null
    : value is String && tryParseRequiredDate(value) != null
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
    this.taskId,
  });
  final String id, projectId, requestedByUserId, requestedByName, status;
  final String? requiredDate, taskId;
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
    taskId: value['taskId'] == null ? null : uuid(value['taskId']),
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

enum MaterialRequestDecisionAction {
  approve('approve', 'APPROVED'),
  reject('reject', 'REJECTED'),
  requestModification('request-modification', 'MODIFICATION_REQUESTED');

  const MaterialRequestDecisionAction(this.path, this.status);

  String get label => switch (this) {
    approve => 'Approve',
    reject => 'Reject',
    requestModification => 'Request modification',
  };

  String? commentError(String? value) =>
      specificationError(value) ??
      (this != approve && normalizeSpecification(value) == null
          ? 'Enter a reason for this decision.'
          : null);

  final String path, status;
}

final _decisionTimestamp = RegExp(
  r'^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$',
);

class MaterialRequestDecision {
  const MaterialRequestDecision(
    this.id,
    this.requestId,
    this.decidedByUserId,
    this.decision,
    this.comments,
    this.decidedAt,
  );
  final String id, requestId, decidedByUserId, decision;
  final String? comments;
  final DateTime decidedAt;

  factory MaterialRequestDecision.fromJson(Object? json) => _guard(() {
    final value = object(json);
    final decision = text(value['decision']);
    final at = value['decidedAt'];
    if (!MaterialRequestDecisionAction.values.any(
          (kind) => kind.status == decision,
        ) ||
        !value.containsKey('comments') ||
        at is! String ||
        !_decisionTimestamp.hasMatch(at)) {
      invalidMaterialRequestResponse();
    }
    final decidedAt = utcDate(at);
    final comments = _nullableText(value['comments']);
    if (decidedAt.year < 1 ||
        decidedAt.toIso8601String().substring(0, 19) != at.substring(0, 19) ||
        specificationError(comments) != null) {
      invalidMaterialRequestResponse();
    }
    return MaterialRequestDecision(
      uuid(value['materialRequestDecisionId']),
      uuid(value['materialRequestId']),
      uuid(value['decidedByUserId']),
      decision,
      comments,
      decidedAt,
    );
  });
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
