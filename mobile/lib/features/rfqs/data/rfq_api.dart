import '../../authentication/data/auth_models.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';

bool canViewBuyerRfqs(CurrentSession session) =>
    session.organizationId != null &&
    session.roles.any(
      (role) => role == 'PROCUREMENT_OFFICER' || role == 'MANAGER',
    );

bool canViewSupplierRfqs(CurrentSession session) =>
    session.organizationId != null && session.roles.contains('SUPPLIER');

class RfqFailure extends ProjectFailure {
  const RfqFailure({super.status, super.code, super.fields});

  @override
  String get message => switch (code) {
    'RFQ_ALLOCATION_CONFLICT' => 'Some demand was claimed by another RFQ. Review available quantities before issuing again.',
    'RFQ_SUPPLIER_INACTIVE' =>
      'An invited supplier is no longer active. Update the draft’s suppliers.',
    'RFQ_DEADLINE_PASSED' => 'Edit the draft to choose a future deadline.',
    'RFQ_INCOMPLETE' =>
      'Add approved demand and at least one supplier before issuing.',
    'RFQ_PROJECT_INACTIVE' =>
      'The Project is completed. Draft changes and issuing are unavailable.',
    'RFQ_HAS_PURCHASE_ORDERS' =>
      'This RFQ has a purchase order and cannot be cancelled.',
    'RFQ_SOURCE_CONFLICT' => 'Review the draft’s approved sources.',
    'INVALID_RESPONSE' =>
      'The RFQ response could not be verified. Reload the latest data.',
    _ => switch (status) {
      401 => 'Your session has ended. Sign in again.',
      403 ||
      404 => 'This RFQ, invitation or Project is unavailable to your account.',
      409 ||
      412 ||
      428 => 'The RFQ has changed. Reload the latest details before retrying.',
      422 when fields.contains('sources') => 'Choose approved Project lines and enter quantities within their approved amounts.',
      422 when fields.contains('supplierIds') =>
        'Choose active suppliers from the directory.',
      422 when fields.contains('currencyCode') =>
        'Enter a supported ISO 4217 currency.',
      422 when fields.contains('submissionDeadline') =>
        'Choose a future response deadline.',
      422 => 'Check the draft values and try again.',
      503 => 'RFQs are temporarily unavailable. Reload and try again.',
      _ => 'The result could not be confirmed. Check the latest RFQ details before retrying.',
    },
  };
}

class RfqSummary {
  const RfqSummary(
    this.id,
    this.title,
    this.currency,
    this.status,
    this.deadline,
  );
  final String id, title, currency, status;
  final DateTime deadline;

  factory RfqSummary.fromJson(Object? json) {
    final row = object(json);
    final status = text(row['status']);
    final currency = text(row['currencyCode']);
    if (!const ['DRAFT', 'ISSUED', 'CANCELLED'].contains(status) ||
        !RegExp(r'^[A-Z]{3}$').hasMatch(currency)) {
      invalidProjectResponse();
    }
    return RfqSummary(
      uuid(row['rfqId']),
      text(row['title']),
      currency,
      status,
      utcDate(row['submissionDeadline']),
    );
  }
}

class RfqListPage {
  const RfqListPage(this.rfqs, this.canCreate);
  final ProjectPage<RfqSummary> rfqs;
  final bool canCreate;
}

class RfqLine {
  const RfqLine(
    this.id,
    this.name,
    this.quantity,
    this.unit,
    this.specification,
    this.deliveryDate,
  );
  final String id, name, quantity, unit;
  final String? specification, deliveryDate;

  factory RfqLine.fromJson(Object? json) {
    final row = object(json);
    return RfqLine(
      uuid(row['rfqItemId']),
      text(row['materialName']),
      text(row['requestedQuantity']),
      text(row['unit']),
      row['specification'] as String?,
      row['requiredDeliveryDate'] as String?,
    );
  }
}

class RfqDemand {
  const RfqDemand(
    this.id,
    this.requestId,
    this.name,
    this.approved,
    this.available,
    this.unit,
    this.specification,
  );
  final String id, requestId, name, approved, available, unit;
  final String? specification;

  factory RfqDemand.fromJson(Object? json) {
    final row = object(json);
    return RfqDemand(
      uuid(row['materialRequestItemId']),
      uuid(row['materialRequestId']),
      text(row['materialName']),
      text(row['approvedQuantity']),
      text(row['availableQuantity']),
      text(row['unit']),
      row['specification'] as String?,
    );
  }
}

class RfqSource {
  const RfqSource(this.lineId, this.requestId, this.id, this.quantity);
  final String lineId, requestId, id, quantity;

  factory RfqSource.fromJson(Object? json) {
    final row = object(json);
    return RfqSource(
      uuid(row['rfqItemId']),
      uuid(row['materialRequestId']),
      uuid(row['materialRequestItemId']),
      text(row['allocatedQuantity']),
    );
  }
}

class RfqInvite {
  const RfqInvite(this.id, this.name, this.status);
  final String id, name, status;

  factory RfqInvite.fromJson(Object? json) {
    final row = object(json);
    final status = text(row['status']);
    if (!const ['PENDING', 'INVITED', 'REVOKED'].contains(status)) {
      invalidProjectResponse();
    }
    return RfqInvite(uuid(row['supplierId']), text(row['companyName']), status);
  }
}

