import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';

import '../../task_management/data/task_api.dart';
import '../../task_management/presentation/task_screens.dart';
import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../data/material_request_api.dart';
import '../data/material_request_models.dart';
import 'material_request_approval_panels.dart';

String materialRequestsRoute(String projectId) =>
    '/projects/$projectId/material-requests';
String materialRequestRoute(String requestId) =>
    '/material-requests/$requestId';

Widget materialRequestStatus(String status) =>
    Chip(label: Text(materialRequestStatusLabel(status)));

// Includes the year (any past or future date is valid) and formats the calendar
// date from its components, so no time-zone conversion can shift the day.
String _displayDate(BuildContext context, String? value) => value == null
    ? 'Not set'
    : MaterialLocalizations.of(context)
          .formatShortDate(parseRequiredDate(value));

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
  String? _requiredDate, _taskId;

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
    unawaited(_read.refresh());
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

  @override
  void dispose() {
    _read.dispose();
    _write.dispose();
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
    final result = await _write.run(
      (cancel) => widget.api.create(
        widget.projectId,
        _requiredDate,
        cancel,
        taskId: _taskId,
      ),
    );
    if (!mounted) return;
    if (result != null) {
      setState(() => _creating = false);
      await Navigator.of(
        context,
      ).pushNamed(materialRequestRoute(result.request.id), arguments: result);
      if (mounted) _query(page: _page);
    } else if (_write.error?.denied ?? false) {
      setState(() => _creating = false);
      _read.fail(_write.error!);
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
        animation: Listenable.merge([_read, _write]),
        builder: (context, _) => ListView(
          padding: const EdgeInsets.all(20),
          children: [
            Text(
              engineer
                  ? 'Draft, edit and submit your Material Requests for this Project.'
                  : 'Material Requests raised for this Project. Your access is read-only.',
            ),
            const SizedBox(height: 12),
            if (engineer && !_creating && !(_read.error?.denied ?? false))
              FilledButton(
                onPressed: () => setState(() {
                  _write.clear();
                  _creating = true;
                }),
                child: const Text('New Material Request'),
              ),
            if (_creating) ...[
              Text(
                'New Material Request',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const Text(
                'The request starts as a draft. Add items before submitting it.',
              ),
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Required date (optional)'),
                subtitle: Text(_displayDate(context, _requiredDate)),
                trailing: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    if (_requiredDate != null)
                      IconButton(
                        tooltip: 'Clear required date',
                        onPressed: () => setState(() => _requiredDate = null),
                        icon: const Icon(Icons.clear),
                      ),
                    IconButton(
                      tooltip: 'Choose required date',
                      onPressed: _write.pending ? null : _pickDate,
                      icon: const Icon(Icons.event),
                    ),
                  ],
                ),
              ),
              OutlinedButton(
                onPressed: _write.pending ? null : _pickTask,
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
                    onPressed: _write.pending ? null : _create,
                    child: Text(_write.pending ? 'Creating…' : 'Create draft'),
                  ),
                  OutlinedButton(
                    onPressed: _write.pending
                        ? null
                        : () => setState(() => _creating = false),
                    child: const Text('Cancel'),
                  ),
                ],
              ),
            ],
            const SizedBox(height: 12),
            if (pendingQueue)
              Semantics(
                header: true,
                child: Text(
                  'Pending approval queue',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
              ),
            DropdownButtonFormField<String>(
              initialValue: _status,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Status'),
              items: [
                const DropdownMenuItem(value: '', child: Text('All statuses')),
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
                onPressed: _read.refresh,
                child: const Text('Refresh pending requests'),
              ),
            if (_read.loading)
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: _read.refresh,
                child: const Text('Reload latest data'),
              ),
            ],
            if (_read.data case final page?) ...[
              ProjectNotice(
                '${page.totalItems} ${page.totalItems == 1 ? 'Material Request' : 'Material Requests'}',
              ),
              if (page.data.isEmpty)
                Text(
                  pendingQueue
                      ? 'No requests pending approval.'
                      : _status.isNotEmpty
                      ? 'No Material Requests found. Try another status filter.'
                      : 'No Material Requests found.',
                ),
              for (final row in page.data)
                Card(
                  child: ListTile(
                    title: Text('Request by ${row.requestedByName}'),
                    subtitle: Text(
                      '${materialRequestStatusLabel(row.status)} · ${row.itemCount} ${row.itemCount == 1 ? 'item' : 'items'} · Required ${_displayDate(context, row.requiredDate)}',
                    ),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () async {
                      await Navigator.of(context)
                          .pushNamed(materialRequestRoute(row.id));
                      if (mounted) _query(page: _page);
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
                      child: const Text('Previous'),
                    ),
                    Text('Page ${page.number} of ${page.totalPages}'),
                    OutlinedButton(
                      onPressed: page.number < page.totalPages
                          ? () => _query(page: page.number + 1)
                          : null,
                      child: const Text('Next'),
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

  @override
  void initState() {
    super.initState();
    _read.addListener(_changed);
    if (widget.initial == null) unawaited(_read.refresh());
  }

  void _changed() {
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
    if (current == null) return;
    setState(() => _message = null);
    final result = await _write.run((cancel) => action(current.etag, cancel));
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
        _message = 'The latest version is being loaded. Your unsaved input is kept; review it before trying again.';
        unawaited(_refreshKeepingDraft());
      }
    });
  }

  Future<void> _refreshKeepingDraft() async {
    try {
      _refresh?.cancel();
      final request = _refresh = RequestCancellation();
      final latest = await widget.api.detail(widget.requestId, request);
      if (request.isCancelled) return;
      if (mounted) _read.replace(latest);
    } on ProjectFailure catch (failure) {
      if (mounted) _read.fail(failure);
    } catch (_) {
      /* Cancelled with the identity scope. */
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
      message: 'Remove ${item.materialName} from this request?',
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
      animation: Listenable.merge([_read, _write, ?_catalog]),
      builder: (context, _) {
        final current = _read.data?.request;
        final session = widget.auth.current;
        final editable =
            current != null &&
            session != null &&
            canEditMaterialRequest(session, current);
        final manager = session != null && canReviewMaterialRequests(session);
        final originator =
            current != null &&
            session != null &&
            current.requestedByUserId == session.id.toLowerCase();
        final showHistory =
            current != null &&
            current.status != 'DRAFT' &&
            (manager ||
                (originator && session.roles.contains('SITE_ENGINEER')));
        return ListView(
          padding: const EdgeInsets.all(20),
          children: [
            if (_read.loading) const Center(child: CircularProgressIndicator()),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: _read.refresh,
                child: const Text('Reload latest data'),
              ),
            ],
            if (_message != null && _mode == _Mode.view)
              ProjectNotice(_message!),
            if (current != null) ...[
              Align(
                alignment: Alignment.centerLeft,
                child: materialRequestStatus(current.status),
              ),
              Text(
                'Requested by ${current.requestedByName} · Created ${projectDate(context, current.createdAt)}',
              ),
              if (_mode == _Mode.view && _write.error != null)
                ProjectNotice(_write.error!.message, error: true),
              if (!editable)
                ProjectNotice(
                  editableMaterialRequestStatuses.contains(current.status)
                      ? 'You have read-only access to this request.'
                      : 'This request is ${materialRequestStatusLabel(current.status).toLowerCase()} and its content is read-only.',
                ),
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Required date'),
                subtitle: Text(_displayDate(context, current.requiredDate)),
                trailing: editable
                    ? Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          if (current.requiredDate != null)
                            IconButton(
                              tooltip: 'Clear required date',
                              onPressed: _write.pending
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
                              icon: const Icon(Icons.clear),
                            ),
                          IconButton(
                            tooltip: 'Change required date',
                            onPressed: _write.pending
                                ? null
                                : () => _changeDate(current),
                            icon: const Icon(Icons.event),
                          ),
                        ],
                      )
                    : null,
              ),
              const Divider(),
              Text('Items', style: Theme.of(context).textTheme.titleLarge),
              if (current.items.isEmpty) const Text('No items yet.'),
              for (final item in current.items)
                if (_mode == _Mode.editing && _item?.id == item.id)
                  _itemForm(context, item.materialName, item.unit)
                else
                  Card(
                    child: ListTile(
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
                                  tooltip: 'Edit ${item.materialName}',
                                  onPressed: _write.pending
                                      ? null
                                      : () => _startItem(
                                          _Mode.editing,
                                          item: item,
                                        ),
                                  icon: const Icon(Icons.edit_outlined),
                                ),
                                IconButton(
                                  tooltip: 'Remove ${item.materialName}',
                                  onPressed: _write.pending
                                      ? null
                                      : () => _remove(item),
                                  icon: const Icon(Icons.delete_outline),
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
                    onPressed: _write.pending
                        ? null
                        : () {
                            _startItem(_Mode.picking);
                            _searchCatalog();
                          },
                    child: const Text('Add item'),
                  ),
                if (_mode == _Mode.picking) _picker(context, current),
                if (_mode == _Mode.adding)
                  _itemForm(context, _material!.name, _material!.unit),
                const SizedBox(height: 12),
                if (current.items.isEmpty)
                  const Text('Add at least one item before submitting.'),
                FilledButton(
                  onPressed: _write.pending || current.items.isEmpty
                      ? null
                      : () => _submit(current),
                  child: const Text('Submit for approval'),
                ),
              ],
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Linked Task'),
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
                        tooltip: 'Change linked Task',
                        icon: const Icon(Icons.edit_outlined),
                        onPressed: _write.pending
                            ? null
                            : () => _changeTask(current),
                      )
                    : null,
              ),
              if (manager &&
                  !originator &&
                  current.status == 'PENDING_APPROVAL')
                MaterialRequestDecisionPanel(
                  api: widget.api,
                  requestId: widget.requestId,
                  initial: _read.data,
                  onDecisionSaved: _read.replace,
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
        Text('Add a Material', style: Theme.of(context).textTheme.titleMedium),
        TextField(
          controller: _search,
          maxLength: 200,
          decoration: InputDecoration(
            labelText: 'Search Materials',
            suffixIcon: IconButton(
              tooltip: 'Search',
              onPressed: _searchCatalog,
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
          if (rows.isEmpty) const Text('No Materials match this search.'),
          for (final material in rows)
            ListTile(
              title: Text(material.name),
              subtitle: Text('${material.category} · ${material.unit}'),
              trailing: requested.contains(material.id)
                  ? const Text('Already requested')
                  : TextButton(
                      onPressed: () =>
                          _startItem(_Mode.adding, material: material),
                      child: Text(
                        'Choose',
                        semanticsLabel: 'Choose ${material.name}',
                      ),
                    ),
            ),
        ],
        OutlinedButton(
          onPressed: () => setState(() => _mode = _Mode.view),
          child: const Text('Cancel'),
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
              keyboardType: const TextInputType.numberWithOptions(
                decimal: true,
              ),
              decoration: InputDecoration(
                labelText: 'Quantity in $unit',
                helperText: 'Greater than 0; up to 3 decimal places.',
                errorText: _validate || serverQuantity
                    ? quantityError(_quantity.text) ??
                          (serverQuantity ? quantityError('0') : null)
                    : null,
              ),
              onChanged: (_) => setState(() {}),
            ),
            TextField(
              controller: _specification,
              minLines: 1,
              maxLines: 4,
              decoration: InputDecoration(
                labelText: 'Specification (optional)',
                helperText: 'Up to $specificationLimit characters.',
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
                  onPressed: _write.pending ? null : _saveItem,
                  child: Text(
                    _write.pending
                        ? 'Saving…'
                        : _mode == _Mode.adding
                        ? 'Add item'
                        : 'Save item',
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
