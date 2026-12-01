import 'dart:convert';

import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import 'material_request_fakes.dart';
import 'material_request_mutation_support.dart';

void main() {
  const base = 'https://fixture.invalid';
  const path = '/material-requests/$requestId/items';
  const privateValue = 'synthetic-value-that-must-not-appear-in-diagnostics';
  final bearer = 'B' * 43;

  for (final (method, resource, status) in [
    ('POST', '/projects/test/material-requests', 201),
    ('POST', path, 201),
    ('PATCH', '/material-request-items/test', 200),
    ('DELETE', '/material-request-items/test', 200),
    ('POST', '/material-requests/$requestId/submit', 200),
  ]) {
    test(
      'observes one $method $resource ($status) through the authenticated transport',
      () async {
        final trace = MaterialRequestMutationTrace(
          method,
          resource,
          privateValue,
        );
        final responseBody = requestJson();
        final api = MaterialRequestTracingAuthApi(
          baseUrl: base,
          client: MockClient((request) async {
            expect(request.url.path, '/api/v1$resource');
            if (request.method != 'GET') {
              expect(request.method, method);
              expect(request.headers['authorization'], 'Bearer $bearer');
              expect(request.headers['if-match'], privateValue);
              expect(jsonDecode(request.body), {'value': privateValue});
            }
            return http.Response(
              jsonEncode(responseBody),
              request.method == 'GET' ? 200 : status,
              headers: {'etag': privateValue},
            );
          }),
          active: () => trace,
        );
        addTearDown(api.close);
        await api.resource(
          bearer,
          resource,
          cancellation: RequestCancellation(),
        );
        expect(trace.finished, isFalse);
        final response = await api.resource(
          bearer,
          resource,
          method: method,
          ifMatch: privateValue,
          body: {'value': privateValue},
          cancellation: RequestCancellation(),
        );
        expect(response.data, responseBody);
        expect(response.etag, privateValue);
        expect(
          trace.matchesReadBack(
            VersionedMaterialRequest(
              MaterialRequest.fromJson(response.data),
              response.etag!,
            ),
          ),
          isTrue,
        );
        expect(trace.diagnostics, {
          'dispatched': true,
          'mutations': 1,
          'intendedMutations': 1,
          'httpStatus': status,
          'safeErrorCode': null,
          'revisionSentAsExpected': true,
          'transportFailed': false,
          'responseCompleted': true,
        });
        final diagnostic = jsonEncode(trace.diagnostics);
        for (final value in [privateValue, bearer, base, resource]) {
          expect(diagnostic, isNot(contains(value)));
        }
      },
    );
  }

  test(
    'counts unrelated writes and records an allowlisted rejection',
    () async {
      const code = 'MATERIAL_REQUEST_VERSION_CONFLICT';
      final trace = MaterialRequestMutationTrace('PATCH', path, privateValue);
      final api = MaterialRequestTracingAuthApi(
        baseUrl: base,
        client: MockClient(
          (_) async => http.Response(
            jsonEncode({'code': code, 'requestId': privateValue}),
            412,
          ),
        ),
        active: () => trace,
      );
      addTearDown(api.close);

      Future<void> reject(String method) => expectLater(
        api.resource(
          bearer,
          path,
          method: method,
          cancellation: RequestCancellation(),
        ),
        throwsA(isA<ResourceFailure>().having((e) => e.code, 'code', code)),
      );

      await reject('POST');
      expect(trace.mutations, 1);
      expect(trace.finished, isFalse);
      await reject('PATCH');
      expect(trace.diagnostics, {
        'dispatched': true,
        'mutations': 2,
        'intendedMutations': 1,
        'httpStatus': 412,
        'safeErrorCode': code,
        'revisionSentAsExpected': false,
        'transportFailed': false,
        'responseCompleted': true,
      });
      expect(jsonEncode(trace.diagnostics), isNot(contains(privateValue)));
    },
  );

  test('suppresses unrecognized error codes', () async {
    final trace = MaterialRequestMutationTrace('POST', path, null);
    final api = MaterialRequestTracingAuthApi(
      baseUrl: base,
      client: MockClient(
        (_) async => http.Response(jsonEncode({'code': privateValue}), 412),
      ),
      active: () => trace,
    );
    addTearDown(api.close);
    await expectLater(
      api.resource(
        bearer,
        path,
        method: 'POST',
        cancellation: RequestCancellation(),
      ),
      throwsA(isA<ResourceFailure>()),
    );
    expect(trace.status, 412);
    expect(trace.errorCode, isNull);
    expect(jsonEncode(trace.diagnostics), isNot(contains(privateValue)));
  });

  test(
    'records a transport failure without emitting the exception or retrying',
    () async {
      final trace = MaterialRequestMutationTrace('POST', path, null);
      var sends = 0;
      final api = MaterialRequestTracingAuthApi(
        baseUrl: base,
        client: MockClient((_) async {
          sends++;
          throw http.ClientException(privateValue);
        }),
        active: () => trace,
      );
      addTearDown(api.close);
      await expectLater(
        api.resource(
          bearer,
          path,
          method: 'POST',
          cancellation: RequestCancellation(),
        ),
        throwsA(isA<ResourceFailure>()),
      );
      expect(sends, 1);
      expect(trace.diagnostics, {
        'dispatched': true,
        'mutations': 1,
        'intendedMutations': 1,
        'httpStatus': null,
        'safeErrorCode': null,
        'revisionSentAsExpected': true,
        'transportFailed': true,
        'responseCompleted': true,
      });
      expect(jsonEncode(trace.diagnostics), isNot(contains(privateValue)));
    },
  );
}