List<T> _rows<T>(Object? rows, T Function(Object?) convert) => rows is List
    ? List<T>.unmodifiable(rows.map(convert))
    : invalidProjectResponse();

class RfqDetail {
  const RfqDetail(
    this.summary,
    this.items, {
    this.projectId,
    this.etag,
    this.sources = const [],
    this.suppliers = const [],
    this.canEdit = false,
    this.canIssue = false,
    this.canCancel = false,
  });
  final RfqSummary summary;
  final List<RfqLine> items;
  final List<RfqSource> sources;
  final List<RfqInvite> suppliers;
  final String? projectId, etag;
  final bool canEdit, canIssue, canCancel;

  factory RfqDetail.fromResponse(
    ResourceResponse response, {
    required bool buyer,
  }) {
    final row = object(response.data);
    final summary = RfqSummary.fromJson(row);
    final items = _rows(row['items'], RfqLine.fromJson);
    if (!buyer) {
      if (summary.status != 'ISSUED') invalidProjectResponse();
      return RfqDetail(summary, items);
    }
    if (!_tag.hasMatch(response.etag ?? '')) invalidProjectResponse();
    return RfqDetail(
      summary,
      items,
      projectId: uuid(row['projectId']),
      etag: response.etag,
      sources: _rows(row['sources'], RfqSource.fromJson),
      suppliers: _rows(row['suppliers'], RfqInvite.fromJson),
      canEdit: row['canEdit'] as bool,
      canIssue: row['canIssue'] as bool,
      canCancel: row['canCancel'] as bool,
    );
  }
}

final _tag = RegExp(r'^"rfq-v1\.[a-f0-9]{64}"$');

enum RfqCommand { issue, cancel }

class RfqApi {
  const RfqApi(this._request);
  final AuthenticatedRequest _request;

  Future<T> _call<T>(
    String path,
    RequestCancellation cancel,
    T Function(ResourceResponse) parse, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? etag,
  }) async {
    try {
      final response = await _request(
        path,
        method: method,
        body: body,
        ifMatch: etag,
        cancellation: cancel,
      );
      cancel.check();
      return parse(response);
    } on ResourceFailure catch (error) {
      throw RfqFailure(
        status: error.status,
        code: error.code,
        fields: error.fields,
      );
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const RfqFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }

  Future<RfqListPage> list(
    String? projectId,
    int page,
    RequestCancellation cancel,
  ) {
    final root = projectId == null
        ? '/supplier/rfqs'
        : '/projects/${uuid(projectId)}/rfqs';
    return _call('$root?page=$page', cancel, (response) {
      final page = ProjectPage.fromJson(response.data, RfqSummary.fromJson);
      final canCreate =
          projectId != null && object(response.data)['canCreate'] as bool;
      return RfqListPage(page, canCreate);
    });
  }

  Future<ProjectPage<RfqDemand>> demand(
    String projectId,
    int page,
    RequestCancellation cancel,
  ) => _call(
    '/projects/${uuid(projectId)}/rfq-source-items?page=$page',
    cancel,
    (response) => ProjectPage.fromJson(response.data, RfqDemand.fromJson),
  );

  RfqDetail _detail(
    ResourceResponse response, {
    String? id,
    String? projectId,
    bool buyer = true,
  }) {
    final detail = RfqDetail.fromResponse(response, buyer: buyer);
    if ((id != null && detail.summary.id != id) ||
        (projectId != null && detail.projectId != projectId)) {
      invalidProjectResponse();
    }
    return detail;
  }

  Future<RfqDetail> detail(
    String id,
    RequestCancellation cancel, {
    required bool buyer,
  }) {
    final value = uuid(id);
    return _call(
      '${buyer ? '' : '/supplier'}/rfqs/$value',
      cancel,
      (response) => _detail(response, id: value, buyer: buyer),
    );
  }

  Future<RfqDetail> save(
    String projectId,
    RfqDetail? existing,
    Map<String, Object?> body,
    RequestCancellation cancel,
  ) {
    final project = uuid(projectId);
    final id = existing?.summary.id;
    final path = id == null ? '/projects/$project/rfqs' : '/rfqs/${uuid(id)}';
    return _call(
      path,
      cancel,
      (response) => _detail(response, id: id, projectId: project),
      method: id == null ? 'POST' : 'PUT',
      etag: existing == null ? null : _precondition(existing),
      body: body,
    );
  }

  Future<RfqDetail> transition(
    RfqDetail rfq,
    RfqCommand command,
    RequestCancellation cancel,
  ) {
    final id = uuid(rfq.summary.id);
    return _call(
      '/rfqs/$id/${command.name}',
      cancel,
      (response) => _detail(response, id: id, projectId: rfq.projectId),
      method: 'POST',
      etag: _precondition(rfq),
    );
  }

  String _precondition(RfqDetail detail) {
    final etag = detail.etag;
    if (etag == null || !_tag.hasMatch(etag)) {
      throw const RfqFailure(status: 428, code: 'RFQ_PRECONDITION_REQUIRED');
    }
    return etag;
  }
}
