import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../material_requests/data/material_request_api.dart';
import '../../material_requests/data/material_request_models.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_api.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../rfqs/presentation/rfq_controls.dart';
import '../data/task_api.dart';

List<Widget> _feedback<T>(ProjectRead<T> read, String label) => [
  if (read.loading)
    Center(child: CircularProgressIndicator(semanticsLabel: 'Loading $label')),
  if (read.error case final error?) ...[
    ProjectNotice(error.message, error: true),
    TextButton(onPressed: read.refresh, child: const Text('Try again')),
  ],
];

class TaskListScreen extends StatefulWidget {
  const TaskListScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.projectId,
  });
  final AuthController auth;
  final TaskApi api;
  final String projectId;
  @override
  State<TaskListScreen> createState() => _TaskListScreenState();
}

class _TaskListScreenState extends State<TaskListScreen> {
  int _page = 1;
  String _status = '';
  late final _read = ProjectRead<TaskList>(
    (cancel) =>
        widget.api.list(widget.projectId, cancel, page: _page, status: _status),
  );

  @override
  void initState() {
    super.initState();
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.dispose();
    super.dispose();
  }

  Future<void> _open(String id) async {
    await Navigator.of(context).pushNamed(AppRoutes.task(id));
    if (mounted) await _read.refresh();
  }

  Future<void> _create() async {
    final result = await showDialog<TaskVersion>(
      context: context,
      useRootNavigator: false,
      builder: (_) => _TaskEditor(
        api: widget.api,
        projectId: widget.projectId,
        projects: ProjectApi(widget.auth.request),
      ),
    );
    if (mounted && result != null) await _open(result.task.id);
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Tasks',
    child: AnimatedBuilder(
      animation: _read,
      builder: (context, _) => ListView(
        padding: const EdgeInsets.all(20),
        children: [
          if (_read.data?.canCreate ?? false)
            FilledButton(onPressed: _create, child: const Text('New Task')),
          DropdownButtonFormField<String>(
            initialValue: _status,
            decoration: const InputDecoration(labelText: 'Status'),
            items: [
              const DropdownMenuItem(value: '', child: Text('All statuses')),
              for (final item in taskStatusLabels.entries)
                DropdownMenuItem(value: item.key, child: Text(item.value)),
            ],
            onChanged: (value) {
              _status = value ?? '';
              _page = 1;
              unawaited(_read.refresh());
            },
          ),
          ..._feedback(_read, 'Tasks'),
          if (_read.data case final data?) ...[
            if (data.page.data.isEmpty) const ProjectNotice('No Tasks found.'),
            for (final task in data.page.data)
              Card(
                child: ListTile(
                  title: Text(task.title),
                  subtitle: Text(task.summary),
                  onTap: () => _open(task.id),
                  trailing: const Icon(Icons.chevron_right),
                ),
              ),
            RfqPaging(
              number: _page,
              pages: data.page.totalPages,
              onPage: (value) {
                _page = value;
                unawaited(_read.refresh());
              },
            ),
          ],
        ],
      ),
    ),
  );
}

class TaskDetailScreen extends StatefulWidget {
  const TaskDetailScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.taskId,
  });
  final AuthController auth;
  final TaskApi api;
  final String taskId;
  @override
  State<TaskDetailScreen> createState() => _TaskDetailScreenState();
}

class _TaskDetailScreenState extends State<TaskDetailScreen> {
  int _page = 1;
  late final _task = ProjectRead<TaskVersion>(
    (cancel) => widget.api.detail(widget.taskId, cancel),
  );
  late final _requirements = ProjectRead<ProjectPage<TaskRequirement>>(
    (cancel) => widget.api.requirements(widget.taskId, _page, cancel),
  );
  final _write = ProjectWrite();

  @override
  void initState() {
    super.initState();
    unawaited(_task.refresh());
    unawaited(_requirements.refresh());
  }

  @override
  void dispose() {
    _task.dispose();
    _requirements.dispose();
    _write.dispose();
    super.dispose();
  }

  Future<void> _advance(TaskVersion version) async {
    if (!await confirmProjectAction(
          context,
          title: 'Change Task status',
          message: version.task.status == 'IN_PROGRESS'
              ? 'Completion freezes the Task and its requirements.'
              : 'Start work on this Task.',
          confirm: version.task.status == 'IN_PROGRESS' ? 'Complete' : 'Start',
        ) ||
        !mounted) {
      return;
    }
    final result = await _write.run(
      (cancel) => widget.api.advance(version, cancel),
    );
    if (!mounted) return;
    if (result != null) {
      _task.replace(result);
    } else if (_write.error case final error?) {
      if (error.denied) _task.fail(error);
      if (error.status == 412) await _task.refresh();
    }
  }

