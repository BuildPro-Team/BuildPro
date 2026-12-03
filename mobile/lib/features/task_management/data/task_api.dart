import '../../authentication/data/authenticated_transport.dart';
import '../../material_requests/data/material_request_models.dart';
import '../../project_management/data/project_models.dart';

const taskStatusLabels = {
  'NOT_STARTED': 'Not started',
  'IN_PROGRESS': 'In progress',
  'COMPLETED': 'Completed',
};

class TaskFailure extends ProjectFailure {
  const TaskFailure({super.status, super.code, super.fields});

  @override
  String get message => switch (code) {
    'TASK_ASSIGNEE_REQUIRED' => 'Assign an eligible Site Engineer before starting or completing this Task.',
    'TASK_MATERIAL_REQUIREMENT_EXISTS' =>
      'This Material already has a requirement.',
    'TASK_PROJECT_COMPLETED' => 'The completed Project is read-only.',
    'INVALID_RESPONSE' => 'The Task response could not be verified.',
    _ => switch (status) {
      401 => 'Your session has ended. Sign in again.',
      403 || 404 => 'This Task or action is unavailable to your account.',
      409 || 412 || 428 => 'Review the latest Task details before retrying.',
      422 =>
        fields.contains('assignedToUserId')
            ? 'Select an eligible Site Engineer from this Project.'
            : 'Check the Task fields and try again.',
      _ => 'The Task request could not be completed. Reload and try again.',
    },
  };
}

class TaskInfo {
  const TaskInfo(
    this.id,
    this.projectId,
    this.title,
    this.status,
    this.dueDate,
    this.assignedTo,
    this.assignee,
    this.canManage,
    this.canOperate,
  );

  final String id, projectId, title, status;
  final String? dueDate, assignedTo, assignee;
  final bool canManage, canOperate;

  factory TaskInfo.fromJson(Object? raw) {
    final data = object(raw);
    final status = text(data['status']);
    final date = data['dueDate'];
    final canManage = data['canManage'];
    final canOperate = data['canOperate'];
    if (!taskStatusLabels.containsKey(status) ||
        (date != null &&
            (date is! String || requiredDateError(date) != null)) ||
        canManage is! bool ||
        canOperate is! bool) {
      invalidProjectResponse();
    }
    return TaskInfo(
      uuid(data['taskId']),
      uuid(data['projectId']),
      text(data['title']),
      status,
      date as String?,
      data['assignedToUserId'] == null ? null : uuid(data['assignedToUserId']),
      data['assigneeName'] == null ? null : text(data['assigneeName']),
      canManage,
      canOperate,
    );
  }

  String get summary {
    final today = DateTime.now().toUtc().toIso8601String().substring(0, 10);
    final date = dueDate;
    final overdue =
        status != 'COMPLETED' && date != null && date.compareTo(today) < 0;
    return '${taskStatusLabels[status]} · ${assignee ?? 'Unassigned'}\n'
        '${date == null ? 'No due date' : 'Due $date'}${overdue ? ' · Overdue' : ''}';
  }
}

class TaskRequirement {
  const TaskRequirement(
    this.id,
    this.taskId,
    this.name,
    this.quantity,
    this.unit,
    this.etag,
  );
  final String id, taskId, name, quantity, unit, etag;
  factory TaskRequirement.fromJson(Object? raw) {
    final data = object(raw);
    final quantity = text(data['requiredQuantity']);
    final etag = text(data['etag']);
    if (quantityError(quantity) != null || !strongProjectTag(etag, 'tmr-v1')) {
      invalidProjectResponse();
    }
    return TaskRequirement(
      uuid(data['taskMaterialRequirementId']),
      uuid(data['taskId']),
      text(data['materialName']),
      quantity,
      text(data['unit']),
      etag,
    );
  }
}

typedef TaskList = ({ProjectPage<TaskInfo> page, bool canCreate});
typedef TaskVersion = ({TaskInfo task, String etag});

class TaskApi {
  const TaskApi(this._request);
  final AuthenticatedRequest _request;

