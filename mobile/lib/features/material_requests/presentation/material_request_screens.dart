import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';

import '../../task_management/data/task_api.dart';
import '../../task_management/presentation/task_screens.dart';
import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/data/project_api.dart';
import '../../project_management/presentation/project_controls.dart';
import '../data/material_request_api.dart';
import '../data/material_request_models.dart';
import 'material_request_approval_panels.dart';
import '../../../shared/widgets/bp_status.dart';
import '../../../core/l10n/app_language.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';

String materialRequestsRoute(String projectId) =>
    '/projects/$projectId/material-requests';
String materialRequestRoute(String requestId) =>
    '/material-requests/$requestId';

Widget materialRequestStatus(String status) =>
    BpStatusPill(materialRequestStatusLabel(status), tone: statusTone(status));

// Includes the year (any past or future date is valid) and formats the calendar
// date from its components, so no time-zone conversion can shift the day.
String _displayDate(BuildContext context, String? value) => value == null
    ? 'Not set'
    : MaterialLocalizations.of(context)
          .formatShortDate(parseRequiredDate(value));

const _requestLifecycle = ['DRAFT', 'PENDING_APPROVAL', 'APPROVED'];

const _completedNotice =
    'This Project is completed. Material Requests are read-only.';

// Recheck Project status before a write without substituting the draft revision.
Future<bool> _checkActiveProject(
  ProjectApi api,
  ProjectRead<VersionedProject> state,
  String projectId,
  RequestCancellation cancel,
) async {
  try {
    final latest = await api.detail(projectId, cancel);
    if (cancel.isCancelled) return false;
    state.replace(latest);
    return latest.project.status == 'ACTIVE';
  } on ProjectFailure catch (failure) {
    if (!cancel.isCancelled) state.fail(failure);
    return false;
  }
}

Widget _projectAccessNotice(
  BuildContext context,
  ProjectRead<VersionedProject> project,
) => ProjectNotice(
  context.tr(
    project.data?.project.status == 'COMPLETED'
        ? _completedNotice
        : project.loading
        ? 'Checking Project status…'
        : 'Project status could not be checked. Reload and try again.',
  ),
);

class MaterialRequestListScreen extends StatefulWidget {
  const MaterialRequestListScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.projectId,
  });
  final AuthController auth;
  final MaterialRequestApi api;
  final String projectId;
  @override
  State<MaterialRequestListScreen> createState() =>
      _MaterialRequestListScreenState();
}

class _MaterialRequestListScreenState extends State<MaterialRequestListScreen> {
  late String _status;
  int _page = 1;
  late ProjectRead<ProjectPage<MaterialRequest>> _read = _reader();
  final _write = ProjectWrite();
  bool _creating = false;
  late final _projects = ProjectApi(widget.auth.request);
  late final _project = ProjectRead<VersionedProject>(
    (cancel) => _projects.detail(widget.projectId, cancel),
  );
  String? _requiredDate, _taskId;
  bool get _projectActive => _project.data?.project.status == 'ACTIVE';
  bool get _createDisabled => !_projectActive || _write.pending;

  ProjectRead<ProjectPage<MaterialRequest>> _reader() => ProjectRead(
    (cancel) =>
        widget.api.list(widget.projectId, cancel, page: _page, status: _status),
  );

  @override
  void initState() {
    super.initState();
    _status = canReviewMaterialRequests(widget.auth.current!)
        ? 'PENDING_APPROVAL'
        : '';
    _reload();
  }

  void _query({String? status, int? page}) {
    setState(() {
      _status = status ?? _status;
      _page = page ?? 1;
      _read.dispose();
      _read = _reader();
    });
    unawaited(_read.refresh());
  }

  void _reload() {
    if (canCreateMaterialRequests(widget.auth.current!)) {
      unawaited(_project.refresh());
    }
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.dispose();
    _write.dispose();
    _project.dispose();
    super.dispose();
  }