  Future<void> _edit(TaskVersion version) async {
    final result = await showDialog<TaskVersion>(
      context: context,
      useRootNavigator: false,
      builder: (_) => _TaskEditor(
        api: widget.api,
        projectId: version.task.projectId,
        projects: ProjectApi(widget.auth.request),
        initial: version,
      ),
    );
    if (!mounted) return;
    if (result != null) {
      _task.replace(result);
    } else {
      await _task.refresh();
    }
  }

  Future<void> _editRequirement(
    TaskInfo task, [
    TaskRequirement? existing,
  ]) async {
    final result = await showDialog<bool>(
      context: context,
      useRootNavigator: false,
      builder: (_) => _RequirementEditor(
        api: widget.api,
        taskId: task.id,
        catalog: MaterialRequestApi(widget.auth.request),
        initial: existing,
      ),
    );
    if (!mounted) return;
    await _requirements.refresh();
    if (mounted && result != true) await _task.refresh();
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Task',
    child: AnimatedBuilder(
      animation: Listenable.merge([_task, _requirements, _write]),
      builder: (context, _) => ListView(
        padding: const EdgeInsets.all(20),
        children: [
          ..._feedback(_task, 'Task'),
          if (_task.data case final value?) ...[
            Text(
              value.task.title,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            Text(value.task.summary),
            Wrap(
              spacing: 8,
              children: [
                if (value.task.canManage)
                  OutlinedButton(
                    onPressed: _write.pending ? null : () => _edit(value),
                    child: const Text('Edit Task'),
                  ),
                if (value.task.canOperate && value.task.assignedTo != null)
                  FilledButton(
                    onPressed: _write.pending ? null : () => _advance(value),
                    child: Text(
                      value.task.status == 'NOT_STARTED'
                          ? 'Start Task'
                          : 'Complete Task',
                    ),
                  ),
              ],
            ),
            if (_write.error case final error?)
              ProjectNotice(error.message, error: true),
            const SizedBox(height: 16),
            Text(
              'Material requirements',
              style: Theme.of(context).textTheme.titleLarge,
            ),
            if (value.task.canOperate)
              OutlinedButton(
                onPressed: () => _editRequirement(value.task),
                child: const Text('Add requirement'),
              ),
            ..._feedback(_requirements, 'Material requirements'),
            if (_requirements.data case final page?) ...[
              if (page.data.isEmpty)
                const ProjectNotice('No Material requirements yet.'),
              for (final row in page.data)
                Card(
                  child: ListTile(
                    title: Text(row.name),
                    subtitle: Text('${row.quantity} ${row.unit}'),
                    trailing: value.task.canOperate
                        ? IconButton(
                            tooltip: 'Change quantity',
                            icon: const Icon(Icons.edit_outlined),
                            onPressed: () => _editRequirement(value.task, row),
                          )
                        : null,
                  ),
                ),
              RfqPaging(
                number: _page,
                pages: page.totalPages,
                onPage: (value) {
                  _page = value;
                  unawaited(_requirements.refresh());
                },
              ),
            ],
          ],
        ],
      ),
    ),
  );
}

class _TaskEditor extends StatefulWidget {
  const _TaskEditor({
    required this.api,
    required this.projects,
    required this.projectId,
    this.initial,
  });
  final TaskApi api;
  final ProjectApi projects;
  final String projectId;
  final TaskVersion? initial;
  @override
  State<_TaskEditor> createState() => _TaskEditorState();
}

class _TaskEditorState extends State<_TaskEditor> {
  late final _title = TextEditingController(text: widget.initial?.task.title);
  late final _due = TextEditingController(text: widget.initial?.task.dueDate);
  final _search = TextEditingController();
  final _write = ProjectWrite();
  final _form = GlobalKey<FormState>();
  late TaskVersion? _initial = widget.initial;
  bool _assignmentChanged = false;
  late String _assignee = widget.initial?.task.assignedTo ?? '';
  late final _members = ProjectRead<ProjectPage<ProjectMember>>(
    (cancel) => widget.projects.members(
      widget.projectId,
      ProjectQuery(search: _search.text.trim(), pageSize: 100),
      cancel,
    ),
  );

  @override
  void initState() {
    super.initState();
    unawaited(_members.refresh());
  }

