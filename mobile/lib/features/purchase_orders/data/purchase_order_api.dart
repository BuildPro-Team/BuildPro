import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';

final _tag = RegExp(r'^"po-selection-v1\.[0-9a-f]{64}"$');
final _quantity = RegExp(r'^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$');

BigInt? selectionQuantity(String value) {
  if (!_quantity.hasMatch(value)) return null;
  final parts = value.split('.');
  return BigInt.parse(
    parts.first + (parts.length == 2 ? parts.last : '').padRight(3, '0'),
  );
}

class PurchaseOrderFailure extends ProjectFailure {
  const PurchaseOrderFailure({super.status, super.code});

  @override
  String get message => switch (code) {
    'PO_ALLOCATION_CONFLICT' =>
      'An ordered quantity exceeds the offer or remaining RFQ demand.',
    'PO_OFFER_INELIGIBLE' =>
      'This offer is no longer available. Reload the comparison.',
    'PO_STATE_CONFLICT' => 'This RFQ is no longer open for purchase orders.',
    _ => switch (status) {
      401 => 'Your session has ended. Sign in again.',
      403 || 404 => 'This procurement resource is unavailable to your account.',
      412 ||
      428 => 'The comparison changed. Reload it before issuing an order.',
      422 => 'Check the selected lines and quantities.',
      _ => 'The result is unavailable. Reload before trying again.',
    },
  };
}

typedef DemandLine = ({
  String id,
  String name,
  String unit,
  String requested,
  String remaining,
  String? specification,
  String? requiredDate,
});

typedef ComparisonLine = ({
  String id,
  String rfqItemId,
  String name,
  String unit,
  String quantity,
  String price,
  int? days,
});

typedef ComparisonOffer = ({
  String id,
  String supplier,
  String? paymentTerms,
  List<ComparisonLine> items,
});

typedef OrderComparison = ({
  String rfqId,
  String title,
  String status,
  String currency,
  String etag,
  DateTime deadline,
  bool canIssue,
  Map<String, DemandLine> demand,
  List<ComparisonOffer> offers,
});

typedef SelectedLine = ({String id, String quantity});
typedef OrderSummary = ({
  String id,
  String number,
  String title,
  String supplier,
  String currency,
  DateTime orderedAt,
});
typedef OrderLine = ({
  String name,
  String unit,
  String quantity,
  String price,
  String total,
  int? days,
  String? specification,
});
typedef OrderDetail = ({
  OrderSummary order,
  List<OrderLine> items,
  String total,
  String? paymentTerms,
});

List<T> _list<T>(Object? value, T Function(Map<String, Object?>) parse) =>
    value is List
    ? List<T>.unmodifiable(value.map((row) => parse(object(row))))
    : invalidProjectResponse();

OrderSummary _summary(Object? json) {
  final row = object(json);
  if (row['status'] != 'ISSUED') invalidProjectResponse();
  return (
    id: uuid(row['purchaseOrderId']),
    number: text(row['poNumber']),
    title: text(row['rfqTitle']),
    supplier: text(row['supplierName']),
    currency: text(row['currencyCode']),
    orderedAt: utcDate(row['orderedAt']),
  );
}

class PurchaseOrderApi {
  const PurchaseOrderApi(this._request);
  final AuthenticatedRequest _request;
  static const _buyerPath = '/purchase-orders';
  static const _supplierPath = '/supplier/purchase-orders';

  Future<OrderComparison> compare(String rfqId, RequestCancellation cancel) =>
      _call('/rfqs/${uuid(rfqId)}/quotation-comparison', cancel, (response) {
        final row = object(response.data);
        final tag = response.etag;
        final id = uuid(row['rfqId']);
        if (tag == null || !_tag.hasMatch(tag) || id != uuid(rfqId)) {
          invalidProjectResponse();
        }
        final demand = _list<DemandLine>(
          row['demand'],
          (line) => (
            id: uuid(line['rfqItemId']),
            name: text(line['materialName']),
            unit: text(line['unit']),
            requested: text(line['requestedQuantity']),
            remaining: text(line['remainingQuantity']),
            specification: line['specification'] as String?,
            requiredDate: line['requiredDeliveryDate'] as String?,
          ),
        );
        final byId = {for (final line in demand) line.id: line};
        final offers = _list<ComparisonOffer>(
          row['offers'],
          (offer) => (
            id: uuid(offer['quotationId']),
            supplier: text(offer['supplierName']),
            paymentTerms: offer['paymentTerms'] as String?,
            items: _list<ComparisonLine>(offer['items'], (item) {
              final rfqItemId = uuid(item['rfqItemId']);
              final quantity = text(item['offeredQuantity']);
              final line = byId[rfqItemId];
              if (line == null ||
                  selectionQuantity(line.remaining) == null ||
                  selectionQuantity(quantity) == null) {
                invalidProjectResponse();
              }
              return (
                id: uuid(item['quotationItemId']),
                rfqItemId: rfqItemId,
                name: text(item['materialName']),
                unit: text(item['unit']),
                quantity: quantity,
                price: text(item['unitPrice']),
                days: item['estimatedDeliveryDays'] as int?,
              );
            }),
          ),
        );
        return (
          rfqId: id,
          title: text(row['title']),
          status: text(row['rfqStatus']),
          currency: text(row['currencyCode']),
          etag: tag,
          deadline: utcDate(row['submissionDeadline']),
          canIssue: row['canIssue'] as bool,
          demand: byId,
          offers: offers,
        );
      });

  Future<OrderDetail> issue(
    OrderComparison comparison,
    ComparisonOffer offer,
    List<SelectedLine> selected,
    RequestCancellation cancel,
  ) {
    if (!_tag.hasMatch(comparison.etag)) {
      throw const PurchaseOrderFailure(status: 428);
    }
    return _call(
      '/rfqs/${uuid(comparison.rfqId)}/purchase-orders',
      cancel,
      (response) => _detail(response.data),
      method: 'POST',
      ifMatch: comparison.etag,
      body: {
        'quotationId': offer.id,
        'items': [
          for (final line in selected)
            {'quotationItemId': line.id, 'orderedQuantity': line.quantity},
        ],
      },
    );
  }

  Future<ProjectPage<OrderSummary>> list(
    bool supplier,
    int page,
    RequestCancellation cancel,
  ) => _call(
    '${supplier ? _supplierPath : _buyerPath}?page=$page',
    cancel,
    (response) => ProjectPage.fromJson(response.data, _summary),
  );

  Future<OrderDetail> detail(
    bool supplier,
    String orderId,
    RequestCancellation cancel,
  ) => _call(
    '${supplier ? _supplierPath : _buyerPath}/${uuid(orderId)}',
    cancel,
    (response) => _detail(response.data, uuid(orderId)),
  );

  OrderDetail _detail(Object? json, [String? expectedId]) {
    final row = object(json);
    final order = _summary(row['order']);
    if (expectedId != null && order.id != expectedId) invalidProjectResponse();
    return (
      order: order,
      items: _list<OrderLine>(
        row['items'],
        (item) => (
          name: text(item['materialName']),
          unit: text(item['unit']),
          quantity: text(item['orderedQuantity']),
          price: text(item['unitPrice']),
          total: text(item['lineTotal']),
          days: item['estimatedDeliveryDays'] as int?,
          specification: item['specification'] as String?,
        ),
      ),
      total: text(row['total']),
      paymentTerms: row['paymentTerms'] as String?,
    );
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
      throw PurchaseOrderFailure(status: failure.status, code: failure.code);
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const PurchaseOrderFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }
}
