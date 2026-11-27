import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';

import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';

const requestId = '019a2f32-1234-7000-8000-000000000020';
const cementId = '019a2f32-1234-7000-8000-000000000041';
const rebarId = '019a2f32-1234-7000-8000-000000000042';
final requestTag = '"mr-v1.${'C' * 43}"';

Map<String, dynamic> requestJson({
  String status = 'DRAFT',
  String owner = userId,
  List<Map<String, dynamic>> items = const [],
}) => {
  'materialRequestId': requestId,
  'projectId': projectId,
  'requestedByUserId': owner,
  'requestedByName': 'Synthetic Engineer',
  'status': status,
  'requiredDate': null,
  'createdAt': '2026-11-19T08:00:00Z',
  'items': items,
};

/// Synthetic in-memory Material Request contract; never evidence of API integration.
class MaterialRequestFakeApi extends ProjectFakeApi {
  MaterialRequestFakeApi({
    super.roles = const ['SITE_ENGINEER'],
    List<Map<String, dynamic>> seed = const [],
  }) {
    requests.addAll(seed.map((value) => {...value, 'etag': revision('mr-v1')}));
  }
  final requests = <Map<String, dynamic>>[];
  final _history = <String, List<Map<String, dynamic>>>{};
  final materials = [
    {
      'materialId': cementId,
      'materialCategoryId': '019a2f32-1234-7000-8000-000000000040',
      'materialCategoryName': 'Structural',
      'name': 'Synthetic cement',
      'defaultUnit': 'bag',
      'specification': null,
    },
    {
      'materialId': rebarId,
      'materialCategoryId': '019a2f32-1234-7000-8000-000000000040',
      'materialCategoryName': 'Structural',
      'name': 'Synthetic rebar',
      'defaultUnit': 'ton',
      'specification': null,
    },
  ];
  ResourceFailure? nextRequestFailure;
  ResourceFailure? nextReadFailure;
  void Function()? beforeFailure;
  int _serial = 100;

