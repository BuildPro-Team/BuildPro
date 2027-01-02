import '../../images/record_image.dart';

import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../rfqs/data/rfq_api.dart';

import '../../authentication/application/auth_controller.dart';
import '../application/project_controller.dart';
import '../data/project_api.dart';
import '../data/project_models.dart';
import 'project_controls.dart';
import 'project_members.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';

class ProjectDetailScreen extends StatefulWidget {
  const ProjectDetailScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.projectId,
    this.initial,
  });
  final AuthController auth;
  final ProjectApi api;
  final String projectId;
  final VersionedProject? initial;
  @override
  State<ProjectDetailScreen> createState() => _ProjectDetailScreenState();
}

class _ProjectDetailScreenState extends State<ProjectDetailScreen> {
  late final _read = ProjectRead<VersionedProject>(
    (cancel) => widget.api.detail(widget.projectId, cancel),
    initial: widget.initial,
  );
  final _write = ProjectWrite();
  final _name = TextEditingController();
  bool _editing = false;
  String? _message;
  @override
  void initState() {
    super.initState();
    _read.addListener(_changed);
    if (widget.initial == null) unawaited(_read.refresh());
  }

  void _changed() {
    if (_read.error?.denied ?? false) {
      _editing = false;
      _name.clear();
      _message = null;
    }
  }

  @override
  void dispose() {
    _read.removeListener(_changed);
    _read.dispose();
    _write.dispose();
    _name.dispose();
    super.dispose();
  }

  void _reconcile() {
    final failure = _write.error;
    if (failure == null) return;
    if (failure.denied) {
      _read.fail(failure);
    } else if (failure.conflict) {
      _message = _editing
          ? 'Latest details are being loaded. Your unsaved name is kept; review it before submitting again.'
          : 'Latest details are being loaded. Review them before confirming again.';
      unawaited(_read.refresh());
    }
  }

  Future<void> _rename(String name) async {
    final result = await _write.run(
      (cancel) =>
          widget.api.rename(widget.projectId, name, _read.data!.etag, cancel),
    );
    if (!mounted) return;
    setState(() {
      if (result != null) {
        _read.replace(result);
        _editing = false;
        _message = 'Project name saved.';
      } else {
        _reconcile();
      }
    });
  }

  Future<void> _complete() async {
    final current = _read.data;
    if (current == null || _write.pending) return;
    _write.clear();
    final yes = await confirmProjectAction(
      context,
      title: 'Complete Project?',
      message:
          'Complete ${current.project.name}? Business details become read-only. This cannot be reversed. Membership administration remains available.',
      confirm: 'Confirm completion',
    );
    if (!mounted || !yes || _write.pending) return;
    final result = await _write.run(
      (cancel) => widget.api.complete(widget.projectId, current.etag, cancel),
    );
    if (!mounted) return;
    setState(() {
      if (result != null) {
        _read.replace(result);
        _editing = false;
        _message = 'Project completed.';
      } else {
        _reconcile();
      }
    });
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Project details',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write]),
      builder: (context, _) => SingleChildScrollView(
        padding: const EdgeInsets.all(20),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            TextButton(
              onPressed: () {
                final navigator = Navigator.of(context);
                if (navigator.canPop()) {
                  navigator.pop();
                } else {
                  navigator.pushReplacementNamed('/projects');
                }
              },
              child: Text(context.tr('Back to Projects')),
            ),
            if (_read.loading)
              const BpStateCard.loading('Loading Project details…'),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: _read.refresh,
                child: Text(context.tr('Reload latest data')),
              ),
            ],
            if (_read.data case final current?) ...[
              BpPageHeader(
                eyebrow: 'Project',
                title: current.project.name,
                translateTitle: false,
                subtitle:
                    'Created ${projectDate(context, current.project.createdAt)}',
                pills: [projectStatus(current.project.status)],
              ),
              RecordImage(
                kind: 'projects',
                id: widget.projectId,
                label: 'Project image',
                edit: !_editing && !_write.pending,
                onChanged: _read.refresh,
                width: double.infinity,
              ),
              BpSection(
                title: 'Project workspace',
                subtitle: 'Work areas available to your role in this Project.',
                children: [
                  BpQuickAction(
                    icon: Icons.checklist,
                    label: 'Tasks',
                    onTap: () =>
                        Navigator.of(context)
                            .pushNamed(AppRoutes.tasks(widget.projectId)),
                  ),
                  const SizedBox(height: BpSpace.sm),
                  BpQuickAction(
                    icon: Icons.inventory_2_outlined,
                    label: 'Material Requests',
                    onTap: () => Navigator.of(context).pushNamed(
                      '/projects/${widget.projectId}/material-requests',
                    ),
                  ),
                  if (canViewBuyerRfqs(widget.auth.current!)) ...[
                    const SizedBox(height: BpSpace.sm),
                    BpQuickAction(
                      icon: Icons.request_quote_outlined,
                      label: 'Requests for Quotation',
                      onTap: () =>
                          Navigator.of(context)
                              .pushNamed('/projects/${widget.projectId}/rfqs'),
                    ),
                  ],
                  const SizedBox(height: BpSpace.sm),
                  BpQuickAction(
                    icon: Icons.forum_outlined,
                    label: 'Start conversation',
                    onTap: () => Navigator.of(context).pushNamed(
                      AppRoutes.newConversation('PROJECT', widget.projectId),
                    ),
                  ),
                ],
              ),
              if (_message != null) ProjectNotice(_message!),
              if (!_editing && _write.error != null)
                ProjectNotice(_write.error!.message, error: true),
              if (_write.error != null)
                OutlinedButton(
                  onPressed: _read.refresh,
                  child: Text(context.tr('Reload latest details')),
                ),
              if (current.project.status == 'COMPLETED')
                const ProjectNotice(
                  'This Project is completed. Its business details are read-only.',
                ),
              if (canManageProjects(widget.auth.current!)) ...[
                if (current.project.status == 'ACTIVE') ...[
                  const BpSectionHeader(
                    'Project administration',
                    subtitle: 'Rename or complete this Project.',
                  ),
                  if (_editing)
                    ProjectNameForm(
                      controller: _name,
                      write: _write,
                      submitLabel: 'Save name',
                      onSubmit: _rename,
                      onCancel: () => setState(() {
                        _editing = false;
                        _write.clear();
                      }),
                    )
                  else
                    Wrap(
                      spacing: 12,
                      runSpacing: 8,
                      children: [
                        OutlinedButton(
                          onPressed: _write.pending
                              ? null
                              : () => setState(() {
                                  _write.clear();
                                  _name.text = current.project.name;
                                  _editing = true;
                                  _message = null;
                                }),
                          child: Text(context.tr('Rename Project')),
                        ),
                        FilledButton(
                          onPressed: _write.pending ? null : _complete,
                          child: Text(context.tr('Complete Project')),
                        ),
                      ],
                    ),
                ],
                ProjectMembers(
                  api: widget.api,
                  projectId: widget.projectId,
                  currentUserId: widget.auth.current!.id,
                  onDenied: _read.fail,
                ),
              ] else
                const ProjectNotice(
                  'You have read-only access to this Project.',
                ),
            ],
          ],
        ),
      ),
    ),
  );
}
