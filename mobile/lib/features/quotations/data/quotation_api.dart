import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';
import '../../rfqs/data/rfq_api.dart';

class QuotationFailure extends ProjectFailure {
  const QuotationFailure({super.status, super.code});

  @override
  String get message => switch (code) {
    'AUTH_CSRF_INVALID' =>
      'The security check expired. Review your changes and try again.',
    'QUOTATION_DEADLINE_PASSED' => 'The RFQ deadline has passed.',
    'QUOTATION_EMPTY' => 'Offer at least one line before submitting.',
    'QUOTATION_IMMUTABLE' => 'Submitted quotations are read-only.',
    'QUOTATION_ALREADY_EXISTS' =>
      'A quotation already exists for this invitation. Reload to open it.',
    'QUOTATION_CURRENCY_MISMATCH' =>
      'Use the currency displayed on the issued RFQ.',
    'INVALID_RESPONSE' =>
      'The quotation response could not be verified. Reload and try again.',
    _ => switch (status) {
      401 => 'Your session has ended. Sign in again.',
      403 ||
      404 => 'This quotation or invitation is unavailable to your account.',
      412 ||
      428 => 'The quotation changed. Reload the latest terms before retrying.',
      422 =>
        'Check payment terms and offered lines against the RFQ quantities.',
      503 => 'Quotations are temporarily unavailable. Reload and try again.',
      _ => 'The result could not be confirmed. Reload before another attempt.',
    },
  };
}

class QuotationWorkspace {
  const QuotationWorkspace(
    this.rfqId,
    this.title,
    this.currency,
    this.deadline,
    this.items,
    this.quotationId,
    this.canCreate,
  );
  final String rfqId, title, currency;
  final DateTime deadline;
  final List<RfqLine> items;
  final String? quotationId;
  final bool canCreate;

  factory QuotationWorkspace.fromJson(Object? json) {
    final row = object(json);
    return QuotationWorkspace(
      uuid(row['rfqId']),
      text(row['title']),
      text(row['currencyCode']),
      utcDate(row['submissionDeadline']),
      _rows(row['items'], RfqLine.fromJson),
      row['quotationId'] == null ? null : uuid(row['quotationId']),
      row['canCreate'] as bool,
    );
  }
}

class OfferedLine {
  const OfferedLine(
    this.rfqItemId,
    this.materialName,
    this.unit,
    this.quantity,
    this.price,
    this.days,
  );
  final String rfqItemId, materialName, unit, quantity, price;
  final int? days;

  factory OfferedLine.fromJson(Object? json) {
    final row = object(json);
    return OfferedLine(
      uuid(row['rfqItemId']),
      text(row['materialName']),
      text(row['unit']),
      text(row['offeredQuantity']),
      text(row['unitPrice']),
      row['estimatedDeliveryDays'] as int?,
    );
  }
}

class QuotationTerms {
  const QuotationTerms(
    this.id,
    this.rfqId,
    this.currency,
    this.paymentTerms,
    this.submittedAt,
    this.items, {
    this.etag,
    this.canEdit = false,
    this.canSubmit = false,
  });
  final String id, rfqId, currency;
  final String? paymentTerms, etag;
  final DateTime? submittedAt;
  final List<OfferedLine> items;
  final bool canEdit, canSubmit;

  factory QuotationTerms.fromResponse(
    ResourceResponse response, {
    required bool supplier,
  }) {
    final row = object(response.data);
    if (supplier && !_tag.hasMatch(response.etag ?? '')) {
      invalidProjectResponse();
    }
    return QuotationTerms(
      uuid(row['quotationId']),
      uuid(row['rfqId']),
      text(row['currencyCode']),
      row['paymentTerms'] as String?,
      row['submittedAt'] == null ? null : utcDate(row['submittedAt']),
      _rows(row['items'], OfferedLine.fromJson),
      etag: supplier ? response.etag : null,
      canEdit: supplier && row['canEdit'] as bool,
      canSubmit: supplier && row['canSubmit'] as bool,
    );
  }
}

class QuotationPreview {
  const QuotationPreview(
    this.id,
    this.supplier,
    this.submittedAt,
    this.itemCount,
  );
  final String id, supplier;
  final DateTime submittedAt;
  final int itemCount;

  factory QuotationPreview.fromJson(Object? json) {
    final row = object(json);
    return QuotationPreview(
      uuid(row['quotationId']),
      text(row['supplierName']),
      utcDate(row['submittedAt']),
      row['itemCount'] as int,
    );
  }
}

