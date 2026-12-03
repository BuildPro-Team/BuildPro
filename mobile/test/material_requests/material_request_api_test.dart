import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_api.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:buildpro_mobile/features/project_management/data/project_models.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/fixtures.dart';
import 'material_request_fakes.dart';

typedef Call = ({
  String path,
  String method,
  Map<String, Object?>? body,
  String? ifMatch,
  RequestCancellation? cancellation,
});

(MaterialRequestApprovalApi, List<Call>) harness(
  ResourceResponse Function(String path, String method) respond,
) {
  final calls = <Call>[];
  Future<ResourceResponse> request(
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    RequestCancellation? cancellation,
  }) async {
    calls.add((
      path: path,
      method: method,
      body: body,
      ifMatch: ifMatch,
      cancellation: cancellation,
    ));
    return respond(path, method);
  }

  return (MaterialRequestApprovalApi(request), calls);
}

Map<String, dynamic> line([Map<String, dynamic> overrides = const {}]) => {
  'materialRequestItemId': '019a2f32-1234-7000-8000-000000000030',
  'materialId': cementId,
  'materialName': 'Synthetic cement',
  'requestedQuantity': '250.500',
  'unit': 'bag',
  'specification': null,
  ...overrides,
};

void main() {
  final cancel = RequestCancellation();
  final changedTag = '"mr-v1.${'B' * 42}A"';

  test(
    'draft decisions send only comments and If-Match through the auth owner',
    () async {
      for (final (action, path, status, comment) in [
        (MaterialRequestDecisionAction.approve, 'approve', 'APPROVED', null),
        (
          MaterialRequestDecisionAction.reject,
          'reject',
          'REJECTED',
          'Wrong grade',
        ),
        (
          MaterialRequestDecisionAction.requestModification,
          'request-modification',
          'MODIFICATION_REQUESTED',
          'Check quantity',
        ),
      ]) {
        final (api, calls) = harness(
          (_, _) => ResourceResponse(requestJson(status: status), changedTag),
        );
        final result = await api.decide(
          requestId,
          action,
          comment,
          requestTag,
          cancel,
        );
        expect(result.request.status, status);
        expect(result.etag, changedTag);
        final call = calls.single;
        expect(call.path, '/material-requests/$requestId/$path');
        expect(call.method, 'POST');
        expect(call.body, {'comments': comment});
        expect(call.ifMatch, requestTag);
        expect(call.cancellation, same(cancel));
        await expectLater(
          api.decide(requestId, action, comment, '*', cancel),
          throwsA(
            isA<MaterialRequestFailure>().having(
              (e) => e.status,
              'status',
              428,
            ),
          ),
        );
        expect(calls, hasLength(1));
      }
    },
  );

  test(
    'draft conflict waits for a deliberate retry with fresh detail',
    () async {
      var first = true;
      final (api, calls) = harness((_, method) {
        if (method == 'GET') {
          return ResourceResponse(
            requestJson(status: 'PENDING_APPROVAL'),
            changedTag,
          );
        }
        if (first) {
          first = false;
          throw const ResourceFailure(
            status: 412,
            code: 'MATERIAL_REQUEST_VERSION_CONFLICT',
          );
        }
        return ResourceResponse(requestJson(status: 'REJECTED'), requestTag);
      });
      const action = MaterialRequestDecisionAction.reject;
      const draft = 'Hold until corrected';
      await expectLater(
        api.decide(requestId, action, draft, requestTag, cancel),
        throwsA(
          isA<MaterialRequestFailure>().having(
            (e) => e.conflict,
            'conflict',
            true,
          ),
        ),
      );
      expect(calls, hasLength(1));
      final fresh = await api.detail(requestId, cancel);
      expect(calls.map((x) => x.method), ['POST', 'GET']);
      await api.decide(requestId, action, draft, fresh.etag, cancel);
      expect(calls.last.body, {'comments': draft});
      expect(calls.last.ifMatch, changedTag);
    },
  );

  test(
    'draft decision verifies the target request, state and new revision',
    () async {
      for (final (response, tag) in [
        (requestJson(status: 'REJECTED'), changedTag),
        (
          {...requestJson(status: 'APPROVED'), 'materialRequestId': projectId},
          changedTag,
        ),
        (requestJson(status: 'APPROVED'), requestTag),
      ]) {
        final (api, _) = harness((_, _) => ResourceResponse(response, tag));
        await expectLater(
          api.decide(
            requestId,
            MaterialRequestDecisionAction.approve,
            null,
            requestTag,
            cancel,
          ),
          throwsA(
            isA<MaterialRequestFailure>().having(
              (e) => e.code,
              'code',
              'INVALID_RESPONSE',
            ),
          ),
        );
      }
    },
  );

  test(
    'draft history validates page ownership, audit fields and cancellation',
    () async {
      final row = {
        'materialRequestDecisionId': cementId,
        'materialRequestId': requestId,
        'decidedByUserId': userId,
        'decision': 'APPROVED',
        'comments': null,
        'decidedAt': '2026-11-23T10:05:00.123456Z',
      };
      Map<String, Object?> page(
        Map<String, Object?> entry, {
        int number = 2,
      }) => {
        'data': [entry],
        'page': {'number': number, 'size': 1, 'totalItems': 2, 'totalPages': 2},
      };
      final (api, calls) = harness((_, _) => ResourceResponse(page(row), null));
      final result = await api.history(requestId, cancel, page: 2, pageSize: 1);
      final decision = result.data.single;
      expect(decision.id, cementId);
      expect(decision.decidedByUserId, userId);
      expect(decision.comments, isNull);
      expect(decision.decidedAt.isUtc, isTrue);
      expect(
        calls.single.path,
        '/material-requests/$requestId/decisions?page=2&pageSize=1',
      );
      expect(calls.single.method, 'GET');
      expect(calls.single.ifMatch, isNull);
      expect(calls.single.cancellation, same(cancel));
      for (final bad in [
        page(row, number: 1),
        page({...row, 'materialRequestId': projectId}),
        page({...row, 'decision': 'PENDING_APPROVAL'}),
        page({...row}..remove('comments')),
        page({...row, 'decidedAt': '2026-11-23T10:05:00'}),
        page({...row, 'decidedAt': '2026-02-30T10:05:00Z'}),
        page({...row, 'decidedAt': '2026-11-23T24:00:00Z'}),
        page({...row, 'comments': String.fromCharCode(0xd800)}),
        page({...row, 'comments': 'Invalid\u0000comment'}),
      ]) {
        final (malformed, _) = harness((_, _) => ResourceResponse(bad, null));
        await expectLater(
          malformed.history(requestId, cancel, page: 2, pageSize: 1),
          throwsA(
            isA<MaterialRequestFailure>().having(
              (e) => e.code,
              'code',
              'INVALID_RESPONSE',
            ),
          ),
        );
      }
      await expectLater(
        api.history(requestId, cancel, page: 2147483648, pageSize: 1),
        throwsA(
          isA<MaterialRequestFailure>().having((e) => e.status, 'status', 400),
        ),
      );
      expect(calls, hasLength(1));
      final (cancelled, _) = harness((_, _) => throw const RequestCancelled());
      await expectLater(
        cancelled.history(requestId, cancel),
        throwsA(isA<RequestCancelled>()),
      );
    },
  );

  test(
    'adapters send exact bodies, mandatory If-Match and verify mr-v1',
    () async {
      final (api, calls) = harness(
        (path, method) =>
            ResourceResponse(requestJson(items: [line()]), requestTag),
      );
      final detail = await api.detail(requestId, cancel);
      expect(detail.request.items.single.requestedQuantity, '250.500');
      await api.create(projectId, null, cancel);
      await api.updateRequiredDate(requestId, '2027-01-02', requestTag, cancel);
      await api.addItem(
        requestId,
        materialId: rebarId,
        requestedQuantity: '1.5',
        specification: null,
        etag: requestTag,
        cancellation: cancel,
      );
      await api.changeItem(
        requestId,
        '019a2f32-1234-7000-8000-000000000030',
        {'specification': null},
        requestTag,
        cancel,
      );
      await api.removeItem(
        requestId,
        '019a2f32-1234-7000-8000-000000000030',
        requestTag,
        cancel,
      );
      await api.submit(requestId, requestTag, cancel);
      expect(calls[1].body, {'requiredDate': null});
      expect(calls[1].body!.containsKey('taskId'), isFalse);
      expect(calls[2].body, {'requiredDate': '2027-01-02'});
      expect(calls[3].body, {
        'materialId': rebarId,
        'requestedQuantity': '1.5',
        'specification': null,
      });
      expect(calls[4].body, {'specification': null});
      expect(calls[4].method, 'PATCH');
      expect(calls[5].method, 'DELETE');
      expect(calls[5].body, isNull);
      expect(calls[6].path, '/material-requests/$requestId/submit');
      expect(calls[6].body, isNull);
      for (final call in calls.skip(2)) {
        expect(call.ifMatch, requestTag);
      }
    },
  );

  test('writes without a strong mr-v1 tag fail before any request', () async {
    final (api, calls) = harness(
      (_, _) => ResourceResponse(requestJson(), requestTag),
    );
    for (final bad in [
      'W/$requestTag',
      '"p-v1.${'A' * 43}"',
      'mr-v1.${'A' * 43}',
    ]) {
      await expectLater(
        api.submit(requestId, bad, cancel),
        throwsA(
          isA<MaterialRequestFailure>().having((e) => e.status, 'status', 428),
        ),
      );
    }
    expect(
      () => api.changeItem(
        requestId,
        requestId,
        {'unit': 'kg'},
        requestTag,
        cancel,
      ),
      throwsA(isA<MaterialRequestFailure>()),
    );
    expect(calls, isEmpty);
  });

  test('responses are parsed fail-closed', () async {
    for (final (body, tag) in <(Map<String, dynamic>, String?)>[
      (requestJson(), null),
      (requestJson(status: 'CLOSED'), requestTag),
      (
        requestJson(
          items: [
            line({'requestedQuantity': 1.5}),
          ],
        ),
        requestTag,
      ),
      (
        requestJson(
          items: [
            line({'requestedQuantity': '1e3'}),
          ],
        ),
        requestTag,
      ),
      (
        requestJson(
          items: [
            line(),
            line({'materialRequestItemId': projectId}),
          ],
        ),
        requestTag,
      ),
      ({...requestJson(), 'materialRequestId': projectId}, requestTag),
      ({...requestJson(), 'requiredDate': '01/12/2026'}, requestTag),
      ({...requestJson(), 'createdAt': '2026-11-19T08:00:00'}, requestTag),
    ]) {
      final (api, _) = harness((_, _) => ResourceResponse(body, tag));
      await expectLater(
        api.detail(requestId, cancel),
        throwsA(
          isA<MaterialRequestFailure>().having(
            (e) => e.code,
            'code',
            'INVALID_RESPONSE',
          ),
        ),
      );
    }
  });

  test('quantity, specification and date rules mirror the server', () {
    for (final value in ['1', '0.001', '250.500', '999999999999999.999']) {
      expect(quantityError(value), isNull, reason: value);
    }
    for (final value in [
      '',
      '0',
      '0.000',
      '01',
      '.5',
      '5.',
      '1.0001',
      '1e3',
      '-1',
      '+1',
      ' 1',
      '1,5',
      '1000000000000000',
      '١',
    ]) {
      expect(quantityError(value), isNotNull, reason: value);
    }
    expect(normalizeSpecification('  　 '), isNull);
    expect(normalizeSpecification('  Grade 60 '), 'Grade 60');
    expect(specificationError('😀' * 2000), isNull);
    expect(specificationError('x' * 2001), isNotNull);
    expect(specificationError('a\u0000b'), isNotNull);
    for (final value in [null, '', '2024-02-29', '2026-12-01']) {
      expect(requiredDateError(value), isNull);
    }
    for (final value in ['2026-02-29', '2026-13-01', '2026-1-01']) {
      expect(requiredDateError(value), isNotNull);
    }
  });

  // F54-R01: response dates must be real calendar dates, never normalized.
  final today = DateTime.now();
  String wire(DateTime d) => formatRequiredDate(d);
  const impossible = [
    '2026-02-31',
    '2026-02-30',
    '0000-01-01',
    '9999-12-32',
    '2025-02-29',
    '2026-00-10',
    '2026-13-01',
    '2026-04-31',
    '2026-01-00',
    '1900-02-29',
  ];
  final valid = [
    '0001-01-01',
    '9999-12-31',
    '2024-02-29',
    '2000-02-29',
    '1987-06-15',
    wire(today),
    '2090-07-04',
  ];

  test('required dates are validated as real calendar days', () {
    for (final value in impossible) {
      expect(tryParseRequiredDate(value), isNull, reason: value);
      expect(requiredDateError(value), isNotNull, reason: value);
      expect(
        () => parseRequiredDate(value),
        throwsFormatException,
        reason: value,
      );
    }
    for (final value in valid) {
      final parsed = tryParseRequiredDate(value);
      expect(parsed, isNotNull, reason: value);
      expect(parsed!.isUtc, isFalse);
      expect(formatRequiredDate(parsed), value, reason: value); // exact day
      expect(requiredDateError(value), isNull, reason: value);
    }
  });

  Matcher invalidResponse() => throwsA(
    isA<MaterialRequestFailure>().having(
      (e) => e.code,
      'code',
      'INVALID_RESPONSE',
    ),
  );

  test(
    'impossible dates in detail, list and write responses fail closed',
    () async {
      for (final value in impossible) {
        final body = {...requestJson(), 'requiredDate': value};
        final (detailApi, _) = harness(
          (_, _) => ResourceResponse(body, requestTag),
        );
        await expectLater(
          detailApi.detail(requestId, cancel),
          invalidResponse(),
        );
        final (createApi, _) = harness(
          (_, _) => ResourceResponse(body, requestTag),
        );
        await expectLater(
          createApi.create(projectId, null, cancel),
          invalidResponse(),
        );
        final summary = {...body, 'itemCount': 0}..remove('items');
        final (listApi, _) = harness(
          (_, _) => ResourceResponse(pageJson([summary]), null),
        );
        await expectLater(listApi.list(projectId, cancel), invalidResponse());
      }
    },
  );

  test('valid response dates keep their exact calendar day', () async {
    for (final value in valid) {
      final body = {...requestJson(), 'requiredDate': value};
      final (api, _) = harness((_, _) => ResourceResponse(body, requestTag));
      expect((await api.detail(requestId, cancel)).request.requiredDate, value);
      final summary = {...body, 'itemCount': 0}..remove('items');
      final (listApi, _) = harness(
        (_, _) => ResourceResponse(pageJson([summary]), null),
      );
      final page = await listApi.list(projectId, cancel);
      expect(page.data.single.requiredDate, value);
    }
  });

  test('failure messages are specific and never echo server text', () {
    expect(
      const MaterialRequestFailure(
        status: 409,
        code: 'MATERIAL_REQUEST_ITEM_EXISTS',
      ).message,
      contains('already in the request'),
    );
    expect(
      const MaterialRequestFailure(
        status: 422,
        code: 'MATERIAL_REQUEST_EMPTY',
      ).message,
      contains('at least one item'),
    );
    expect(const MaterialRequestFailure(status: 412).conflict, isTrue);
    expect(const MaterialRequestFailure(status: 404).denied, isTrue);
    expect(const MaterialRequestFailure(), isA<ProjectFailure>());
  });
}
