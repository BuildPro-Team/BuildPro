import '../../authentication/data/auth_models.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';

bool canViewBuyerDeliveries(CurrentSession session) =>
    session.organizationId != null &&
    session.roles.any(
      (role) => const [
        'MANAGER',
        'PROCUREMENT_OFFICER',
        'SITE_ENGINEER',
      ].contains(role),
    );

final _tag = RegExp(r'^"delivery-v1\.[0-9a-f]{64}"$');

class DeliveryFailure extends ProjectFailure {
  const DeliveryFailure({super.status, super.code});

  @override
  String get message => switch (code) {
    'DELIVERY_SHIPMENT_CAPACITY' =>
      'One shipment quantity exceeds the available amount. Reload the order.',
    'DELIVERY_UNRECONCILED' => 'Discrepancy quantities must explain the unaccepted portion of the shipment.',
    'DELIVERY_ALREADY_RECEIVED' =>
      'This line already has a confirmed receipt. Reload the shipment.',
    'DELIVERY_STATE_CONFLICT' =>
      'The shipment status prevents this action. Reload the shipment.',
    'DELIVERY_PROJECT_INACTIVE' =>
      'The Project is completed. New shipments are unavailable.',
    _ => switch (status) {
      401 => 'Your session has ended. Sign in again.',
      403 || 404 => 'This delivery resource is unavailable to your account.',
      412 || 428 => 'Delivery information changed. Reload before retrying.',
      422 => 'Check the quantities and discrepancy details.',
      _ => 'The result could not be confirmed. Reload before trying again.',
    },
  };
}

typedef DeliveryOrder = ({
  String id,
  String number,
  String title,
  String supplier,
});
typedef Shipment = ({
  String id,
  DeliveryOrder order,
  String status,
  String? expectedDate,
  DateTime? dispatchedAt,
  DateTime? deliveredAt,
  int itemCount,
  int confirmedCount,
});
typedef FulfillmentLine = ({
  String id,
  String name,
  String unit,
  String? specification,
  String ordered,
  String shipped,
  String received,
  String accepted,
  String remaining,
  String available,
});
typedef Discrepancy = ({String type, String quantity, String? description});
typedef ShipmentLine = ({
  String id,
  String orderItemId,
  String name,
  String unit,
  String? specification,
  String shipped,
  String? received,
  String? accepted,
  String? receiverName,
  DateTime? receivedAt,
  List<Discrepancy> discrepancies,
});
typedef ShipmentView = ({
  String etag,
  Shipment shipment,
  List<ShipmentLine> items,
  List<FulfillmentLine> fulfillment,
  bool canSetDate,
  bool canDispatch,
  bool canArrive,
  bool canReceive,
});
typedef FulfillmentView = ({
  String etag,
  DeliveryOrder order,
  List<FulfillmentLine> lines,
  List<Shipment> shipments,
  bool canCreate,
});

List<T> _rows<T>(Object? value, T Function(Object?) parse) => value is List
    ? List<T>.unmodifiable(value.map(parse))
    : invalidProjectResponse();

DateTime? _time(Object? value) => value == null ? null : utcDate(value);

DeliveryOrder _order(Object? json) {
  final row = object(json);
  return (
    id: uuid(row['purchaseOrderId']),
    number: text(row['poNumber']),
    title: text(row['rfqTitle']),
    supplier: text(row['supplierName']),
  );
}

Shipment _shipment(Object? json) {
  final row = object(json);
  return (
    id: uuid(row['deliveryId']),
    order: _order(row['order']),
    status: text(row['status']),
    expectedDate: row['expectedDeliveryDate'] as String?,
    dispatchedAt: _time(row['dispatchedAt']),
    deliveredAt: _time(row['deliveredAt']),
    itemCount: row['itemCount'] as int,
    confirmedCount: row['confirmedCount'] as int,
  );
}

FulfillmentLine _balance(Object? json) {
  final row = object(json);
  return (
    id: uuid(row['purchaseOrderItemId']),
    name: text(row['materialName']),
    unit: text(row['unit']),
    specification: row['specification'] as String?,
    ordered: text(row['orderedQuantity']),
    shipped: text(row['shippedQuantity']),
    received: text(row['receivedQuantity']),
    accepted: text(row['acceptedQuantity']),
    remaining: text(row['remainingQuantity']),
    available: text(row['availableToShip']),
  );
}

