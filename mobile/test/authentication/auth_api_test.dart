import 'dart:convert';
import 'dart:typed_data';

import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import 'fakes.dart';

Map<String, dynamic> currentJson() => {
  'user': {
    'id': 'fixture-user',
    'fullName': 'Fixture User',
    'organizationId': null,
    'roles': ['SYSTEM_ADMINISTRATOR'],
  },
  'session': {
    'absoluteExpiresAtUtc': DateTime.now()
        .toUtc()
        .add(const Duration(hours: 8))
        .toIso8601String(),
    'idleExpiresAtUtc': DateTime.now()
        .toUtc()
        .add(const Duration(minutes: 30))
        .toIso8601String(),
  },
};
void main() {
  test(
    'sends raw conditional image uploads and reads image bytes using bearer',
    () async {
      const path = '/images/avatars/11111111-2222-3333-4444-555555555555';
      final picture = Uint8List.fromList([137, 80, 78, 71, 13, 10, 26, 10]);
      final api = MobileAuthApi(
        baseUrl: 'https://api.buildpro.example',
        client: MockClient((request) async {
          expect(request.url.path, '/api/v1$path');
          expect(
            request.headers['Authorization'] == 'Bearer $fixtureSecret',
            isTrue,
          );
          expect(request.headers.containsKey('Cookie'), isFalse);
          if (request.method == 'PUT') {
            expect(request.headers['If-Match'], '"none"');
            expect(request.headers['Content-Type'], 'image/png');
            expect(request.bodyBytes, picture);
            return http.Response('{"hasImage":true}', 200);
          }
          return http.Response.bytes(
            picture,
            200,
            headers: {'content-type': 'image/png', 'etag': '"image-revision"'},
          );
        }),
      );
      addTearDown(api.close);
      await api.resource(
        fixtureSecret,
        path,
        method: 'PUT',
        body: {'imageBytes': picture, 'imageType': 'image/png'},
        ifMatch: '"none"',
        cancellation: RequestCancellation(),
      );
      final download = await api.resource(
        fixtureSecret,
        path,
        cancellation: RequestCancellation(),
      );
      expect(download.data, picture);
      expect(download.etag, '"image-revision"');
    },
  );

  test('uses native login then exact bearer transport with no redirects/cookies/URL credentials', () async {
    final calls = <http.Request>[];
    final api = MobileAuthApi(
      baseUrl: 'https://api.buildpro.example',
      client: MockClient((request) async {
        calls.add(request);
        if (request.url.path.endsWith('/logout')) return http.Response('', 204);
        return http.Response(
          jsonEncode({
            ...currentJson(),
            if (request.url.path.endsWith('/login')) ...{
              'sessionToken': fixtureSecret,
              'tokenType': 'Bearer',
            },
          }),
          200,
        );
      }),
    );
    addTearDown(api.close);
    final issued = await api.login('fixture@example.test', '  fixture-only  ');
    await api.me(issued.secret);
    await api.logout(issued.secret);
    expect(calls.map((x) => x.url.path), [
      '/api/v1/auth/mobile/login',
      '/api/v1/me',
      '/api/v1/auth/logout',
    ]);
    expect(calls.first.headers.containsKey('Authorization'), isFalse);
    expect(
      (jsonDecode(calls.first.body) as Map)['password'],
      '  fixture-only  ',
    );
    for (final request in calls) {
      expect(request.followRedirects, isFalse);
      expect(request.url.hasQuery, isFalse);
      expect(request.headers.containsKey('Cookie'), isFalse);
    }
    expect(
      calls[1].headers['Authorization'] == 'Bearer $fixtureSecret',
      isTrue,
    );
    expect(calls.last.body, isEmpty);
    expect(issued.toString().contains(fixtureSecret), isFalse);
  });
  for (final base in [
    'http://localhost:5090',
    'https://user@api.example',
    'https://api.example?token=x',
    'https://api.example/other',
  ]) {
    test(
      'rejects unsafe API address before sending credentials: $base',
      () async {
        var called = false;
        final api = MobileAuthApi(
          baseUrl: base,
          client: MockClient((_) async {
            called = true;
            return http.Response('', 500);
          }),
        );
        addTearDown(api.close);
        await expectLater(
          api.login('fixture@example.test', 'fixture-only'),
          throwsA(isA<AuthFailure>()),
        );
        expect(called, isFalse);
      },
    );
  }
  for (final status in [301, 400, 401, 403, 429, 503]) {
    test(
      'sanitizes $status without retry or response body disclosure',
      () async {
        var calls = 0;
        final api = MobileAuthApi(
          baseUrl: 'https://api.example',
          client: MockClient((_) async {
            calls++;
            return http.Response(
              '{"code":"AUTH_INVALID_CREDENTIALS","detail":"unsafe-marker"}',
              status,
              headers: {'retry-after': '30'},
            );
          }),
        );
        addTearDown(api.close);
        await expectLater(
          api.login('fixture@example.test', 'fixture-only'),
          throwsA(
            isA<AuthFailure>()
                .having((e) => e.status, 'status', status)
                .having(
                  (e) => e.message.contains('unsafe-marker'),
                  'redacted',
                  false,
                ),
          ),
        );
        expect(calls, 1);
      },
    );
  }
  test('form and response validation reject malformed state without trimming password', () async {
    expect(passwordError(' '), isNull);
    expect(passwordError(''), isNotNull);
    expect(emailError('bad'), isNotNull);
    final api = MobileAuthApi(
      baseUrl: 'https://api.example',
      client: MockClient((_) async => http.Response('{}', 200)),
    );
    addTearDown(api.close);
    await expectLater(
      api.login('fixture@example.test', 'fixture-only'),
      throwsA(isA<AuthFailure>()),
    );
  });
}
