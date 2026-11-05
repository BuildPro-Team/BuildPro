import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/project_management/data/project_api.dart';
import 'package:buildpro_mobile/features/project_management/data/project_models.dart';

import 'fixtures.dart';

void main() {
  test('all nine adapters use exact HTTPS bearer DTOs/queries and resource revisions without cookies, CSRF or replay', () async {
    final calls = <http.Request>[];
    final owner = MobileAuthApi(
      baseUrl: 'https://api.buildpro.test',
      client: MockClient((request) async {
        calls.add(request);
        final path = request.url.path;
        if (request.method == 'DELETE') return http.Response('', 204);
        if (path.endsWith('/eligible-members')) {
          return http.Response(
            jsonEncode(
              pageJson([
                {
                  'userId': userId,
                  'fullName': 'Synthetic Person',
                  'buyerRoles': ['SITE_ENGINEER'],
                },
              ]),
            ),
            200,
          );
        }
        if (path.endsWith('/members')) {
          return http.Response(
            jsonEncode(
              request.method == 'GET' ? pageJson([memberJson()]) : memberJson(),
            ),
            request.method == 'GET' ? 200 : 201,
            headers: {'etag': memberTag},
          );
        }
        if (path == '/api/v1/projects' && request.method == 'GET') {
          return http.Response(jsonEncode(pageJson([projectJson()])), 200);
        }
        return http.Response(
          jsonEncode(projectJson()),
          200,
          headers: {'etag': tag},
        );
      }),
    );
    addTearDown(owner.close);
    final api = ProjectApi(
      (path, {method = 'GET', body, ifMatch, cancellation}) => owner.resource(
        'a' * 43,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation ?? RequestCancellation(),
      ),
    );
    final cancel = RequestCancellation();
    await api.list(
      const ProjectQuery(
        search: 'A%_\\ &é',
        status: 'ACTIVE',
        page: 2,
        pageSize: 10,
        direction: 'desc',
      ),
      cancel,
    );
    expect((await api.detail(projectId, cancel)).etag, tag);
    await api.create('Synthetic Project', cancel);
    await api.rename(projectId, 'Changed', tag, cancel);
    await api.complete(projectId, tag, cancel);
    final member = (await api.members(
      projectId,
      const ProjectQuery(),
      cancel,
    )).data.single;
    await api.eligible(projectId, const ProjectQuery(), cancel);
    await api.add(projectId, userId, cancel);
    await api.remove(projectId, member, cancel);
    expect(calls.length, 9);
    expect(calls.first.url.queryParameters, containsPair('search', 'A%_\\ &é'));
    expect(jsonDecode(calls[2].body), {'name': 'Synthetic Project'});
    expect(jsonDecode(calls[3].body), {'name': 'Changed'});
    expect(calls[3].headers['If-Match'], tag);
    expect(jsonDecode(calls[4].body), {
      'expectedProjectRevision': tag.substring(1, tag.length - 1),
    });
    expect(jsonDecode(calls[7].body), {'userId': userId});
    expect(calls[8].body, isEmpty);
    expect(calls[8].headers['If-Match'], memberTag);
    for (final call in calls) {
      expect(call.url.origin, 'https://api.buildpro.test');
      expect(call.followRedirects, isFalse);
      expect(call.headers['Authorization'] == 'Bearer ${'a' * 43}', isTrue);
      expect(call.headers.containsKey('Cookie'), isFalse);
      expect(call.headers.containsKey('X-CSRF-TOKEN'), isFalse);
    }
  });
  for (final base in [
    'http://api.test',
    'https://user@api.test',
    'https://api.test/path',
    'https://api.test?secret=x',
  ]) {
    test('rejects unsafe Project origin before sending: $base', () async {
      var calls = 0;
      final owner = MobileAuthApi(
        baseUrl: base,
        client: MockClient((_) async {
          calls++;
          return http.Response('{}', 200);
        }),
      );
      addTearDown(owner.close);
      await expectLater(
        owner.resource(
          'a' * 43,
          '/projects',
          cancellation: RequestCancellation(),
        ),
        throwsA(
          isA<ResourceFailure>().having(
            (e) => e.code,
            'code',
            'HTTPS_REQUIRED',
          ),
        ),
      );
      expect(calls, 0);
    });
  }
  for (final status in [301, 400, 401, 403, 404, 409, 412, 422, 428, 503]) {
    test('sanitizes $status and never replays an unsafe write', () async {
      var calls = 0;
      final owner = MobileAuthApi(
        baseUrl: 'https://api.test',
        client: MockClient((_) async {
          calls++;
          return http.Response(
            jsonEncode({
              'code': 'PROJECT_VALIDATION_FAILED',
              'detail': 'unsafe marker',
              'errors': {
                'name': ['unsafe marker'],
                'private': ['unsafe'],
              },
            }),
            status,
          );
        }),
      );
      addTearDown(owner.close);
      try {
        await owner.resource(
          'a' * 43,
          '/projects',
          method: 'POST',
          body: {'name': 'Test'},
          cancellation: RequestCancellation(),
        );
        fail('Expected denial');
      } on ResourceFailure catch (error) {
        expect(error.status, status);
        expect(error.fields, ['name']);
        expect(error.toString().contains('unsafe'), isFalse);
      }
      expect(calls, 1);
    });
  }
  test('strict resource/page parsing and wrong-resource/kind preconditions fail closed', () async {
    final api = ProjectApi(
      (path, {method = 'GET', body, ifMatch, cancellation}) async =>
          ResourceResponse({...projectJson(), 'projectId': userId}, tag),
    );
    await expectLater(
      api.detail(projectId, RequestCancellation()),
      throwsA(
        isA<ProjectFailure>().having((e) => e.code, 'code', 'INVALID_RESPONSE'),
      ),
    );
    await expectLater(
      api.rename(projectId, 'Name', memberTag, RequestCancellation()),
      throwsA(isA<ProjectFailure>().having((e) => e.status, 'status', 428)),
    );
    await expectLater(
      api.complete(projectId, 'W/$tag', RequestCancellation()),
      throwsA(isA<ProjectFailure>()),
    );
    expect(
      () => ProjectMember.fromJson({
        ...memberJson(),
        'projectId': userId,
      }, projectId),
      throwsA(isA<ProjectFailure>()),
    );
    for (final bad in [
      null,
      {},
      {...pageJson([]), 'data': null},
      {
        ...pageJson([]),
        'page': {'number': 1, 'size': 1000, 'totalItems': 0, 'totalPages': 0},
      },
    ]) {
      expect(
        () => ProjectPage<Project>.fromJson(bad, Project.fromJson),
        throwsA(isA<ProjectFailure>()),
      );
    }
    final canonical = ProjectApi(
      (path, {method = 'GET', body, ifMatch, cancellation}) async =>
          ResourceResponse(projectJson(), tag),
    );
    expect(
      (await canonical.detail(
        projectId.toUpperCase(),
        RequestCancellation(),
      )).project.id,
      projectId,
    );
    expect(
      () => Project.fromJson({...projectJson(), 'createdAt': 'bad'}),
      throwsA(isA<ProjectFailure>()),
    );
    expect(
      () => EligibleProjectUser.fromJson({
        'userId': userId,
        'fullName': 'X',
        'buyerRoles': ['SUPPLIER'],
      }),
      throwsA(isA<ProjectFailure>()),
    );
  });
  test('timeout and caller cancellation are bounded without retry or raw client diagnostics', () async {
    var calls = 0;
    final owner = MobileAuthApi(
      baseUrl: 'https://api.test',
      resourceTimeout: const Duration(milliseconds: 10),
      client: MockClient((_) async {
        calls++;
        await Completer<void>().future;
        return http.Response('{}', 200);
      }),
    );
    addTearDown(owner.close);
    await expectLater(
      owner.resource(
        'a' * 43,
        '/projects',
        cancellation: RequestCancellation(),
      ),
      throwsA(isA<ResourceFailure>().having((e) => e.code, 'code', 'TIMEOUT')),
    );
    expect(calls, 1);
    final cancel = RequestCancellation()..cancel();
    await expectLater(
      owner.resource('a' * 43, '/projects', cancellation: cancel),
      throwsA(isA<RequestCancelled>()),
    );
    expect(calls, 1);
  });
  test('approved Unicode/scalar/trim rules, query limits and role unions', () {
    expect(projectNameError('😀' * 200), isNull);
    expect(projectNameError('😀' * 201), isNotNull);
    for (final value in [
      '',
      '\u3000\t',
      'a\u0000b',
      'a\u009fb',
      String.fromCharCode(0xd800),
      String.fromCharCode(0xdfff),
    ]) {
      expect(projectNameError(value), isNotNull);
    }
    expect(trimProjectText('\u3000e\u0301\t'), 'e\u0301');
    expect(trimProjectText('\ufeffA\ufeff'), '\ufeffA\ufeff');
    expect(projectSearchError('😀' * 200), isNull);
    expect(projectSearchError('a\u0000b'), isNotNull);
    expect(
      () => const ProjectQuery(page: 0).encode(),
      throwsA(isA<ProjectFailure>()),
    );
    expect(
      () => const ProjectQuery(page: 2147483647).encode(),
      throwsA(isA<ProjectFailure>()),
    );
  });
}