ShipmentLine _line(Object? json) {
  final row = object(json);
  return (
    id: uuid(row['deliveryItemId']),
    orderItemId: uuid(row['purchaseOrderItemId']),
    name: text(row['materialName']),
    unit: text(row['unit']),
    specification: row['specification'] as String?,
    shipped: text(row['shippedQuantity']),
    received: row['receivedQuantity'] as String?,
    accepted: row['acceptedQuantity'] as String?,
    receiverName: row['receiverName'] as String?,
    receivedAt: _time(row['receivedAt']),
    discrepancies: _rows(row['discrepancies'], (json) {
      final diff = object(json);
      return (
        type: text(diff['type']),
        quantity: text(diff['affectedQuantity']),
        description: diff['description'] as String?,
      );
    }),
  );
}

class DeliveryApi {
  const DeliveryApi(this._request);
  final AuthenticatedRequest _request;
  String _prefix(bool supplier) => supplier ? '/supplier' : '';
  String _delivery(bool supplier, String id) =>
      '${_prefix(supplier)}/deliveries/${uuid(id)}';
  String _orderPath(bool supplier, String id) =>
      '${_prefix(supplier)}/purchase-orders/${uuid(id)}/deliveries';

  Future<ProjectPage<Shipment>> list(
    bool supplier,
    int page,
    RequestCancellation cancel,
  ) => _call(
    '${_prefix(supplier)}/deliveries?page=$page',
    cancel,
    (response) => ProjectPage.fromJson(response.data, _shipment),
  );

  Future<FulfillmentView> fulfillment(
    bool supplier,
    String orderId,
    RequestCancellation cancel,
  ) => _call(_orderPath(supplier, orderId), cancel, (response) {
    final row = object(response.data);
    final order = _order(row['order']);
    if (order.id != uuid(orderId)) invalidProjectResponse();
    return (
      etag: _version(response),
      order: order,
      lines: _rows(row['lines'], _balance),
      shipments: _rows(row['shipments'], _shipment),
      canCreate: row['canCreate'] as bool,
    );
  });

  Future<ShipmentView> detail(
    bool supplier,
    String deliveryId,
    RequestCancellation cancel,
  ) => _call(
    _delivery(supplier, deliveryId),
    cancel,
    (response) => _detail(response, deliveryId),
  );

  Future<ShipmentView> create(
    String orderId,
    String version,
    Map<String, Object?> body,
    RequestCancellation cancel,
  ) => _call(
    _orderPath(true, orderId),
    cancel,
    (response) => _detail(response, null),
    method: 'POST',
    ifMatch: _condition(version),
    body: body,
  );

  Future<ShipmentView> logistics(
    String id,
    String action,
    String version,
    Map<String, Object?>? body,
    RequestCancellation cancel,
  ) => _call(
    '${_delivery(true, id)}/$action',
    cancel,
    (response) => _detail(response, id),
    method: action == 'expected-date' ? 'PUT' : 'POST',
    ifMatch: _condition(version),
    body: body,
  );

  Future<ShipmentView> receive(
    String id,
    String itemId,
    String version,
    Map<String, Object?> body,
    RequestCancellation cancel,
  ) => _call(
    '${_delivery(false, id)}/items/${uuid(itemId)}/receive',
    cancel,
    (response) => _detail(response, id),
    method: 'POST',
    ifMatch: _condition(version),
    body: body,
  );

  ShipmentView _detail(ResourceResponse response, String? deliveryId) {
    final row = object(response.data);
    final shipment = _shipment(row['shipment']);
    if (deliveryId != null && shipment.id != uuid(deliveryId)) {
      invalidProjectResponse();
    }
    return (
      etag: _version(response),
      shipment: shipment,
      items: _rows(row['items'], _line),
      fulfillment: _rows(row['fulfillment'], _balance),
      canSetDate: row['canSetExpectedDate'] as bool,
      canDispatch: row['canDispatch'] as bool,
      canArrive: row['canMarkDelivered'] as bool,
      canReceive: row['canReceive'] as bool,
    );
  }

  String _version(ResourceResponse response) {
    final value = response.etag;
    return value != null && _tag.hasMatch(value)
        ? value
        : invalidProjectResponse();
  }

  String _condition(String value) {
    if (!_tag.hasMatch(value)) throw const DeliveryFailure(status: 428);
    return value;
  }

  Future<T> _call<T>(
    String url,
    RequestCancellation cancel,
    T Function(ResourceResponse) parse, {
    String method = 'GET',
    String? ifMatch,
    Map<String, Object?>? body,
  }) async {
    try {
      final response = await _request(
        url,
        method: method,
        ifMatch: ifMatch,
        body: body,
        cancellation: cancel,
      );
      cancel.check();
      return parse(response);
    } on ResourceFailure catch (failure) {
      throw DeliveryFailure(status: failure.status, code: failure.code);
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const DeliveryFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }
}