  ResourceResponse _out(Map<String, dynamic> value) {
    final copy = {...value}..remove('etag');
    return ResourceResponse(copy, value['etag'] as String);
  }

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    final uri = Uri.parse(path);
    final parts = uri.pathSegments;
    final mr =
        parts.first == 'material-requests' ||
        parts.first == 'material-request-items' ||
        parts.length == 3 && parts[2] == 'material-requests';
    if (parts.first == 'materials') {
      calls.add((path: path, method: method, body: body, ifMatch: ifMatch));
      final search = (uri.queryParameters['search'] ?? '').toLowerCase();
      final rows = materials
          .where(
            (row) => (row['name'] as String).toLowerCase().contains(search),
          )
          .toList();
      return ResourceResponse(pageJson(rows), null);
    }
    if (!mr) {
      return super.resource(
        secret,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
    }
    calls.add((path: path, method: method, body: body, ifMatch: ifMatch));
    final roles = session.roles;
    if (!roles.any(
      (role) =>
          ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].contains(role),
    )) {
      throw const ResourceFailure(status: 403, code: 'ACCESS_DENIED');
    }
    final decision = parts.first == 'material-requests' && parts.length == 3
        ? const {
            'approve': 'APPROVED',
            'reject': 'REJECTED',
            'request-modification': 'MODIFICATION_REQUESTED',
          }[parts[2]]
        : null;
    if (method != 'GET' &&
        !(decision == null
            ? roles.contains('SITE_ENGINEER')
            : roles.contains('MANAGER'))) {
      throw const ResourceFailure(status: 403, code: 'ACCESS_DENIED');
    }
    if (method == 'GET' && nextReadFailure != null) {
      final failure = nextReadFailure!;
      nextReadFailure = null;
      throw failure;
    }
    if (nextRequestFailure != null && method != 'GET') {
      final failure = nextRequestFailure!;
      nextRequestFailure = null;
      beforeFailure?.call();
      throw failure;
    }
    if (parts.first == 'projects') {
      if (method == 'GET') {
        var rows = requests.toList();
        if (uri.queryParameters['status'] case final String status) {
          rows = rows.where((row) => row['status'] == status).toList();
        }
        return ResourceResponse(
          pageJson([
            for (final row in rows)
              {...row, 'itemCount': (row['items'] as List).length}
                ..remove('items')
                ..remove('etag'),
          ]),
          null,
        );
      }
      final created = {
        ...requestJson(owner: session.id),
        'materialRequestId':
            '019a2f32-1234-7000-8000-${(_serial++).toString().padLeft(12, '0')}',
        'requiredDate': body!['requiredDate'],
        'etag': revision('mr-v1'),
      };
      requests.insert(0, created);
      return _out(created);
    }
    final request = parts.first == 'material-requests'
        ? requests
              .where((row) => row['materialRequestId'] == parts[1])
              .firstOrNull
        : requests
              .where(
                (row) => (row['items'] as List).any(
                  (item) => item['materialRequestItemId'] == parts[1],
                ),
              )
              .firstOrNull;
    if (request == null) {
      throw const ResourceFailure(status: 404, code: 'RESOURCE_NOT_FOUND');
    }
    final owner = request['requestedByUserId'] == session.id;
    final id = request['materialRequestId'] as String;
    if (method == 'GET') {
      if (parts.length == 3 && parts[2] == 'decisions') {
        if (!roles.contains('MANAGER') &&
            !(owner && roles.contains('SITE_ENGINEER'))) {
          throw const ResourceFailure(status: 404, code: 'RESOURCE_NOT_FOUND');
        }
        return ResourceResponse(pageJson(_history[id] ?? []), null);
      }
      return _out(request);
    }
    if (decision == null ? !owner : owner) {
      throw const ResourceFailure(status: 403, code: 'ACCESS_DENIED');
    }
    if (ifMatch == null) {
      throw const ResourceFailure(
        status: 428,
        code: 'MATERIAL_REQUEST_PRECONDITION_REQUIRED',
      );
    }
    if (ifMatch != request['etag']) {
      throw const ResourceFailure(
        status: 412,
        code: 'MATERIAL_REQUEST_VERSION_CONFLICT',
      );
    }
    if (decision != null) {
      if (request['status'] != 'PENDING_APPROVAL') {
        throw const ResourceFailure(
          status: 409,
          code: 'MATERIAL_REQUEST_INVALID_TRANSITION',
        );
      }
      request['status'] = decision;
      request['etag'] = revision('mr-v1');
      _history.putIfAbsent(id, () => []).insert(0, {
        'materialRequestDecisionId':
            '019a2f32-1234-7000-8000-${(_serial++).toString().padLeft(12, '0')}',
        'materialRequestId': id,
        'decidedByUserId': session.id,
        'decision': decision,
        'comments': body?['comments'],
        'decidedAt': '2026-11-27T08:00:00Z',
      });
      return _out(request);
    }
    if (!['DRAFT', 'MODIFICATION_REQUESTED'].contains(request['status'])) {
      throw const ResourceFailure(
        status: 409,
        code: 'MATERIAL_REQUEST_INVALID_TRANSITION',
      );
    }
    final items = request['items'] as List;
    if (parts.first == 'material-request-items') {
      final item = items.firstWhere(
        (item) => item['materialRequestItemId'] == parts[1],
      );
      if (method == 'DELETE') {
        items.remove(item);
      } else {
        (item as Map<String, dynamic>).addAll(body!);
      }
    } else if (parts.length == 3 && parts[2] == 'submit') {
      if (items.isEmpty) {
        throw const ResourceFailure(
          status: 422,
          code: 'MATERIAL_REQUEST_EMPTY',
        );
      }
      request['status'] = 'PENDING_APPROVAL';
    } else if (parts.length == 3 && parts[2] == 'items') {
      if (items.any((item) => item['materialId'] == body!['materialId'])) {
        throw const ResourceFailure(
          status: 409,
          code: 'MATERIAL_REQUEST_ITEM_EXISTS',
        );
      }
      final material = materials.firstWhere(
        (row) => row['materialId'] == body!['materialId'],
      );
      request['items'] = [
        ...items,
        {
          'materialRequestItemId':
              '019a2f32-1234-7000-8000-${(_serial++).toString().padLeft(12, '0')}',
          'materialId': material['materialId'],
          'materialName': material['name'],
          'requestedQuantity': body!['requestedQuantity'],
          'unit': material['defaultUnit'],
          'specification': body['specification'],
        },
      ];
    } else {
      request['requiredDate'] = body!['requiredDate'];
    }
    request['etag'] = revision('mr-v1');
    return _out(request);
  }
}