  Future<void> _pickDate() async {
    final picked = await showDatePicker(
      context: context,
      useRootNavigator: false,
      initialDate: initialRequiredDate(_requiredDate),
      firstDate: firstRequiredDate,
      lastDate: lastRequiredDate,
    );
    if (picked != null && mounted) {
      setState(() => _requiredDate = formatRequiredDate(picked));
    }
  }

  Future<void> _pickTask() async {
    final task = await chooseProjectTask(
      context,
      TaskApi(widget.auth.request),
      widget.projectId,
    );
    if (task != null && mounted) {
      setState(() => _taskId = task.isEmpty ? null : task);
    }
  }

  Future<void> _create() async {
    if (_createDisabled || !canCreateMaterialRequests(widget.auth.current!)) {
      return;
    }
    final result = await _write.run<VersionedMaterialRequest?>((cancel) async {
      if (!await _checkActiveProject(
        _projects,
        _project,
        widget.projectId,
        cancel,
      )) {
        return null;
      }
      return widget.api.create(
        widget.projectId,
        _requiredDate,
        cancel,
        taskId: _taskId,
      );
    });
    if (!mounted) return;
    if (result != null) {
      setState(() => _creating = false);
      await Navigator.of(
        context,
      ).pushNamed(materialRequestRoute(result.request.id), arguments: result);
      if (mounted) _reload();
    } else if (_write.error?.denied ?? false) {
      setState(() => _creating = false);
      _read.fail(_write.error!);
    } else if (_write.error?.code == 'MATERIAL_REQUEST_INVALID_TRANSITION') {
      await _project.refresh();
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = widget.auth.current!;
    final engineer = canCreateMaterialRequests(session);
    final pendingQueue =
        canReviewMaterialRequests(session) && _status == 'PENDING_APPROVAL';
    return ProjectFrame(
      auth: widget.auth,
      title: 'Material Requests',
      child: AnimatedBuilder(
        animation: Listenable.merge([_read, _write, _project]),
        builder: (context, _) => ListView(
          padding: const EdgeInsets.all(20),
          children: [
            BpPageHeader(
              eyebrow: 'Project demand',
              title: 'Material Requests',
              subtitle: engineer
                  ? 'Draft, edit and submit your Material Requests for this Project.'
                  : 'Material Requests raised for this Project. Your access is read-only.',
            ),
            const SizedBox(height: 12),
            if (engineer && !_projectActive)
              _projectAccessNotice(context, _project),
            if (engineer && _project.error != null && _read.error == null)
              OutlinedButton(
                onPressed: _reload,
                child: Text(context.tr('Reload latest data')),
              ),
            if (engineer &&
                _projectActive &&
                !_creating &&
                !(_read.error?.denied ?? false))
              FilledButton(
                onPressed: () => setState(() {
                  _write.clear();
                  _creating = true;
                }),
                child: Text(context.tr('New Material Request')),
              ),
            if (_creating && engineer) ...[
              const BpSectionHeader('New Material Request'),
              Text(
                context.tr(
                  'The request starts as a draft. Add items before submitting it.',
                ),
              ),
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(context.tr('Required date (optional)')),
                subtitle: Text(_displayDate(context, _requiredDate)),
                trailing: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    if (_requiredDate != null)
                      IconButton(
                        tooltip: context.tr('Clear required date'),
                        onPressed: _createDisabled
                            ? null
                            : () => setState(() => _requiredDate = null),
                        icon: const Icon(Icons.clear),
                      ),
                    IconButton(
                      tooltip: context.tr('Choose required date'),
                      onPressed: _createDisabled ? null : _pickDate,
                      icon: const Icon(Icons.event),
                    ),
                  ],
                ),
              ),
              OutlinedButton(
                onPressed: _createDisabled ? null : _pickTask,
                child: Text(
                  _taskId == null ? 'Link a Task' : 'Change selected Task',
                ),
              ),
              if (_write.error case final error?)
                ProjectNotice(error.message, error: true),
              Wrap(
                spacing: 12,
                children: [
                  FilledButton(
                    onPressed: _createDisabled ? null : _create,
                    child: Text(
                      context.tr(_write.pending ? 'Creating…' : 'Create draft'),
                    ),
                  ),
                  OutlinedButton(
                    onPressed: _write.pending
                        ? null
                        : () => setState(() => _creating = false),
                    child: Text(context.tr('Cancel')),
                  ),
                ],
              ),
            ],
            const SizedBox(height: 12),
            if (pendingQueue)
              Semantics(
                header: true,
                child: Text(
                  context.tr('Pending approval queue'),
                  style: Theme.of(context).textTheme.titleLarge,
                ),
              ),
            DropdownButtonFormField<String>(
              initialValue: _status,
              isExpanded: true,
              decoration: InputDecoration(labelText: context.tr('Status')),
              items: [
                DropdownMenuItem(
                  value: '',
                  child: Text(context.tr('All statuses')),
                ),
                for (final status in materialRequestStatuses)
                  DropdownMenuItem(
                    value: status,
                    child: Text(materialRequestStatusLabel(status)),
                  ),
              ],
              onChanged: (value) => _query(status: value ?? ''),
            ),
            if (pendingQueue && _read.data != null)
              OutlinedButton(
                onPressed: _reload,
                child: Text(context.tr('Refresh pending requests')),
              ),
            if (_read.loading)
              const Padding(
                padding: EdgeInsets.symmetric(vertical: BpSpace.md),
                child: BpStateCard.loading('Loading Material Requests…'),
              ),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: _reload,
                child: Text(context.tr('Reload latest data')),
              ),
            ],
            if (_read.data case final page?) ...[
              ProjectNotice(
                '${page.totalItems} ${context.tr(page.totalItems == 1 ? 'Material Request' : 'Material Requests')}',
              ),
              if (page.data.isEmpty)
                Text(
                  context.tr(
                    pendingQueue
                        ? 'No requests pending approval.'
                        : _status.isNotEmpty
                        ? 'No Material Requests found. Try another status filter.'
                        : 'No Material Requests found.',
                  ),
                ),
              for (final row in page.data)
                Card(
                  child: ListTile(
                    contentPadding: EdgeInsets.symmetric(
                      horizontal: BpSpace.lg,
                      vertical: BpSpace.sm,
                    ),
                    title: Padding(
                      padding: EdgeInsets.only(bottom: BpSpace.xs),
                      child: Text(
                        context.tr('Request by {requestedByName}', {
                          'requestedByName': row.requestedByName,
                        }),
                      ),
                    ),
                    subtitle: Wrap(
                      spacing: BpSpace.sm,
                      runSpacing: BpSpace.xs,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        materialRequestStatus(row.status),
                        Text(
                          '${row.itemCount} ${row.itemCount == 1 ? 'item' : 'items'} · Required ${_displayDate(context, row.requiredDate)}',
                        ),
                      ],
                    ),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () async {
                      await Navigator.of(context)
                          .pushNamed(materialRequestRoute(row.id));
                      if (mounted) _reload();
                    },
                  ),
                ),
              if (page.totalPages > 1)
                Wrap(
                  spacing: 12,
                  alignment: WrapAlignment.center,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    OutlinedButton(
                      onPressed: page.number > 1
                          ? () => _query(page: page.number - 1)
                          : null,
                      child: Text(context.tr('Previous')),
                    ),
                    Text(
                      context.tr('Page {number} of {totalPages}', {
                        'number': page.number,
                        'totalPages': page.totalPages,
                      }),
                    ),
                    OutlinedButton(
                      onPressed: page.number < page.totalPages
                          ? () => _query(page: page.number + 1)
                          : null,
                      child: Text(context.tr('Next')),
                    ),
                  ],
                ),
            ],
          ],
        ),
      ),
    );
  }
}

