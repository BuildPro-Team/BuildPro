import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const rfqId = '019a2f32-1234-7000-8000-000000000501';
const quotationId = '019a2f32-1234-7000-8000-000000000502';
const itemId = '019a2f32-1234-7000-8000-000000000503';
const otherId = '019a2f32-1234-7000-8000-000000000504';
const workspacePath = '/supplier/rfqs/$rfqId/quotations';
const quotationPath = '/supplier/quotations/$quotationId';
final submission = DateTime.now().toUtc().toIso8601String();

class QuotationFakeApi extends ProjectFakeApi {
  QuotationFakeApi({required this.supplier})
    : super(roles: [supplier ? 'SUPPLIER' : 'PROCUREMENT_OFFICER']);

  final bool supplier;
  bool revoked = false;
  Map<String, Object?>? draft;
  bool submitted = false;
  int version = 1;
  final writes =
      <
        ({String method, String path, String? tag, Map<String, Object?>? body})
      >[];
  String get etag => '"quote-v1.${version.toRadixString(16).padLeft(64, '0')}"';

  Map<String, Object?> get terms => {
    'quotationId': quotationId,
    'rfqId': rfqId,
    'currencyCode': 'ILS',
    'paymentTerms': draft?['paymentTerms'] ?? 'Net 30',
    'submittedAt': supplier && !submitted ? null : submission,
    'canEdit': supplier && !submitted,
    'canSubmit': supplier && !submitted,
    'items': [
      if (draft != null)
        for (final row in draft!['items'] as List)
          {
            'materialName': 'Cement',
            'unit': 'bag',
            ...(row as Map<String, Object?>),
          }
      else
        {
          'rfqItemId': itemId,
          'materialName': 'Cement',
          'unit': 'bag',
          'offeredQuantity': '2.500',
          'unitPrice': '0.0101',
          'estimatedDeliveryDays': 2,
        },
    ],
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
    if (!supplier && path == '/quotations/$quotationId') {
      return ResourceResponse({
        ...terms,
        'title': 'Harbor supplies',
        'rfqStatus': 'CANCELLED',
        'supplierName': 'Harbor Supply',
      }, null);
    }
    if (!path.contains('/quotations')) {
      return super.resource(
        secret,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
    }
    if (revoked) throw const ResourceFailure(status: 404);
    if (path == workspacePath && method == 'GET') {
      return ResourceResponse({
        'rfqId': rfqId,
        'title': 'Harbor supplies',
        'currencyCode': 'ILS',
        'submissionDeadline': DateTime.now()
            .toUtc()
            .add(const Duration(days: 3))
            .toIso8601String(),
        'quotationId': draft == null ? null : quotationId,
        'canCreate': draft == null,
        'items': [
          {
            'rfqItemId': itemId,
            'materialName': 'Cement',
            'requestedQuantity': '5.000',
            'unit': 'bag',
          },
          {
            'rfqItemId': otherId,
            'materialName': 'Rebar',
            'requestedQuantity': '2',
            'unit': 'ton',
          },
        ],
      }, null);
    }
    if (path == quotationPath && method == 'GET') {
      return ResourceResponse(terms, etag);
    }
    writes.add((method: method, path: path, tag: ifMatch, body: body));
    if (path != workspacePath && etag != ifMatch) {
      throw const ResourceFailure(status: 412);
    }
    if (path.endsWith('/submit')) {
      submitted = true;
    } else {
      draft = body;
    }
    if (path != workspacePath) version++;
    return ResourceResponse(terms, etag);
  }
}

void main() {
  testWidgets(
    'Supplier saves partial exact terms, submits and loses access on revocation',
    (tester) async {
      tester.view.physicalSize = const Size(390, 850);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = QuotationFakeApi(supplier: true);
      await start(tester, api, path: workspacePath);
      await tap(tester, 'Create draft quotation');
      await tester.tap(find.text('Cement · line 1'));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Cement · line 1 quantity (bag)'),
        '2.500',
      );
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Cement · line 1 unit price (ILS)'),
        '0.0101',
      );
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Payment terms (optional)'),
        'Net 30',
      );
      await tap(tester, 'Save draft quotation');
      expect(find.text('Draft quotation'), findsOneWidget);
      expect(api.writes.first.method, 'POST');
      final line = (api.writes.first.body!['items'] as List).single;
      expect(line['offeredQuantity'], '2.500');
      expect(line['unitPrice'], '0.0101');

      await tap(tester, 'Submit quotation');
      await tap(tester, 'Confirm submission');
      expect(find.text('Submitted quotation'), findsOneWidget);
      expect(find.text('Edit draft quotation'), findsNothing);
      expect(api.writes.last.tag, matches(r'^"quote-v1\.[a-f0-9]{64}"$'));

      api.revoked = true;
      await tap(tester, 'Reload latest quotation');
      expect(
        find.textContaining('unavailable to your account'),
        findsOneWidget,
      );
      expect(find.text('Payment terms · Net 30'), findsNothing);
    },
  );

  testWidgets(
    'Buyer sees cancelled RFQ quotation history without edit controls',
    (tester) async {
      final api = QuotationFakeApi(supplier: false);
      await start(tester, api, path: '/quotations/$quotationId');
      expect(find.textContaining('Cancelled RFQ'), findsOneWidget);
      expect(find.text('Supplier · Harbor Supply'), findsOneWidget);
      expect(find.text('Payment terms · Net 30'), findsOneWidget);
      expect(find.text('Submit quotation'), findsNothing);
    },
  );
}
