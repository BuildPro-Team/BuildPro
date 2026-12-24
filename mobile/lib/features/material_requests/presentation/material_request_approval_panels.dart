import 'package:flutter/material.dart';

import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../data/material_request_api.dart';
import '../data/material_request_models.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';

bool _inaccessible(ProjectFailure? error) =>
    error?.status == 401 || (error?.denied ?? false);

/// The pane owns cancellation and discards its draft when unmounted.
class MaterialRequestDecisionPanel extends StatefulWidget {
  const MaterialRequestDecisionPanel({
    super.key,
    required this.api,
    required this.requestId,
    this.initial,
    this.onDecisionSaved,
    this.projectActive = true,
    this.checkProject,
    this.refreshProject,
  });

  final MaterialRequestApprovalApi api;
  final String requestId;
  final VersionedMaterialRequest? initial;
  final ValueChanged<VersionedMaterialRequest>? onDecisionSaved;
  final bool projectActive;
  final Future<bool> Function(RequestCancellation)? checkProject;
  final VoidCallback? refreshProject;

  @override
  State<MaterialRequestDecisionPanel> createState() => _DecisionPanelState();
}

class _DecisionPanelState extends State<MaterialRequestDecisionPanel> {
  final _reason = TextEditingController();
  final _focus = FocusNode();
  final _write = ProjectWrite();
  late final _read = ProjectRead(
    (cancel) => widget.api.detail(widget.requestId, cancel),
    initial: widget.initial,
  );
  late final _changes = Listenable.merge([_read, _write]);
  var _action = MaterialRequestDecisionAction.approve;
  String? _validation;
  String? _failedRevision;
  var _reviewLatest = false;
  bool get _disabled => _write.pending || !widget.projectActive;

  @override
  void initState() {
    super.initState();
    _read.addListener(_discardInaccessibleDraft);
    if (widget.initial == null) _read.refresh();
  }

  void _discardInaccessibleDraft() {
    if (_inaccessible(_read.error)) _reason.clear();
  }

  Future<void> _decide(VersionedMaterialRequest current) async {
    if (_disabled ||
        _read.data != current ||
        current.etag == _failedRevision ||
        current.request.status != 'PENDING_APPROVAL') {
      return;
    }
    final validation = _action.commentError(_reason.text);
    setState(() => _validation = validation);
    if (validation != null) {
      _focus.requestFocus();
      return;
    }
    final action = _action;
    final comment = normalizeSpecification(_reason.text);
    final result = await _write.run<VersionedMaterialRequest?>((cancel) async {
      final check = widget.checkProject;
      if (check != null && !await check(cancel)) return null;
      return widget.api.decide(
        widget.requestId,
        action,
        comment,
        current.etag,
        cancel,
      );
    });
    if (!mounted) return;
    final error = _write.error;
    if (result != null) {
      _reason.clear();
      _reviewLatest = false;
      _failedRevision = null;
      _read.replace(result);
      widget.onDecisionSaved?.call(result);
    } else if (_inaccessible(error)) {
      _read.fail(error!);
      _write.clear();
    } else if (error?.status == 422) {
      setState(() => _validation = 'Enter a valid decision comment.');
      _focus.requestFocus();
    } else if (error != null && error.code != 'AUTH_CSRF_INVALID') {
      if (error.code == 'MATERIAL_REQUEST_INVALID_TRANSITION') {
        widget.refreshProject?.call();
      }
      _failedRevision = error.status == 412 || error.status == 409
          ? current.etag
          : null;
      _reviewLatest = true;
      await _read.refresh();
    }
  }