enum _Mode { view, picking, adding, editing }

class MaterialRequestDetailScreen extends StatefulWidget {
  const MaterialRequestDetailScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.requestId,
    this.initial,
  });
  final AuthController auth;
  final MaterialRequestApprovalApi api;
  final String requestId;
  final VersionedMaterialRequest? initial;
  @override
  State<MaterialRequestDetailScreen> createState() =>
      _MaterialRequestDetailScreenState();
}

class _MaterialRequestDetailScreenState
    extends State<MaterialRequestDetailScreen> {
  late final _read = ProjectRead<VersionedMaterialRequest>(
    (cancel) => widget.api.detail(widget.requestId, cancel),
    initial: widget.initial,
  );
  final _write = ProjectWrite();
  late final _projects = ProjectApi(widget.auth.request);
  String? _projectId;
  late final _project = ProjectRead<VersionedProject>(
    (cancel) => _projects.detail(_projectId!, cancel),
  );
  late final AppLifecycleListener _lifecycle;

  void _refreshProject() {
    if (_projectId != null) unawaited(_project.refresh());
  }

  // Draft input lives here so a background refresh never discards it.
  final _quantity = TextEditingController();
  final _specification = TextEditingController();
  final _search = TextEditingController();
  _Mode _mode = _Mode.view;
  CatalogChoice? _material;
  MaterialRequestItem? _item;
  bool _validate = false;
  String? _message;
  ProjectRead<List<CatalogChoice>>? _catalog;
  RequestCancellation? _refresh;
  bool _revisionRefreshRequired = false;
  String? _rejectedRevision;
  bool get _writeDisabled =>
      _write.pending ||
      _revisionRefreshRequired ||
      _project.data?.project.status != 'ACTIVE';

  @override
  void initState() {
    super.initState();
    _read.addListener(_changed);
    _lifecycle = AppLifecycleListener(onResume: _refreshProject);
    _changed();
    if (widget.initial == null) unawaited(_read.refresh());
  }

  void _changed() {
    final id = _read.data?.request.projectId;
    if (id != null && id != _projectId) {
      _projectId = id;
      _refreshProject();
    }
    if (_read.error?.denied ?? false) {
      _mode = _Mode.view;
      _message = null;
      _quantity.clear();
      _specification.clear();
    }
  }

  @override
  void dispose() {
    _read.removeListener(_changed);
    _read.dispose();
    _lifecycle.dispose();
    _project.dispose();
    _write.dispose();
    _catalog?.dispose();
    _refresh?.cancel();
    _quantity.dispose();
    _specification.dispose();
    _search.dispose();
    super.dispose();
  }

  void _searchCatalog() {
    _catalog?.dispose();
    final search = _search.text;
    _catalog = ProjectRead((cancel) => widget.api.materials(search, cancel));
    unawaited(_catalog!.refresh());
    setState(() {});
  }

  Future<void> _perform(
    Future<VersionedMaterialRequest> Function(
      String etag,
      RequestCancellation cancel,
    )
    action,
    String success, {
    bool keepMode = false,
  }) async {
    final current = _read.data;
    final session = widget.auth.current;
    if (current == null ||
        session == null ||
        !canEditMaterialRequest(session, current.request) ||
        _writeDisabled) {
      return;
    }
    setState(() => _message = null);
    final result = await _write.run<VersionedMaterialRequest?>((cancel) async {
      if (!await _checkActiveProject(
        _projects,
        _project,
        current.request.projectId,
        cancel,
      )) {
        return null;
      }
      return action(current.etag, cancel);
    });
    if (!mounted) return;
    setState(() {
      if (result != null) {
        _read.replace(result);
        if (!keepMode) _mode = _Mode.view;
        _message = success;
        _validate = false;
        return;
      }
      final failure = _write.error;
      if (failure == null) return;
      if (failure.status == 404) {
        _read.fail(failure);
      } else if (failure.conflict) {
        _revisionRefreshRequired = true;
        _rejectedRevision = failure.status == 412 ? current.etag : null;
        _message = 'The latest version is being loaded. Your unsaved input is kept; review it before trying again.';
        unawaited(_refreshKeepingDraft());
        _refreshProject();
      }
    });
  }

  Future<void> _refreshKeepingDraft() async {
    if (_refresh != null) return;
    final request = _refresh = RequestCancellation();
    try {
      final latest = await widget.api.detail(widget.requestId, request);
      if (!mounted || request.isCancelled) return;
      if (latest.etag == _rejectedRevision) {
        _message =
            'A newer revision is unavailable. Reload before submitting again.';
        return;
      }
      _revisionRefreshRequired = false;
      _rejectedRevision = null;
      _read.replace(latest);
    } on ProjectFailure catch (failure) {
      if (mounted && !request.isCancelled) _read.fail(failure);
    } on RequestCancelled {
      // The private route owns the request.
    } finally {
      if (mounted && !request.isCancelled) {
        setState(() => _refresh = null);
      }
    }
  }

  Future<void> _changeDate(MaterialRequest request) async {
    // Any stored date is a valid initial date (a past date set elsewhere must not break the picker).
    final picked = await showDatePicker(
      context: context,
      useRootNavigator: false,
      initialDate: initialRequiredDate(request.requiredDate),
      firstDate: firstRequiredDate,
      lastDate: lastRequiredDate,
    );
    if (picked == null || !mounted) return;
    await _perform(
      (etag, cancel) => widget.api.updateRequiredDate(
        widget.requestId,
        formatRequiredDate(picked),
        etag,
        cancel,
      ),
      'Required date saved.',
    );
  }

  Future<void> _changeTask(MaterialRequest request) async {
    final selected = await chooseProjectTask(
      context,
      TaskApi(widget.auth.request),
      request.projectId,
    );
    if (selected == null || !mounted) return;
    await _perform(
      (etag, cancel) => widget.api.updateTask(
        widget.requestId,
        selected.isEmpty ? null : selected,
        etag,
        cancel,
      ),
      'Linked Task saved.',
    );
  }

  Future<void> _saveItem() async {
    setState(() => _validate = true);
    if (quantityError(_quantity.text) != null ||
        specificationError(_specification.text) != null) {
      return;
    }
    final quantity = _quantity.text;
    final specification = normalizeSpecification(_specification.text);
    if (_mode == _Mode.adding) {
      final material = _material!;
      await _perform(
        (etag, cancel) => widget.api.addItem(
          widget.requestId,
          materialId: material.id,
          requestedQuantity: quantity,
          specification: specification,
          etag: etag,
          cancellation: cancel,
        ),
        'Item added.',
      );
    } else {
      final item = _item!;
      final changes = <String, Object?>{
        if (quantity != item.requestedQuantity) 'requestedQuantity': quantity,
        if (specification != item.specification) 'specification': specification,
      };
      await _perform(
        (etag, cancel) => widget.api.changeItem(
          widget.requestId,
          item.id,
          changes.isEmpty ? {'requestedQuantity': quantity} : changes,
          etag,
          cancel,
        ),
        'Item saved.',
      );
    }
  }

  Future<void> _remove(MaterialRequestItem item) async {
    _write.clear();
    final yes = await confirmProjectAction(
      context,
      title: 'Remove item?',
      message: context.tr('Remove {materialName} from this request?', {
        'materialName': item.materialName,
      }),
      confirm: 'Remove item',
    );
    if (!mounted || !yes) return;
    await _perform(
      (etag, cancel) =>
          widget.api.removeItem(widget.requestId, item.id, etag, cancel),
      'Item removed.',
      keepMode: true,
    );
  }

  Future<void> _submit(MaterialRequest request) async {
    _write.clear();
    final count = request.items.length;
    final yes = await confirmProjectAction(
      context,
      title: 'Submit for approval?',
      message:
          'Submit this request with $count ${count == 1 ? 'item' : 'items'}? You cannot edit it while it is pending approval.',
      confirm: 'Submit request',
    );
    if (!mounted || !yes) return;
    await _perform(
      (etag, cancel) => widget.api.submit(widget.requestId, etag, cancel),
      'Submitted for approval. The request is now read-only.',
    );
  }

  void _startItem(
    _Mode mode, {
    CatalogChoice? material,
    MaterialRequestItem? item,
  }) {
    setState(() {
      _write.clear();
      _mode = mode;
      _material = material;
      _item = item;
      _validate = false;
      _quantity.text = item?.requestedQuantity ?? '';
      _specification.text = item?.specification ?? '';
    });
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Material Request',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write, _project, ?_catalog]),
      builder: (context, _) {
        final current = _read.data?.request;
        final session = widget.auth.current;
        final author =
            current != null &&
            session != null &&
            canEditMaterialRequest(session, current);
        final active = _project.data?.project.status == 'ACTIVE';
        final editable = author && active;
        final manager = session != null && canReviewMaterialRequests(session);
        final originator =
            current != null &&
            session != null &&
            current.requestedByUserId == session.id.toLowerCase();
        final canDecide =
            manager && !originator && current?.status == 'PENDING_APPROVAL';
        final showHistory =
            current != null &&
            current.status != 'DRAFT' &&
            (manager ||
                (originator && session.roles.contains('SITE_ENGINEER')));
        return ListView(
          padding: const EdgeInsets.all(20),
          children: [
            if (_read.loading)
              const BpStateCard.loading('Loading Material Request…'),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: () {
                  _refreshProject();
                  unawaited(
                    _revisionRefreshRequired
                        ? _refreshKeepingDraft()
                        : _read.refresh(),
                  );
                },
                child: Text(context.tr('Reload latest data')),
              ),
            ],
            if (_message != null && _mode == _Mode.view)
              ProjectNotice(_message!),
            if (_revisionRefreshRequired &&
                _refresh == null &&
                _read.error == null)
              OutlinedButton(
                onPressed: _refreshKeepingDraft,
                child: Text(context.tr('Reload latest data')),
              ),
            if (current != null) ...[
              Align(
                alignment: AlignmentDirectional.centerStart,
                child: materialRequestStatus(current.status),
              ),
              Text(
                context.tr(
                  'Requested by {requestedByName} · Created {projectDate}',
                  {
                    'requestedByName': current.requestedByName,
                    'projectDate': projectDate(context, current.createdAt),
                  },
                ),
              ),
              if (_mode == _Mode.view && _write.error != null)
                ProjectNotice(_write.error!.message, error: true),
              if (!active && (author || canDecide))
                _projectAccessNotice(context, _project)
              else if (!author && !canDecide)
                ProjectNotice(
                  editableMaterialRequestStatuses.contains(current.status)
                      ? 'You have read-only access to this request.'
                      : 'This request is ${materialRequestStatusLabel(current.status).toLowerCase()} and its content is read-only.',
                ),
              if (_project.error != null && (author || canDecide))
                OutlinedButton(
                  onPressed: _refreshProject,
                  child: Text(context.tr('Reload latest data')),
                ),
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(context.tr('Required date')),
                subtitle: Text(_displayDate(context, current.requiredDate)),
                trailing: editable
                    ? Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          if (current.requiredDate != null)
                            IconButton(
                              tooltip: context.tr('Clear required date'),
                              onPressed: _writeDisabled
                                  ? null
                                  : () => _perform(
                                      (etag, cancel) =>
                                          widget.api.updateRequiredDate(
                                            widget.requestId,
                                            null,
                                            etag,
                                            cancel,
                                          ),
                                      'Required date cleared.',
                                    ),
                              icon: Icon(Icons.clear),
                            ),
                          IconButton(
                            tooltip: context.tr('Change required date'),
                            onPressed: _writeDisabled
                                ? null
                                : () => _changeDate(current),
                            icon: Icon(Icons.event),
                          ),
                        ],
                      )
                    : null,
              ),
              Divider(),
              Text(
                context.tr('Items'),
                style: Theme.of(context).textTheme.titleLarge,
              ),
              if (current.items.isEmpty) Text(context.tr('No items yet.')),
              for (final item in current.items)
                if (author && _mode == _Mode.editing && _item?.id == item.id)
                  _itemForm(context, item.materialName, item.unit)
                else
                  Card(
                    child: ListTile(
                      leading: Icon(Icons.inventory_2_outlined),
                      title: Text(item.materialName),
                      subtitle: Text(
                        '${item.requestedQuantity} ${item.unit}${item.specification == null ? '' : '\n${item.specification}'}',
                      ),
                      isThreeLine: item.specification != null,
                      trailing: editable
                          ? Row(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                IconButton(
                                  tooltip: context.tr('Edit {materialName}', {
                                    'materialName': item.materialName,
                                  }),
                                  onPressed: _writeDisabled
                                      ? null
                                      : () => _startItem(
                                          _Mode.editing,
                                          item: item,
                                        ),
                                  icon: Icon(Icons.edit_outlined),
                                ),
                                IconButton(
                                  tooltip: context.tr('Remove {materialName}', {
                                    'materialName': item.materialName,
                                  }),
                                  onPressed: _writeDisabled
                                      ? null
                                      : () => _remove(item),
                                  icon: Icon(Icons.delete_outline),
                                ),
                              ],
                            )
                          : null,
                    ),
                  ),
              if (editable) ...[
                const SizedBox(height: 12),
                if (_mode == _Mode.view || _mode == _Mode.editing)
                  OutlinedButton(
                    onPressed: _writeDisabled
                        ? null
                        : () {
                            _startItem(_Mode.picking);
                            _searchCatalog();
                          },
                    child: Text(context.tr('Add item')),
                  ),
              ],
              if (author && _mode == _Mode.picking) _picker(context, current),
              if (author && _mode == _Mode.adding)
                _itemForm(context, _material!.name, _material!.unit),
              if (editable) ...[
                const SizedBox(height: 12),
                if (current.items.isEmpty)
                  Text(context.tr('Add at least one item before submitting.')),
                FilledButton(
                  onPressed: _writeDisabled || current.items.isEmpty
                      ? null
                      : () => _submit(current),
                  child: Text(context.tr('Submit for approval')),
                ),
              ],
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(context.tr('Linked Task')),
                subtitle: Text(
                  current.taskId == null
                      ? 'No linked Task'
                      : 'Open linked Task',
                ),
                onTap: current.taskId == null
                    ? null
                    : () =>
                          Navigator.of(context)
                              .pushNamed(AppRoutes.task(current.taskId!)),
                trailing: editable && current.status == 'DRAFT'
                    ? IconButton(
                        tooltip: context.tr('Change linked Task'),
                        icon: const Icon(Icons.edit_outlined),
                        onPressed: _writeDisabled
                            ? null
                            : () => _changeTask(current),
                      )
                    : null,
              ),
              if (_requestLifecycle.contains(current.status))
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: BpSpace.md),
                  child: BpTimeline(
                    label: 'Request lifecycle',
                    steps: [
                      for (final code in _requestLifecycle)
                        materialRequestStatusLabel(code),
                    ],
                    current: _requestLifecycle.indexOf(current.status),
                  ),
                ),
              if (canDecide)
                MaterialRequestDecisionPanel(
                  key: ValueKey(current.id),
                  api: widget.api,
                  requestId: widget.requestId,
                  initial: _read.data,
                  onDecisionSaved: _read.replace,
                  projectActive: active,
                  checkProject: (cancel) => _checkActiveProject(
                    _projects,
                    _project,
                    current.projectId,
                    cancel,
                  ),
                  refreshProject: _refreshProject,
                ),
              if (showHistory)
                MaterialRequestHistoryPanel(
                  key: ValueKey(_read.data!.etag),
                  api: widget.api,
                  requestId: widget.requestId,
                ),
            ],
          ],
        );
      },
    ),
  );

  Widget _picker(BuildContext context, MaterialRequest request) {
    final requested = request.items.map((item) => item.materialId).toSet();
    final catalog = _catalog;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          context.tr('Add a Material'),
          style: Theme.of(context).textTheme.titleMedium,
        ),
        TextField(
          controller: _search,
          enabled: !_writeDisabled,
          maxLength: 200,
          decoration: InputDecoration(
            labelText: context.tr('Search Materials'),
            suffixIcon: IconButton(
              tooltip: context.tr('Search'),
              onPressed: _writeDisabled ? null : _searchCatalog,
              icon: const Icon(Icons.search),
            ),
          ),
          onSubmitted: (_) => _searchCatalog(),
        ),
        if (catalog?.loading ?? false)
          const Center(child: CircularProgressIndicator()),
        if (catalog?.error case final error?)
          ProjectNotice(error.message, error: true),
        if (catalog?.data case final rows?) ...[
          if (rows.isEmpty) Text(context.tr('No Materials match this search.')),
          for (final material in rows)
            ListTile(
              title: Text(material.name),
              subtitle: Text('${material.category} · ${material.unit}'),
              trailing: requested.contains(material.id)
                  ? Text(context.tr('Already requested'))
                  : TextButton(
                      onPressed: _writeDisabled
                          ? null
                          : () => _startItem(_Mode.adding, material: material),
                      child: Text(
                        context.tr('Choose'),
                        semanticsLabel: context.tr('Choose {name}', {
                          'name': material.name,
                        }),
                      ),
                    ),
            ),
        ],
        OutlinedButton(
          onPressed: () => setState(() => _mode = _Mode.view),
          child: Text(context.tr('Cancel')),
        ),
      ],
    );
  }

  Widget _itemForm(BuildContext context, String title, String unit) {
    final serverQuantity =
        _write.error?.status == 422 &&
        (_write.error!.fields.contains('requestedQuantity') ||
            _write.error!.fields.isEmpty);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              '$title ($unit)',
              style: Theme.of(context).textTheme.titleMedium,
            ),
            TextField(
              controller: _quantity,
              autofocus: true,
              enabled: !_writeDisabled,
              keyboardType: const TextInputType.numberWithOptions(
                decimal: true,
              ),
              decoration: InputDecoration(
                labelText: context.tr('Quantity in {unit}', {'unit': unit}),
                helperText: context.tr(
                  'Greater than 0; up to 3 decimal places.',
                ),
                errorText: _validate || serverQuantity
                    ? quantityError(_quantity.text) ??
                          (serverQuantity ? quantityError('0') : null)
                    : null,
              ),
              onChanged: (_) => setState(() {}),
            ),
            TextField(
              controller: _specification,
              enabled: !_writeDisabled,
              minLines: 1,
              maxLines: 4,
              decoration: InputDecoration(
                labelText: context.tr('Specification (optional)'),
                helperText: context.tr(
                  'Up to {specificationLimit} characters.',
                  {'specificationLimit': specificationLimit},
                ),
                errorText: specificationError(_specification.text),
              ),
              onChanged: (_) => setState(() {}),
            ),
            if (_message case final message?) ProjectNotice(message),
            if (_write.error case final error?)
              ProjectNotice(error.message, error: true),
            Wrap(
              spacing: 12,
              children: [
                FilledButton(
                  onPressed: _writeDisabled ? null : _saveItem,
                  child: Text(
                    context.tr(
                      _write.pending
                          ? 'Saving…'
                          : _mode == _Mode.adding
                          ? 'Add item'
                          : 'Save item',
                    ),
                  ),
                ),
                OutlinedButton(
                  onPressed: _write.pending
                      ? null
                      : () => setState(() {
                          _write.clear();
                          _mode = _mode == _Mode.adding
                              ? _Mode.picking
                              : _Mode.view;
                        }),
                  child: Text(
                    _mode == _Mode.adding
                        ? 'Choose another Material'
                        : 'Cancel',
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
