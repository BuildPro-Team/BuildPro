import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const rfqId = '019a2f32-1234-7000-8000-000000000201';
const sourceId = '019a2f32-1234-7000-8000-000000000202';
const itemId = '019a2f32-1234-7000-8000-000000000203';
const supplierId = '019a2f32-1234-7000-8000-000000000204';

Map<String, Object?> page(List<Object?> data) => {
  'data': data,
  'page': {
    'number': 1,
    'size': 25,
    'totalItems': data.length,
    'totalPages': data.isEmpty ? 0 : 1,
  },
};

class RfqFakeApi extends ProjectFakeApi {
  RfqFakeApi({required this.supplier})
    : status = supplier ? 'ISSUED' : 'DRAFT',
      super(roles: [supplier ? 'SUPPLIER' : 'PROCUREMENT_OFFICER']);

  final bool supplier;
  String status;
  String title = 'Cement supply';
  String sourceQuantity = '2.500';
  int version = 1;
  final writes =
      <
        ({String method, String path, String? tag, Map<String, Object?>? body})
      >[];
  String get etag => '"rfq-v1.${version.toRadixString(16).padLeft(64, '0')}"';

  Map<String, Object?> get summary => {
    'rfqId': rfqId,
    'title': title,
    'status': status,
    'currencyCode': 'ILS',
    'submissionDeadline': DateTime.now()
        .toUtc()
        .add(const Duration(days: 3))
        .toIso8601String(),
  };

  Map<String, Object?> get item => {
    'rfqItemId': itemId,
    'materialName': 'Synthetic cement',
    'requestedQuantity': sourceQuantity,
    'unit': 'bag',
    'specification': 'Grade 42',
    'requiredDeliveryDate': null,
  };

  ResourceResponse detail() => ResourceResponse({
    ...summary,
    'items': [item],
    if (!supplier) ...{
      'projectId': projectId,
      'sources': [
        {
          'rfqItemId': itemId,
          'materialRequestId': sourceId,
          'materialRequestItemId': sourceId,
          'allocatedQuantity': sourceQuantity,
        },
      ],
      'suppliers': [
        {
          'supplierId': supplierId,
          'companyName': 'Synthetic Supply Co.',
          'status': switch (status) {
            'DRAFT' => 'PENDING',
            'CANCELLED' => 'REVOKED',
            _ => 'INVITED',
          },
        },
      ],
      'canEdit': status == 'DRAFT',
      'canIssue': status == 'DRAFT',
      'canCancel': status != 'CANCELLED',
    },
  }, supplier ? null : etag);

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
    final uri = Uri.parse(path);
    if (uri.path == '/supplier/rfqs') {
      return ResourceResponse(page(status == 'ISSUED' ? [summary] : []), null);
    }
    if (uri.path == '/supplier/rfqs/$rfqId') {
      if (status != 'ISSUED') throw const ResourceFailure(status: 404);
      return detail();
    }
    if (uri.path == '/rfqs/$rfqId' && method == 'GET') return detail();
    if (uri.path.endsWith('/rfq-source-items')) {
      return ResourceResponse(
        page([
          {
            'materialRequestItemId': sourceId,
            'materialRequestId': sourceId,
            'materialName': 'Synthetic cement',
            'approvedQuantity': '10.000',
            'availableQuantity': '10.000',
            'unit': 'bag',
            'specification': 'Grade 42',
          },
        ]),
        null,
      );
    }
    if (uri.path == '/suppliers') {
      return ResourceResponse(
        page([
          {'supplierId': supplierId, 'companyName': 'Synthetic Supply Co.'},
        ]),
        null,
      );
    }
    if (uri.path.startsWith('/rfqs/$rfqId')) {
      writes.add((method: method, path: uri.path, tag: ifMatch, body: body));
      if (etag != ifMatch) throw const ResourceFailure(status: 412);
      if (uri.path.endsWith('/issue')) status = 'ISSUED';
      if (uri.path.endsWith('/cancel')) status = 'CANCELLED';
      if (method == 'PUT') title = body!['title'] as String;
      version++;
      return detail();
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
    'Procurement edits, issues and cancels through the authenticated RFQ route',
    (tester) async {
      tester.view.physicalSize = const Size(390, 850);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = RfqFakeApi(supplier: false);
      await start(tester, api, path: '/rfqs/$rfqId');

      await tap(tester, 'Edit draft');
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Title'),
        'Harbor cement supply',
      );
      await tap(tester, 'Save draft');
      expect(find.text('Harbor cement supply'), findsOneWidget);
      expect(api.writes.first.method, 'PUT');
      expect(
        (api.writes.first.body!['sources'] as List).single['allocatedQuantity'],
        '2.500',
      );

      await tap(tester, 'Issue RFQ');
      await tap(tester, 'Confirm issue');
      expect(find.text('Issued'), findsOneWidget);
      expect(find.text('Edit draft'), findsNothing);
      await tap(tester, 'Cancel RFQ');
      await tap(tester, 'Confirm cancellation');
      expect(find.text('Cancelled'), findsOneWidget);
      expect(find.text('Revoked'), findsOneWidget);
      expect(api.writes.map((row) => row.tag).toSet(), hasLength(3));
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets(
    'Reloading a stale RFQ draft replaces form values before updating its tag',
    (tester) async {
      tester.view.physicalSize = const Size(390, 850);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = RfqFakeApi(supplier: false);
      await start(tester, api, path: '/rfqs/$rfqId');
      await tap(tester, 'Edit draft');
      final title = find.widgetWithText(TextFormField, 'Title');
      await tester.enterText(title, 'Unsaved local title');
      api.title = 'Saved remote title';
      api.sourceQuantity = '4.000';
      api.version++;
      final remoteTag = api.etag;

      await tap(tester, 'Save draft');
      expect(find.text('Unsaved local title'), findsOneWidget);
      await tap(tester, 'Reload latest RFQ');
      await tap(tester, 'Reload');
      expect(find.text('Saved remote title'), findsOneWidget);
      expect(find.text('4.000'), findsOneWidget);

      await tap(tester, 'Save draft');
      expect(api.writes.last.tag, remoteTag);
      expect(api.writes.last.body!['title'], 'Saved remote title');
      expect((api.writes.last.body!['sources'] as List).single['allocatedQuantity'], '4.000');
    },
  );

  testWidgets(
    'Supplier sees only issued terms and loses the detail on revocation',
    (tester) async {
      final api = RfqFakeApi(supplier: true);
      await start(tester, api, path: '/supplier/rfqs');
      await tester.tap(find.text('Cement supply'));
      await tester.pumpAndSettle();
      expect(find.text('Synthetic cement'), findsOneWidget);
      expect(find.text('Invited suppliers'), findsNothing);
      expect(find.text('Issue RFQ'), findsNothing);
      api.status = 'CANCELLED';
      await tap(tester, 'Reload latest RFQ');
      expect(
        find.textContaining('unavailable to your account'),
        findsOneWidget,
      );
      expect(find.text('Synthetic cement'), findsNothing);
      expect(api.writes, isEmpty);
    },
  );
}