  @override
  void dispose() {
    _read.dispose();
    _write.dispose();
    _focus.dispose();
    _reason.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _changes,
    builder: (context, _) {
      final current = _read.data;
      final readError = _read.error;
      final writeError = _write.error;
      final pending = current?.request.status == 'PENDING_APPROVAL';
      final sameRevision =
          _failedRevision != null && current?.etag == _failedRevision;
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const BpSectionHeader(
            'Manager decision',
            subtitle: 'Approve, reject or request modification. Reasons are required for rejection and modification.',
          ),
          if (_read.loading) const ProjectNotice('Loading request details…'),
          if (readError != null) ...[
            ProjectNotice(readError.message, error: true),
            if (!_inaccessible(readError))
              OutlinedButton(
                onPressed: _read.refresh,
                child: Text(context.tr('Reload latest data')),
              ),
          ],
          if (current != null) ...[
            ProjectNotice(
              'Current status ${materialRequestStatusLabel(current.request.status)}',
            ),
            if (pending && (widget.initial == null || _reviewLatest))
              for (final item in current.request.items)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  leading: const Icon(Icons.inventory_2_outlined),
                  title: Text(item.materialName),
                  subtitle: Text(
                    [
                      '${item.requestedQuantity} ${item.unit}',
                      if (item.specification != null) item.specification!,
                    ].join('\n'),
                  ),
                ),
          ],
          if (_reviewLatest && pending)
            ProjectNotice(
              sameRevision
                  ? 'A newer revision is unavailable. Reload before submitting again.'
                  : 'Review the current request and submit again when ready.',
            ),
          if (sameRevision)
            OutlinedButton(
              onPressed: _read.refresh,
              child: Text(context.tr('Reload latest data')),
            ),
          if (current != null && pending) ...[
            DropdownButtonFormField<MaterialRequestDecisionAction>(
              initialValue: _action,
              isExpanded: true,
              decoration: InputDecoration(labelText: context.tr('Decision')),
              items: [
                for (final action in MaterialRequestDecisionAction.values)
                  DropdownMenuItem(value: action, child: Text(action.label)),
              ],
              onChanged: _disabled
                  ? null
                  : (action) {
                      if (action == null) return;
                      setState(() {
                        _action = action;
                        _validation = null;
                      });
                      _write.clear();
                    },
            ),
            TextField(
              controller: _reason,
              focusNode: _focus,
              enabled: !_disabled,
              maxLines: 3,
              decoration: InputDecoration(
                labelText: _action == MaterialRequestDecisionAction.approve
                    ? 'Comment (optional)'
                    : 'Reason (required)',
                helperText: context.tr('Use up to 2,000 characters.'),
                errorText: _validation,
              ),
              onChanged: (_) {
                if (_validation != null) setState(() => _validation = null);
              },
            ),
            if (_write.pending) const ProjectNotice('Submitting…'),
            if (writeError != null &&
                !writeError.conflict &&
                writeError.status != 422 &&
                !_inaccessible(writeError))
              ProjectNotice(writeError.message, error: true),
            FilledButton(
              onPressed: _disabled || sameRevision
                  ? null
                  : () => _decide(current),
              child: Text(
                _reviewLatest ? 'Submit decision again' : 'Submit decision',
              ),
            ),
          ],
        ],
      );
    },
  );
}

/// The authenticated detail owner mounts this only for the reviewed history
/// scope. The reader drops older pages immediately on navigation or failure.
class MaterialRequestHistoryPanel extends StatefulWidget {
  const MaterialRequestHistoryPanel({
    super.key,
    required this.api,
    required this.requestId,
  });
  final MaterialRequestApprovalApi api;
  final String requestId;

  @override
  State<MaterialRequestHistoryPanel> createState() => _HistoryPanelState();
}

class _HistoryPanelState extends State<MaterialRequestHistoryPanel> {
  int _page = 1;
  late final _read = ProjectRead(
    (cancel) => widget.api.history(widget.requestId, cancel, page: _page),
  );

  @override
  void initState() {
    super.initState();
    _read.refresh();
  }

  @override
  void dispose() {
    _read.dispose();
    super.dispose();
  }

  void _show(int page) {
    _page = page;
    _read.refresh();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _read,
    builder: (context, _) {
      final error = _read.error;
      final result = _read.data;
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(
              context.tr('Decision history'),
              style: Theme.of(context).textTheme.titleLarge,
            ),
          ),
          if (_read.loading) const ProjectNotice('Loading decision history…'),
          if (error != null) ...[
            ProjectNotice(error.message, error: true),
            if (!_inaccessible(error))
              OutlinedButton(
                onPressed: _read.refresh,
                child: Text(context.tr('Reload latest data')),
              ),
          ],
          if (result != null) ...[
            TextButton(
              onPressed: _read.refresh,
              child: Text(context.tr('Refresh decision history')),
            ),
            if (result.data.isEmpty)
              const ProjectNotice('No decisions on this page.'),
            for (final row in result.data)
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(materialRequestStatusLabel(row.decision)),
                subtitle: Text(
                  [
                    '${projectDate(context, row.decidedAt)} ${TimeOfDay.fromDateTime(row.decidedAt.toLocal()).format(context)}',
                    'Decided by ${row.decidedByUserId}',
                    if (row.comments != null) row.comments!,
                  ].join('\n'),
                ),
              ),
            if (result.totalPages > 1 || result.number > 1)
              Wrap(
                spacing: 12,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  OutlinedButton(
                    onPressed: result.number > 1
                        ? () => _show(result.number - 1)
                        : null,
                    child: Text(context.tr('Previous')),
                  ),
                  Text(
                    context.tr('Page {number} of {totalPages}', {
                      'number': result.number,
                      'totalPages': result.totalPages < result.number
                          ? result.number
                          : result.totalPages,
                    }),
                  ),
                  OutlinedButton(
                    onPressed: result.number < result.totalPages
                        ? () => _show(result.number + 1)
                        : null,
                    child: Text(context.tr('Next')),
                  ),
                ],
              ),
          ],
        ],
      );
    },
  );
}