  @override
  void dispose() {
    _title.dispose();
    _due.dispose();
    _search.dispose();
    _write.dispose();
    _members.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final value = await _write.run(
      (cancel) => widget.api.save(
        widget.projectId,
        {
          'title': trimProjectText(_title.text),
          'dueDate': _due.text.isEmpty ? null : _due.text,
          if (_initial == null ||
              (_initial?.task.assignedTo ?? '') != _assignee)
            'assignedToUserId': _assignee.isEmpty ? null : _assignee,
        },
        cancel,
        initial: _initial,
      ),
    );
    if (!mounted) return;
    if (value != null) Navigator.of(context).pop(value);
  }

  Future<void> _reload() async {
    final original = _initial;
    if (original == null) return;
    final value = await _write.run(
      (cancel) => widget.api.detail(original.task.id, cancel),
    );
    if (!mounted) return;
    if (value != null && !value.task.canManage) {
      Navigator.of(context).pop();
      return;
    }
    if (value != null) {
      setState(() {
        _initial = value;
        if (!_assignmentChanged) _assignee = value.task.assignedTo ?? '';
      });
    }
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: Listenable.merge([_members, _write]),
    builder: (context, _) {
      final eligible = (_members.data?.data ?? [])
          .where((member) => member.buyerRoles.contains('SITE_ENGINEER'))
          .toList();
      return AlertDialog(
        title: Text(widget.initial == null ? 'New Task' : 'Edit Task'),
        content: SingleChildScrollView(
          child: Form(
            key: _form,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextFormField(
                  controller: _title,
                  decoration: const InputDecoration(labelText: 'Title'),
                  validator: projectNameError,
                ),
                TextFormField(
                  controller: _due,
                  decoration: const InputDecoration(
                    labelText: 'Due date (YYYY-MM-DD)',
                  ),
                  validator: (value) => value == null || value.isEmpty
                      ? null
                      : requiredDateError(value),
                ),
                TextField(
                  controller: _search,
                  decoration: InputDecoration(
                    labelText: 'Find a Site Engineer',
                    suffixIcon: IconButton(
                      tooltip: 'Search members',
                      onPressed: _members.refresh,
                      icon: const Icon(Icons.search),
                    ),
                  ),
                  onSubmitted: (_) => _members.refresh(),
                ),
                DropdownButton<String>(
                  value: _assignee,
                  isExpanded: true,
                  onChanged: _write.pending
                      ? null
                      : (value) => setState(() {
                          _assignmentChanged = true;
                          _assignee = value ?? '';
                        }),
                  items: [
                    DropdownMenuItem(
                      value: '',
                      enabled: _initial?.task.status != 'IN_PROGRESS',
                      child: const Text('Unassigned'),
                    ),
                    if (_assignee.isNotEmpty &&
                        !eligible.any((member) => member.userId == _assignee))
                      DropdownMenuItem(
                        value: _assignee,
                        child: Text(
                          widget.initial?.task.assignee ??
                              'Selected Site Engineer',
                        ),
                      ),
                    for (final member in eligible)
                      DropdownMenuItem(
                        value: member.userId,
                        child: Text(
                          member.fullName,
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                  ],
                ),
                ..._feedback(_members, 'Project members'),
                if (_write.error case final error?)
                  ProjectNotice(error.message, error: true),
                if (_write.error?.status == 412)
                  TextButton(
                    onPressed: _reload,
                    child: const Text('Reload latest Task'),
                  ),
              ],
            ),
          ),
        ),
        actions: [
          TextButton(
            onPressed: _write.pending
                ? null
                : () => Navigator.of(context).pop(),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: _write.pending || _write.error?.status == 412
                ? null
                : _save,
            child: const Text('Save Task'),
          ),
        ],
      );
    },
  );
}

class _RequirementEditor extends StatefulWidget {
  const _RequirementEditor({
    required this.api,
    required this.taskId,
    required this.catalog,
    this.initial,
  });
  final TaskApi api;
  final String taskId;
  final MaterialRequestApi catalog;
  final TaskRequirement? initial;
  @override
  State<_RequirementEditor> createState() => _RequirementEditorState();
}

class _RequirementEditorState extends State<_RequirementEditor> {
  final _search = TextEditingController();
  late final _quantity = TextEditingController(text: widget.initial?.quantity);
  late final _catalog = ProjectRead<List<CatalogChoice>>(
    (cancel) => widget.catalog.materials(_search.text.trim(), cancel),
  );
  final _write = ProjectWrite();
  final _form = GlobalKey<FormState>();
  String? _material;

  @override
  void initState() {
    super.initState();
    if (widget.initial == null) unawaited(_catalog.refresh());
  }