class BuyerQuotationView {
  const BuyerQuotationView(
    this.rfqId,
    this.title,
    this.currency,
    this.cancelled, {
    this.page,
    this.terms,
    this.supplier,
  });
  final String rfqId, title, currency;
  final bool cancelled;
  final ProjectPage<QuotationPreview>? page;
  final QuotationTerms? terms;
  final String? supplier;

  factory BuyerQuotationView.fromResponse(
    ResourceResponse response, {
    required bool list,
  }) {
    final row = object(response.data);
    return BuyerQuotationView(
      uuid(row['rfqId']),
      text(row['title']),
      text(row['currencyCode']),
      row['rfqStatus'] == 'CANCELLED',
      page: list
          ? ProjectPage.fromJson(response.data, QuotationPreview.fromJson)
          : null,
      terms: list
          ? null
          : QuotationTerms.fromResponse(response, supplier: false),
      supplier: list ? null : text(row['supplierName']),
    );
  }
}

typedef SupplierQuotationView = ({
  QuotationWorkspace workspace,
  QuotationTerms? terms,
});
final _tag = RegExp(r'^"quote-v1\.[0-9a-f]{64}"$');

List<T> _rows<T>(Object? list, T Function(Object?) parse) => list is List
    ? List<T>.unmodifiable(list.map(parse))
    : invalidProjectResponse();

class QuotationApi {
  const QuotationApi(this._request);
  final AuthenticatedRequest _request;

  Future<SupplierQuotationView> workspace(
    String rfqId,
    RequestCancellation cancel,
  ) async {
    final id = uuid(rfqId);
    final workspace = await _call('/supplier/rfqs/$id/quotations', cancel, (
      response,
    ) {
      final value = QuotationWorkspace.fromJson(response.data);
      if (value.rfqId != id) invalidProjectResponse();
      return value;
    });
    final quotationId = workspace.quotationId;
    final terms = quotationId == null
        ? null
        : await _call(
            '/supplier/quotations/$quotationId',
            cancel,
            (response) => _terms(response, id, quotationId),
          );
    return (workspace: workspace, terms: terms);
  }

  Future<QuotationTerms> save(
    String rfqId,
    QuotationTerms? quote,
    Map<String, Object?> input,
    RequestCancellation cancel,
  ) {
    final id = uuid(rfqId);
    final path = quote == null
        ? '/supplier/rfqs/$id/quotations'
        : '/supplier/quotations/${uuid(quote.id)}';
    return _call(
      path,
      cancel,
      (response) => _terms(response, id, quote?.id),
      method: quote == null ? 'POST' : 'PUT',
      body: input,
      ifMatch: quote == null ? null : _condition(quote),
    );
  }

  Future<QuotationTerms> submit(
    QuotationTerms quote,
    RequestCancellation cancel,
  ) => _call(
    '/supplier/quotations/${uuid(quote.id)}/submit',
    cancel,
    (response) => _terms(response, quote.rfqId, quote.id),
    method: 'POST',
    ifMatch: _condition(quote),
  );

  Future<BuyerQuotationView> buyerList(
    String rfqId,
    int page,
    RequestCancellation cancel,
  ) => _call('/rfqs/${uuid(rfqId)}/quotations?page=$page', cancel, (response) {
    final view = BuyerQuotationView.fromResponse(response, list: true);
    if (view.rfqId != uuid(rfqId)) invalidProjectResponse();
    return view;
  });

  Future<BuyerQuotationView> buyerDetail(
    String quotationId,
    RequestCancellation cancel,
  ) => _call('/quotations/${uuid(quotationId)}', cancel, (response) {
    final view = BuyerQuotationView.fromResponse(response, list: false);
    if (view.terms?.id != uuid(quotationId)) invalidProjectResponse();
    return view;
  });

  QuotationTerms _terms(
    ResourceResponse response,
    String rfqId,
    String? expectedId,
  ) {
    final terms = QuotationTerms.fromResponse(response, supplier: true);
    if (terms.rfqId != rfqId || expectedId != null && terms.id != expectedId) {
      invalidProjectResponse();
    }
    return terms;
  }

  String _condition(QuotationTerms terms) {
    final etag = terms.etag;
    if (etag == null || !_tag.hasMatch(etag)) {
      throw const QuotationFailure(status: 428);
    }
    return etag;
  }

  Future<T> _call<T>(
    String path,
    RequestCancellation cancel,
    T Function(ResourceResponse) parse, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
  }) async {
    try {
      final response = await _request(
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancel,
      );
      cancel.check();
      return parse(response);
    } on ResourceFailure catch (failure) {
      throw QuotationFailure(status: failure.status, code: failure.code);
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const QuotationFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }
}
