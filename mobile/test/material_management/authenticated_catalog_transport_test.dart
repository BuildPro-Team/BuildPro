import 'dart:async';

import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/material_management/data/authenticated_catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';

void main() {
  test(
    'maps path, query, JSON null, If-Match, response, and no write retry',
    () async {
      var calls = 0;
      String? capturedPath, capturedMethod, capturedIfMatch;
      Map<String, Object?>? capturedBody;
      final transport = AuthenticatedCatalogTransport((
        value, {
        method = 'GET',
        body,
        ifMatch,
        cancellation,
      }) async {
        calls++;
        capturedPath = value;
        capturedMethod = method;
        capturedBody = body;
        capturedIfMatch = ifMatch;
        return const ResourceResponse({'materialId': 'id'}, '"m-v1.test"');
      });
      final response = await transport.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.patch,
          path: '/api/v1/materials/019a2f32-1234-7000-8000-000000000001',
          query: const {'page': '2', 'search': 'steel bar'},
          jsonBody: const {'specification': null},
          ifMatch: '"m-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"',
        ),
        cancellation: CatalogCancellationSignal(),
      );
      expect(calls, 1);
      expect(
        capturedPath,
        contains('/materials/019a2f32-1234-7000-8000-000000000001'),
      );
      expect(capturedPath, contains('page=2'));
      expect(capturedPath, contains('search=steel+bar'));
      expect(capturedMethod, 'PATCH');
      expect(capturedBody, containsPair('specification', null));
      expect(capturedIfMatch, startsWith('"m-v1.'));
      expect(response.statusCode, 200);
      expect(response.etag, '"m-v1.test"');
    },
  );

  test(
    'preserves sanitized HTTP status and allowlisted field presence',
    () async {
      final transport = AuthenticatedCatalogTransport(
        (_, {method = 'GET', body, ifMatch, cancellation}) async =>
            throw const ResourceFailure(
              status: 422,
              code: 'CATALOG_VALIDATION_FAILED',
              fields: ['name'],
            ),
      );
      final response = await transport.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.post,
          path: '/api/v1/material-categories',
          jsonBody: const {'name': ''},
        ),
        cancellation: CatalogCancellationSignal(),
      );
      expect(response.statusCode, 422);
      expect(response.json, {
        'code': 'CATALOG_VALIDATION_FAILED',
        'errors': {'name': <Object?>[]},
      });
    },
  );

  test('maps auth cancellation and timeout without replay', () async {
    var calls = 0;
    final cancelled = AuthenticatedCatalogTransport((
      _, {
      method = 'GET',
      body,
      ifMatch,
      cancellation,
    }) async {
      calls++;
      throw const RequestCancelled();
    });
    await expectLater(
      cancelled.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.get,
          path: '/api/v1/materials',
        ),
        cancellation: CatalogCancellationSignal(),
      ),
      throwsA(isA<CatalogRequestCancelled>()),
    );
    expect(calls, 1);

    final timeout = AuthenticatedCatalogTransport(
      (_, {method = 'GET', body, ifMatch, cancellation}) async =>
          throw const ResourceFailure(code: 'TIMEOUT'),
    );
    await expectLater(
      timeout.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.get,
          path: '/api/v1/materials',
        ),
        cancellation: CatalogCancellationSignal(),
      ),
      throwsA(
        isA<CatalogTransportException>().having(
          (value) => value.kind,
          'kind',
          CatalogTransportErrorKind.timeout,
        ),
      ),
    );
  });

  test('propagates catalog cancellation to authentication request', () async {
    final started = Completer<void>();
    final transport = AuthenticatedCatalogTransport((
      _, {
      method = 'GET',
      body,
      ifMatch,
      cancellation,
    }) async {
      started.complete();
      await cancellation!.whenCancelled;
      throw const RequestCancelled();
    });
    final cancellation = CatalogCancellationSignal();
    final request = transport.send(
      CatalogTransportRequest(
        method: CatalogHttpMethod.get,
        path: '/api/v1/materials',
      ),
      cancellation: cancellation,
    );
    await started.future;
    cancellation.cancel();
    await expectLater(request, throwsA(isA<CatalogRequestCancelled>()));
  });

  test(
    'uses the authenticated owner and rejects an anonymous session',
    () async {
      final api = _OwnedResourceApi();
      final auth = AuthController(api, FakeStore()..value = fixtureSecret);
      addTearDown(auth.dispose);
      await auth.restore();
      final transport = AuthenticatedCatalogTransport(auth.request);
      final response = await transport.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.get,
          path: '/api/v1/materials',
        ),
        cancellation: CatalogCancellationSignal(),
      );
      expect(response.statusCode, 200);
      expect(api.secrets, [fixtureSecret]);

      await auth.logout();
      await expectLater(
        transport.send(
          CatalogTransportRequest(
            method: CatalogHttpMethod.get,
            path: '/api/v1/materials',
          ),
          cancellation: CatalogCancellationSignal(),
        ),
        throwsA(isA<CatalogRequestCancelled>()),
      );
      expect(api.secrets, [fixtureSecret]);
    },
  );

  test(
    '401 expires the auth owner while 403 remains a catalog denial',
    () async {
      final store = FakeStore()..value = fixtureSecret;
      final api = _OwnedResourceApi();
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await auth.restore();
      final transport = AuthenticatedCatalogTransport(auth.request);
      api.failure = const ResourceFailure(status: 403, code: 'ACCESS_DENIED');
      var response = await transport.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.get,
          path: '/api/v1/materials',
        ),
        cancellation: CatalogCancellationSignal(),
      );
      expect(response.statusCode, 403);
      expect(auth.status, AuthStatus.authenticated);

      api.failure = const ResourceFailure(status: 401, code: 'AUTH_REQUIRED');
      response = await transport.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.get,
          path: '/api/v1/materials',
        ),
        cancellation: CatalogCancellationSignal(),
      );
      expect(response.statusCode, 401);
      expect(auth.status, AuthStatus.anonymous);
      expect(auth.current, isNull);
      expect(store.value, isNull);
    },
  );

  test(
    'logout cancels an active catalog request and suppresses its result',
    () async {
      final api = _OwnedResourceApi()..hold = true;
      final auth = AuthController(api, FakeStore()..value = fixtureSecret);
      addTearDown(auth.dispose);
      await auth.restore();
      final transport = AuthenticatedCatalogTransport(auth.request);
      final pending = transport.send(
        CatalogTransportRequest(
          method: CatalogHttpMethod.get,
          path: '/api/v1/materials',
        ),
        cancellation: CatalogCancellationSignal(),
      );
      final cancellationObserved = expectLater(
        pending,
        throwsA(isA<CatalogRequestCancelled>()),
      );
      await api.started.future;
      await auth.logout();
      await cancellationObserved;
      expect(auth.current, isNull);
    },
  );
}

final class _OwnedResourceApi extends FakeApi implements AuthenticatedApi {
  final secrets = <String>[];
  final started = Completer<void>();
  ResourceFailure? failure;
  bool hold = false;

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    secrets.add(secret);
    final selectedFailure = failure;
    failure = null;
    if (selectedFailure != null) throw selectedFailure;
    if (hold) {
      if (!started.isCompleted) started.complete();
      await cancellation.whenCancelled;
      throw const RequestCancelled();
    }
    return const ResourceResponse({'data': <Object?>[]}, null);
  }
}