  @override
  void dispose() {
    _search.dispose();
    _quantity.dispose();
    _catalog.dispose();
    _write.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final result = await _write.run(
      (cancel) => widget.api.saveRequirement(
        widget.taskId,
        _material,
        _quantity.text,
        cancel,
        requirement: widget.initial,
      ),
    );
    if (mounted && result != null) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: Listenable.merge([_catalog, _write]),
    builder: (context, _) {
      final rows = _catalog.data ?? <CatalogChoice>[];
      return AlertDialog(
        title: Text(widget.initial?.name ?? 'Add Material requirement'),
        content: SingleChildScrollView(
          child: Form(
            key: _form,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (widget.initial == null) ...[
                  TextField(
                    controller: _search,
                    decoration: InputDecoration(
                      labelText: 'Find a Catalog Material',
                      suffixIcon: IconButton(
                        tooltip: 'Search Catalog',
                        onPressed: _catalog.refresh,
                        icon: const Icon(Icons.search),
                      ),
                    ),
                    onSubmitted: (_) => _catalog.refresh(),
                  ),
                  DropdownButtonFormField<String>(
                    initialValue: _material,
                    isExpanded: true,
                    decoration: const InputDecoration(labelText: 'Material'),
                    items: [
                      if (_material != null &&
                          !rows.any((row) => row.id == _material))
                        DropdownMenuItem(
                          value: _material,
                          child: const Text('Selected Material'),
                        ),
                      for (final row in rows)
                        DropdownMenuItem(
                          value: row.id,
                          child: Text(
                            '${row.name} (${row.unit})',
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                    ],
                    onChanged: (value) => _material = value,
                    validator: (value) =>
                        value == null ? 'Select a Material.' : null,
                  ),
                  ..._feedback(_catalog, 'Catalog'),
                  const Text(
                    'The Material and its Catalog unit become fixed when saved.',
                  ),
                ] else
                  Text(widget.initial!.unit),
                TextFormField(
                  controller: _quantity,
                  keyboardType: const TextInputType.numberWithOptions(
                    decimal: true,
                  ),
                  decoration: const InputDecoration(
                    labelText: 'Required quantity',
                  ),
                  validator: (value) => quantityError(value ?? ''),
                ),
                if (_write.error case final error?)
                  ProjectNotice(error.message, error: true),
              ],
            ),
          ),
        ),
        actions: [
          TextButton(
            onPressed: _write.pending
                ? null
                : () => Navigator.of(context).pop(),
            child: const Text('Close'),
          ),
          FilledButton(
            onPressed: _write.pending || _write.error?.status == 412
                ? null
                : _save,
            child: const Text('Save requirement'),
          ),
        ],
      );
    },
  );
}

Future<String?> chooseProjectTask(
  BuildContext context,
  TaskApi api,
  String projectId,
) => showDialog<String>(
  context: context,
  useRootNavigator: false,
  builder: (_) => _TaskPicker(api: api, projectId: projectId),
);

class _TaskPicker extends StatefulWidget {
  const _TaskPicker({required this.api, required this.projectId});
  final TaskApi api;
  final String projectId;
  @override
  State<_TaskPicker> createState() => _TaskPickerState();
}

class _TaskPickerState extends State<_TaskPicker> {
  int _page = 1;
  late final _read = ProjectRead<TaskList>(
    (cancel) => widget.api.list(widget.projectId, cancel, page: _page),
  );

  @override
  void initState() {
    super.initState();
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
    title: const Text('Link a Task'),
    content: SizedBox(
      width: 360,
      child: AnimatedBuilder(
        animation: _read,
        builder: (context, _) => SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              ..._feedback(_read, 'Tasks'),
              if (_read.data case final data?) ...[
                if (data.page.data.isEmpty)
                  const ProjectNotice('This Project has no Tasks.'),
                for (final task in data.page.data)
                  ListTile(
                    title: Text(task.title),
                    subtitle: Text(taskStatusLabels[task.status]!),
                    onTap: () => Navigator.of(context).pop(task.id),
                  ),
                RfqPaging(
                  number: _page,
                  pages: data.page.totalPages,
                  onPage: (value) {
                    _page = value;
                    unawaited(_read.refresh());
                  },
                ),
              ],
            ],
          ),
        ),
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.of(context).pop(),
        child: const Text('Cancel'),
      ),
      TextButton(
        onPressed: () => Navigator.of(context).pop(''),
        child: const Text('No linked Task'),
      ),
    ],
  );
}
