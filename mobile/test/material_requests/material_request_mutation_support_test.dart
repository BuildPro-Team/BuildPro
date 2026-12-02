import 'dart:convert';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import 'material_request_fakes.dart';
import 'material_request_mutation_support.dart';

void main() {
  const base = 'https://fixture.invalid';
  const path = '/material-requests/$requestId/items';
  const privateValue = 'synthetic-value-that-must-not-appear-in-diagnostics';
  final bearer = 'B' * 43;

  testWidgets('reports optional diagnostics with no detail screen', (
    tester,
  ) async {
    await tester.pumpWidget(const SizedBox.shrink());

    expect(materialRequestUiDiagnostics(tester, null), {
      'editorBuilt': false,
      'loadingBuilt': false,
      'inputFocused': false,
      'keyboardInset': 0,
      'scrollOffset': null,
      'noticeBuilt': null,
      'noticeVisible': null,
    });
  });

  testWidgets('an empty scoped scrollable finder ignores an unrelated list', (
    tester,
  ) async {
    await tester.pumpWidget(
      MaterialApp(home: ListView(children: const [Text('Item saved.')])),
    );
    expect(find.byType(Scrollable), findsOneWidget);
    expect(inMaterialRequestDetail(find.byType(Scrollable)), findsNothing);

    final diagnostics = materialRequestUiDiagnostics(tester, 'Item saved.');
    expect(diagnostics['scrollOffset'], isNull);
    expect(diagnostics['noticeBuilt'], isFalse);
    expect(diagnostics['noticeVisible'], isFalse);

    await expectLater(
      revealMaterialRequestTarget(
        tester,
        materialRequestNotice('Item saved.'),
        settle: () async {},
      ),
      throwsA(isA<StateError>()),
    );
  });

  testWidgets('reads scroll and visible notice on the detail screen', (
    tester,
  ) async {
    final api = MaterialRequestFakeApi(
      seed: [requestJson(status: 'PENDING_APPROVAL')],
    );
    final auth = AuthController(api, FakeStore()..value = fixtureSecret);
    addTearDown(auth.dispose);
    await tester.pumpWidget(
      BuildProApp(
        authController: auth,
        initialRoute: '/material-requests/$requestId',
      ),
    );
    await tester.pumpAndSettle();

    final diagnostics = materialRequestUiDiagnostics(
      tester,
      'This request is pending approval and its content is read-only.',
    );
    expect(diagnostics['scrollOffset'], 0);
    expect(diagnostics['noticeBuilt'], isTrue);
    expect(diagnostics['noticeVisible'], isTrue);
  });

  testWidgets('collects diagnostics for an API-only Manager denial', (
    tester,
  ) async {
    await tester.pumpWidget(const SizedBox.shrink());
    const resource = '/projects/$projectId/material-requests';
    final trace = MaterialRequestMutationTrace('POST', resource, null);
    final api = MaterialRequestTracingAuthApi(
      baseUrl: base,
      client: MockClient((request) async {
        expect(request.method, 'POST');
        expect(request.url.path, '/api/v1$resource');
        expect(request.headers['if-match'], isNull);
        return http.Response('{"code":"ACCESS_DENIED"}', 403);
      }),
      active: () => trace,
    );
    addTearDown(api.close);

    await expectLater(
      api.resource(
        bearer,
        resource,
        method: 'POST',
        cancellation: RequestCancellation(),
      ),
      throwsA(
        isA<ResourceFailure>()
            .having((failure) => failure.status, 'status', 403)
            .having((failure) => failure.code, 'code', 'ACCESS_DENIED'),
      ),
    );
    final report = {
      ...trace.diagnostics,
      'finalUi': materialRequestUiDiagnostics(tester, null),
    };
    expect(report['mutations'], 1);
    expect(report['intendedMutations'], 1);
    expect(report['httpStatus'], 403);
    expect(report['safeErrorCode'], 'ACCESS_DENIED');
    expect(report['revisionSentAsExpected'], isTrue);
    expect(report['responseCompleted'], isTrue);
    expect(report['finalUi'], containsPair('scrollOffset', null));
  });

  testWidgets(
    'diagnostics preserve the operation failure from a finally block',
    (tester) async {
      await tester.pumpWidget(const SizedBox.shrink());
      final operationFailure = TestFailure('original operation failure');
      Map<String, Object?>? diagnostic;
      // An invalid test view metric makes integer conversion fail during capture.
      tester.view.viewInsets = const FakeViewPadding(bottom: double.infinity);
      try {
        expect(() {
          try {
            throw operationFailure;
          } finally {
            diagnostic = materialRequestUiDiagnostics(tester, null);
          }
        }, throwsA(same(operationFailure)));
      } finally {
        tester.view.resetViewInsets();
      }
      expect(diagnostic, {'uiDiagnosticsUnavailable': true});
    },
  );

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