  Future<T> _read<T>(
    String path,
    RequestCancellation cancel,
    T Function(ResourceResponse) parse, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? tag,
    String? kind,
  }) async {
    try {
      if (kind != null && !strongProjectTag(tag, kind)) {
        throw const TaskFailure(status: 428);
      }
      final response = await _request(
        path,
        method: method,
        body: body,
        ifMatch: tag,
        cancellation: cancel,
      );
      cancel.check();
      return parse(response);
    } on ResourceFailure catch (error) {
      throw TaskFailure(
        status: error.status,
        code: error.code,
        fields: error.fields,
      );
    } on RequestCancelled {
      rethrow;
    } on TaskFailure {
      rethrow;
    } on Object {
      throw const TaskFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }

  Future<TaskList> list(
    String projectId,
    RequestCancellation cancel, {
    int page = 1,
    String status = '',
  }) => _read(
    '/projects/${uuid(projectId)}/tasks?page=$page${status.isEmpty ? '' : '&status=$status'}',
    cancel,
    (response) {
      final data = object(response.data);
      final rows = ProjectPage.fromJson(data, TaskInfo.fromJson);
      final canCreate = data['canCreate'];
      if (canCreate is! bool ||
          rows.data.any(
            (row) =>
                row.projectId != projectId ||
                status.isNotEmpty && row.status != status,
          )) {
        invalidProjectResponse();
      }
      return (page: rows, canCreate: canCreate);
    },
  );

  Future<TaskVersion> detail(String taskId, RequestCancellation cancel) =>
      _read(
        '/tasks/${uuid(taskId)}',
        cancel,
        (response) => _version(response, taskId: taskId),
      );

  Future<TaskVersion> save(
    String projectId,
    Map<String, Object?> body,
    RequestCancellation cancel, {
    TaskVersion? initial,
  }) {
    final taskId = initial?.task.id;
    return _read(
      taskId == null
          ? '/projects/${uuid(projectId)}/tasks'
          : '/tasks/${uuid(taskId)}',
      cancel,
      (response) => _version(response, taskId: taskId, projectId: projectId),
      method: taskId == null ? 'POST' : 'PATCH',
      body: body,
      tag: initial?.etag,
      kind: taskId == null ? null : 'task-v1',
    );
  }

  Future<TaskVersion> advance(TaskVersion version, RequestCancellation cancel) {
    final command = version.task.status == 'NOT_STARTED' ? 'start' : 'complete';
    return _read(
      '/tasks/${uuid(version.task.id)}/$command',
      cancel,
      (response) => _version(response, taskId: version.task.id),
      method: 'POST',
      tag: version.etag,
      kind: 'task-v1',
    );
  }

  Future<ProjectPage<TaskRequirement>> requirements(
    String taskId,
    int number,
    RequestCancellation cancel,
  ) => _read(
    '/tasks/${uuid(taskId)}/material-requirements?page=$number',
    cancel,
    (response) {
      final page = ProjectPage.fromJson(
        response.data,
        TaskRequirement.fromJson,
      );
      if (page.data.any((row) => row.taskId != taskId)) {
        invalidProjectResponse();
      }
      return page;
    },
  );

  Future<TaskRequirement> saveRequirement(
    String taskId,
    String? materialId,
    String quantity,
    RequestCancellation cancel, {
    TaskRequirement? requirement,
  }) => _read(
    requirement == null
        ? '/tasks/${uuid(taskId)}/material-requirements'
        : '/task-material-requirements/${uuid(requirement.id)}',
    cancel,
    (response) {
      final row = TaskRequirement.fromJson(response.data);
      if (row.taskId != taskId ||
          row.etag != response.etag ||
          requirement != null && requirement.id != row.id) {
        invalidProjectResponse();
      }
      return row;
    },
    method: requirement == null ? 'POST' : 'PATCH',
    body: {
      if (requirement == null) 'materialId': uuid(materialId),
      'requiredQuantity': quantity,
    },
    tag: requirement?.etag,
    kind: requirement == null ? null : 'tmr-v1',
  );

  TaskVersion _version(
    ResourceResponse response, {
    String? taskId,
    String? projectId,
  }) {
    final task = TaskInfo.fromJson(response.data);
    if (!strongProjectTag(response.etag, 'task-v1') ||
        taskId != null && task.id != taskId ||
        projectId != null && task.projectId != projectId) {
      invalidProjectResponse();
    }
    return (task: task, etag: response.etag!);
  }
}
