import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/task_management/data/task_api.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const _task = '019a2f32-1234-7000-8000-000000000023';

class _TaskFake extends ProjectFakeApi {
  _TaskFake() : super(roles: ['SITE_ENGINEER']);

  String status = 'NOT_STARTED';
  String get tag => '"task-v1.${(status == 'NOT_STARTED' ? 'A' : 'B') * 43}"';
  Map<String, Object?> get row => {
    'taskId': _task,
    'projectId': projectId,
    'title': 'Rebar layout',
    'status': status,
    'assignedToUserId': projectId,
    'assigneeName': 'Engineer',
    'dueDate': '2020-01-02',
    'canManage': false,
    'canOperate': true,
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
    if (path == '/projects/$projectId/tasks?page=1') {
      return ResourceResponse({
        'data': [row],
        'canCreate': false,
        'page': _page(1),
      }, null);
    }
    if (path == '/tasks/$_task') return ResourceResponse(row, tag);
    if (path == '/tasks/$_task/material-requirements?page=1') {
      return ResourceResponse({'data': [], 'page': _page(0)}, null);
    }
    if (path == '/tasks/$_task/start') {
      expect(method, 'POST');
      expect(ifMatch, tag);
      expect(body, isNull);
      status = 'IN_PROGRESS';
      return ResourceResponse(row, tag);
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

  Map<String, int> _page(int items) => {
    'number': 1,
    'size': 25,
    'totalItems': items,
    'totalPages': items,
  };
}

void main() {
  testWidgets(
    'assigned engineer opens and starts a Task without metadata controls',
    (tester) async {
      await start(tester, _TaskFake(), path: '/projects/$projectId/tasks');
      await tester.tap(find.text('Rebar layout'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Overdue'), findsOneWidget);
      expect(find.text('Edit Task'), findsNothing);
      await tap(tester, 'Start Task');
      await tap(tester, 'Start');
      expect(find.text('Complete Task'), findsOneWidget);
    },
  );

  test('Task adapter rejects a mismatched Project', () async {
    final fake = _TaskFake();
    final api = TaskApi(
      (path, {method = 'GET', body, ifMatch, cancellation}) async =>
          ResourceResponse({...fake.row, 'projectId': _task}, fake.tag),
    );
    await expectLater(
      api.save(projectId, {'title': 'Rebar layout'}, RequestCancellation()),
      throwsA(isA<TaskFailure>()),
    );
  });
}
