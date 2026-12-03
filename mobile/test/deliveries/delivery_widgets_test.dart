import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const _po = '019a2f32-1234-7000-8000-000000000740';
const _poItem = '019a2f32-1234-7000-8000-000000000741';
const _delivery = '019a2f32-1234-7000-8000-000000000742';
const _item = '019a2f32-1234-7000-8000-000000000743';
const _buyerDelivery = '/deliveries/$_delivery';
const _supplierOrder = '/supplier/purchase-orders/$_po/deliveries';
const _supplierDelivery = '/supplier/deliveries/$_delivery';
const _receipt = '$_buyerDelivery/items/$_item/receive';
const _when = '2026-11-28T06:00:00Z';

class _DeliveryApi extends ProjectFakeApi {
  _DeliveryApi(this.role) : super(roles: [role]);
  final String role;
  bool foreign = false, created = false, received = false;
  String status = 'DELIVERED';
  int deliveryVersion = 1;
  String get tag =>
      '"delivery-v1.${deliveryVersion.toRadixString(16).padLeft(64, '0')}"';
  final commands =
      <
        ({String path, String method, String? tag, Map<String, Object?>? body})
      >[];

  static const _order = {
    'purchaseOrderId': _po,
    'poNumber': 'PO-019A2F32123470008000000000000740',
    'rfqTitle': 'Harbor expansion',
    'supplierName': 'Atlas Supply',
  };
  Map<String, Object?> get _summary => {
    'deliveryId': _delivery,
    'order': _order,
    'status': status,
    'expectedDeliveryDate': '2026-12-01',
    'dispatchedAt': status == 'PREPARING' ? null : _when,
    'deliveredAt': status == 'DELIVERED' ? _when : null,
    'itemCount': 1,
    'confirmedCount': received ? 1 : 0,
  };
  List<Object> get _totals => [
    {
      'purchaseOrderItemId': _poItem,
      'materialName': 'Cement',
      'unit': 'bag',
      'orderedQuantity': '5.000',
      'shippedQuantity': status == 'PREPARING' ? '0' : '2.500',
      'receivedQuantity': received ? '3.000' : '0',
      'acceptedQuantity': received ? '1.500' : '0',
      'remainingQuantity': received ? '3.500' : '5.000',
      'availableToShip': created && !received ? '2.500' : '3.500',
    },
  ];

  ResourceResponse _snapshot(bool supplier) => ResourceResponse({
    'shipment': _summary,
    'items': [
      {
        'deliveryItemId': _item,
        'purchaseOrderItemId': _poItem,
        'materialName': 'Cement',
        'unit': 'bag',
        'shippedQuantity': '2.500',
        'receivedQuantity': received ? '3.000' : null,
        'acceptedQuantity': received ? '1.500' : null,
        'receivedAt': received ? _when : null,
        'receiverName': !supplier && received ? 'Site Engineer' : null,
        'discrepancies': received
            ? [
                {
                  'type': 'DAMAGED',
                  'affectedQuantity': '1.000',
                  'description': supplier ? null : 'Wet bags',
                },
                {'type': 'EXCESS', 'affectedQuantity': '0.500'},
              ]
            : [],
      },
    ],
    'fulfillment': _totals,
    'canSetExpectedDate': supplier && status == 'PREPARING',
    'canDispatch': supplier && status == 'PREPARING',
    'canMarkDelivered': supplier && status == 'DISPATCHED',
    'canReceive': role == 'SITE_ENGINEER' && !received,
  }, tag);

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    cancellation.check();
    if (!path.contains('/deliveries')) {
      return super.resource(
        secret,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
    }
    if (foreign) throw const ResourceFailure(status: 404);
    if (method == 'GET') {
      if (path == _supplierOrder) {
        return ResourceResponse({
          'order': _order,
          'lines': _totals,
          'shipments': created ? [_summary] : [],
          'canCreate': true,
        }, tag);
      }
      return _snapshot(path.startsWith('/supplier/'));
    }
    commands.add((path: path, method: method, tag: ifMatch, body: body));
    if (ifMatch != tag) throw const ResourceFailure(status: 412);
    switch (path) {
      case _supplierOrder:
        created = true;
        status = 'PREPARING';
      case '$_supplierDelivery/dispatch':
        status = 'DISPATCHED';
      case '$_supplierDelivery/deliver':
        status = 'DELIVERED';
      case _receipt:
        received = true;
      default:
        throw const ResourceFailure(status: 404);
    }
    deliveryVersion++;
    return _snapshot(path.startsWith('/supplier/'));
  }
}

