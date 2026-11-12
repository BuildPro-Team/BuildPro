import 'dart:async';

import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';

import '../authentication/fakes.dart';
import 'fixtures.dart';

CurrentSession projectSession({
  List<String> roles = const ['MANAGER'],
  String id = userId,
}) => CurrentSession(
  id: id,
  fullName: 'Synthetic Buyer',
  organizationId: orgId,
  roles: roles,
  absoluteExpiresAt: DateTime.now().toUtc().add(const Duration(hours: 8)),
  idleExpiresAt: DateTime.now().toUtc().add(const Duration(minutes: 30)),
);

/// Synthetic in-memory contract fixture, never evidence of native/API integration.
class ProjectFakeApi extends FakeApi implements AuthenticatedApi {
  ProjectFakeApi({List<String> roles = const ['MANAGER'], bool empty = false}) {
    session = projectSession(roles: roles);
    loginAction = () async => MobileLogin(fixtureSecret, session);
    if (!empty) projects.add({...projectJson(), 'etag': tag});
  }
  final projects = <Map<String, dynamic>>[];
  final members = <Map<String, dynamic>>[
    {
      ...memberJson(),
      'userId': userId,
      'fullName': 'Synthetic Buyer',
      'buyerRoles': ['MANAGER'],
    },
  ];
  final people = <Map<String, dynamic>>[
    {
      'userId': '019a2f32-1234-7000-8000-000000000004',
      'fullName': 'Synthetic Engineer',
      'buyerRoles': ['SITE_ENGINEER'],
    },
    {
      'userId': '019a2f32-1234-7000-8000-000000000005',
      'fullName': 'Synthetic Procurement',
      'buyerRoles': ['PROCUREMENT_OFFICER'],
    },
  ];
  final calls =
      <
        ({
          String path,
          String method,
          Map<String, Object?>? body,
          String? ifMatch,
        })
      >[];
  Future<ResourceResponse> Function()? held;
  ResourceFailure? nextFailure;
  String? failingMethod;
  int _revision = 10;
  String revision(String kind) =>
      '"$kind.${(_revision++).toString().padLeft(43, 'A')}"';
  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    calls.add((path: path, method: method, body: body, ifMatch: ifMatch));
    if (held != null) {
      final action = held!;
      held = null;
      return action();
    }
    if (nextFailure != null &&
        (failingMethod == null || failingMethod == method)) {
      final failure = nextFailure!;
      nextFailure = null;
      throw failure;
    }
    final uri = Uri.parse(path);
    final parts = uri.pathSegments;
    final id = parts.length > 1 ? parts[1] : null;
    final manager = session.roles.contains('MANAGER');
    if (!session.roles.any(
      (role) =>
          ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].contains(role),
    )) {
      throw const ResourceFailure(status: 403);
    }
    if (method != 'GET' && !manager) throw const ResourceFailure(status: 403);
    Map<String, dynamic> page(List<Map<String, dynamic>> source, String field) {
      var rows = source
          .where(
            (value) => value[field].toString().toLowerCase().contains(
              (uri.queryParameters['search'] ?? '').toLowerCase(),
            ),
          )
          .toList();
      if (uri.queryParameters['status'] case final String status) {
        rows = rows.where((value) => value['status'] == status).toList();
      }
      rows.sort((a, b) => a[field].toString().compareTo(b[field].toString()));
      if (uri.queryParameters['direction'] == 'desc') {
        rows = rows.reversed.toList();
      }
      final number = int.parse(uri.queryParameters['page'] ?? '1'),
          size = int.parse(uri.queryParameters['pageSize'] ?? '25');
      return {
        'data': rows.skip((number - 1) * size).take(size).toList(),
        'page': {
          'number': number,
          'size': size,
          'totalItems': rows.length,
          'totalPages': (rows.length / size).ceil(),
        },
      };
    }

    if (parts.length == 1) {
      if (method == 'GET') {
        return ResourceResponse(page(projects, 'name'), null);
      }
      final value = {
        ...projectJson(),
        'name': body!['name'],
        'etag': revision('p-v1'),
      };
      projects.add(value);
      return ResourceResponse(value, value['etag'] as String);
    }
    final project = projects
        .where((value) => value['projectId'] == id)
        .firstOrNull;
    if (project == null) throw const ResourceFailure(status: 404);
    if (parts.length == 2) {
      if (method == 'PATCH') {
        if (ifMatch != project['etag']) {
          throw const ResourceFailure(status: 412);
        }
        if (project['status'] == 'COMPLETED') {
          throw const ResourceFailure(status: 409);
        }
        if (project['name'] != body!['name']) {
          project['name'] = body['name'];
          project['etag'] = revision('p-v1');
        }
      }
      return ResourceResponse({...project}, project['etag'] as String);
    }
    if (!manager) throw const ResourceFailure(status: 403);
    if (parts[2] == 'complete') {
      final tag = project['etag'] as String;
      if (body!['expectedProjectRevision'] !=
          tag.substring(1, tag.length - 1)) {
        throw const ResourceFailure(status: 409);
      }
      project['status'] = 'COMPLETED';
      project['etag'] = revision('p-v1');
      return ResourceResponse({...project}, project['etag'] as String);
    }
    if (parts[2] == 'eligible-members') {
      return ResourceResponse(
        page(
          people
              .where(
                (person) => !members.any(
                  (member) => member['userId'] == person['userId'],
                ),
              )
              .toList(),
          'fullName',
        ),
        null,
      );
    }
    if (method == 'GET') {
      return ResourceResponse(page(members, 'fullName'), null);
    }
    if (method == 'POST') {
      final person = people.firstWhere(
        (person) => person['userId'] == body!['userId'],
      );
      final row = {
        ...person,
        'projectId': id,
        'joinedAt': '2026-10-28T00:00:00Z',
        'etag': revision('pm-v1'),
      };
      members.add(row);
      return ResourceResponse(row, row['etag'] as String);
    }
    final member = members.firstWhere((value) => value['userId'] == parts.last);
    if (member['etag'] != ifMatch) throw const ResourceFailure(status: 412);
    members.remove(member);
    return const ResourceResponse(null, null);
  }
}
