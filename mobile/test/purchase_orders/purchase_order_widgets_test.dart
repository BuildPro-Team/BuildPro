import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const _rfqId = '019a2f32-1234-7000-8000-000000000640';
const _quoteId = '019a2f32-1234-7000-8000-000000000641';
const _lineId = '019a2f32-1234-7000-8000-000000000642';
const _itemId = '019a2f32-1234-7000-8000-000000000643';
const _orderId = '019a2f32-1234-7000-8000-000000000644';
const _foreignId = '019a2f32-1234-7000-8000-000000000645';
const _comparisonPath = '/rfqs/$_rfqId/quotation-comparison';
const _issuePath = '/rfqs/$_rfqId/purchase-orders';
const _number = 'PO-019A2F32123470008000000000000644';
const _timestamp = '2026-11-27T18:00:00Z';

class _OrderApi extends ProjectFakeApi {
  _OrderApi(this.role) : super(roles: [role]);
  final String role;
  int version = 0;
  bool issued = false;
  String get etag =>
      '"po-selection-v1.${version.toRadixString(16).padLeft(64, '0')}"';
  final writes = <({String path, String? tag, Map<String, Object?>? body})>[];
  final orderReads = <String>[];

  static const summary = {
    'purchaseOrderId': _orderId,
    'poNumber': _number,
    'rfqTitle': 'Harbor expansion',
    'supplierName': 'Atlas Supply',
    'currencyCode': 'ILS',
    'status': 'ISSUED',
    'orderedAt': _timestamp,
  };

  static const order = {
    'order': summary,
    'items': [
      {
        'materialName': 'Cement',
        'unit': 'bag',
        'orderedQuantity': '2.250',
        'unitPrice': '0.0101',
        'lineTotal': '0.022725',
        'estimatedDeliveryDays': 2,
      },
    ],
    'paymentTerms': 'Net 30',
    'total': '0.022725',
  };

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
    if (path == _comparisonPath) {
      return ResourceResponse({
        'rfqId': _rfqId,
        'title': 'Harbor expansion',
        'rfqStatus': 'ISSUED',
        'currencyCode': 'ILS',
        'submissionDeadline': _timestamp,
        'canIssue': role == 'PROCUREMENT_OFFICER',
        'demand': [
          {
            'rfqItemId': _itemId,
            'materialName': 'Cement',
            'unit': 'bag',
            'requestedQuantity': '5.000',
            'remainingQuantity': issued ? '2.750' : '5.000',
          },
        ],
        'offers': [
          if (!issued)
            {
              'quotationId': _quoteId,
              'supplierName': 'Atlas Supply',
              'paymentTerms': 'Net 30',
              'items': [
                {
                  'quotationItemId': _lineId,
                  'rfqItemId': _itemId,
                  'materialName': 'Cement',
                  'unit': 'bag',
                  'offeredQuantity': '2.500',
                  'unitPrice': '0.0101',
                  'estimatedDeliveryDays': 2,
                },
              ],
            },
        ],
      }, etag);
    }
    if (path == _issuePath && method == 'POST') {
      writes.add((path: path, tag: ifMatch, body: body));
      if (ifMatch != etag) throw const ResourceFailure(status: 412);
      issued = true;
      version++;
      return const ResourceResponse(order, null);
    }
    if (path.contains('/purchase-orders')) {
      orderReads.add(path);
      final prefix = role == 'SUPPLIER'
          ? '/supplier/purchase-orders'
          : '/purchase-orders';
      if (path == '$prefix?page=1') {
        return const ResourceResponse({
          'data': [summary],
          'page': {'number': 1, 'size': 25, 'totalItems': 1, 'totalPages': 1},
        }, null);
      }
      if (path == '$prefix/$_orderId') {
        return const ResourceResponse(order, null);
      }
      throw const ResourceFailure(status: 404);
    }
    return super.resource(
      secret,
      path,
      method: method,
      body: body,
      ifMatch: ifMatch,
      cancellation: cancellation,
    );
  }
}

void main() {
  testWidgets(
    'Officer confirms partial issuance with a fresh comparison ETag',
    (tester) async {
      tester.view.physicalSize = const Size(390, 850);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = _OrderApi('PROCUREMENT_OFFICER');
      await start(tester, api, path: _comparisonPath);
      expect(find.textContaining('0.0101 ILS per bag'), findsOneWidget);
      expect(find.text('Payment terms · Net 30'), findsOneWidget);

      await tap(tester, 'Select offer from Atlas Supply');
      final quantity = find.widgetWithText(
        TextFormField,
        'Ordered quantity for Cement',
      );
      await tester.ensureVisible(quantity);
      await tester.enterText(quantity, '2.501');
      await tap(tester, 'Review order');
      expect(
        find.textContaining('within the offered and remaining'),
        findsOneWidget,
      );
      expect(api.writes, isEmpty);

      final originalTag = api.etag;
      api.version++;
      final freshTag = api.etag;
      Future<void> confirm() async {
        await tester.ensureVisible(quantity);
        await tester.enterText(quantity, '2.250');
        await tap(tester, 'Review order');
        await tap(tester, 'Confirm issue');
      }

      await confirm();
      expect(find.textContaining('The comparison changed'), findsOneWidget);
      await tap(tester, 'Reload comparison');
      await tap(tester, 'Select offer from Atlas Supply');
      await confirm();
      expect(find.text(_number), findsOneWidget);
      expect(find.text('Total · 0.022725 ILS'), findsOneWidget);
      expect(api.writes.map((write) => write.tag), [originalTag, freshTag]);
      expect(api.writes.last.body, {
        'quotationId': _quoteId,
        'items': [
          {'quotationItemId': _lineId, 'orderedQuantity': '2.250'},
        ],
      });
    },
  );

  testWidgets('Manager reads comparison without selection controls', (
    tester,
  ) async {
    final api = _OrderApi('MANAGER');
    await start(tester, api, path: _comparisonPath);
    expect(find.text('Payment terms · Net 30'), findsOneWidget);
    expect(find.text('Select offer from Atlas Supply'), findsNothing);
    expect(api.writes, isEmpty);
  });

  testWidgets(
    'Supplier opens the own-order list and gets an opaque missing response',
    (tester) async {
      final visible = _OrderApi('SUPPLIER');
      await start(tester, visible, path: '/supplier/purchase-orders');
      await tester.tap(find.text(_number));
      await tester.pumpAndSettle();
      expect(find.text('Total · 0.022725 ILS'), findsOneWidget);
      expect(visible.orderReads, [
        '/supplier/purchase-orders?page=1',
        '/supplier/purchase-orders/$_orderId',
      ]);
    },
  );

  testWidgets('Supplier cannot see an order outside its resource scope', (
    tester,
  ) async {
    final denied = _OrderApi('SUPPLIER');
    await start(tester, denied, path: '/supplier/purchase-orders/$_foreignId');
    expect(find.textContaining('unavailable to your account'), findsOneWidget);
    expect(find.text(_number), findsNothing);
  });
  testWidgets('Ineligible role never requests purchase order details', (
    tester,
  ) async {
    final denied = _OrderApi('SITE_ENGINEER');
    await start(tester, denied, path: '/purchase-orders/$_orderId');
    expect(find.text('Purchase order access unavailable'), findsOneWidget);
    expect(denied.orderReads, isEmpty);
  });
}