Future<void> _type(WidgetTester tester, String label, String value) async {
  final input = find.widgetWithText(TextFormField, label);
  await tester.ensureVisible(input);
  await tester.enterText(input, value);
  await tester.pumpAndSettle();
}

void main() {
  testWidgets(
    'Engineer confirms actual excess and damage with an immutable receipt',
    (tester) async {
      tester.view.physicalSize = const Size(390, 1200);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = _DeliveryApi('SITE_ENGINEER');
      await start(tester, api, path: _buyerDelivery);
      await tap(tester, 'Receive Cement');
      await _type(tester, 'Actual received quantity', '3.000');
      await _type(tester, 'Accepted quantity', '1.500');
      await tap(tester, 'Review receipt');
      expect(
        find.textContaining('Account for the unaccepted portion'),
        findsOneWidget,
      );
      expect(api.commands, isEmpty);

      await tester.tap(find.text('Discrepancies in the unaccepted portion'));
      await tester.pumpAndSettle();
      await _type(tester, 'Damaged quantity', '1.000');
      await _type(tester, 'Damaged description (optional)', 'Wet bags');
      final version = api.tag;
      await tap(tester, 'Review receipt');
      await tap(tester, 'Confirm receipt');
      expect(find.text('Received 3.000 · Accepted 1.500 bag'), findsOneWidget);
      expect(find.text('Excess · 0.500 bag'), findsOneWidget);
      expect(find.text('Receive Cement'), findsNothing);
      final command = api.commands.single;
      expect(command.path, _receipt);
      expect(command.tag, version);
      expect(command.body, {
        'receivedQuantity': '3.000',
        'acceptedQuantity': '1.500',
        'discrepancies': [
          {
            'type': 'DAMAGED',
            'affectedQuantity': '1.000',
            'description': 'Wet bags',
          },
        ],
      });
    },
  );

  testWidgets(
    'Supplier creates a partial shipment, dispatches it and records arrival',
    (tester) async {
      final api = _DeliveryApi('SUPPLIER');
      await start(tester, api, path: _supplierOrder);
      await tap(tester, 'Create shipment');
      await _type(tester, 'Shipment quantity for Cement', '2.500');
      await tap(tester, 'Save shipment');
      expect(find.text('Preparing · 0 of 1 lines received'), findsOneWidget);
      await tap(tester, 'Dispatch shipment');
      await tap(tester, 'Confirm dispatch');
      await tap(tester, 'Mark delivered');
      await tap(tester, 'Confirm arrival');
      expect(find.text('Delivered · 0 of 1 lines received'), findsOneWidget);
      expect(find.text('Receive Cement'), findsNothing);
      expect(api.commands.map((command) => command.path), [
        _supplierOrder,
        '$_supplierDelivery/dispatch',
        '$_supplierDelivery/deliver',
      ]);
      expect(api.commands.map((command) => command.tag).toSet(), hasLength(3));
    },
  );

  testWidgets('Foreign supplier receives an opaque denial', (tester) async {
    final api = _DeliveryApi('SUPPLIER')..foreign = true;
    await start(tester, api, path: _supplierDelivery);
    expect(find.textContaining('unavailable to your account'), findsOneWidget);
    expect(find.text('Cement'), findsNothing);
  });
}
