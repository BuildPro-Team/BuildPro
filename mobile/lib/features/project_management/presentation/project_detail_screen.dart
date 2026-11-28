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
              child: const Text('Back to Projects'),
            ),
            if (_read.loading) const Center(child: CircularProgressIndicator()),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: _read.refresh,
                child: const Text('Reload latest data'),
              ),
            ],
            if (_read.data case final current?) ...[
              projectStatus(current.project.status),
              const SizedBox(height: 8),
              Text(
                current.project.name,
                style: Theme.of(context).textTheme.headlineMedium,
              ),
              const SizedBox(height: 12),
              Text(
                'Created ${projectDate(context, current.project.createdAt)}',
              ),
              const SizedBox(height: 8),
              Align(
                alignment: Alignment.centerLeft,
                child: OutlinedButton.icon(
                  onPressed: () =>
                      Navigator.of(context)
                          .pushNamed(AppRoutes.tasks(widget.projectId)),
                  icon: const Icon(Icons.checklist),
                  label: const Text('Tasks'),
                ),
              ),
              Align(
                alignment: Alignment.centerLeft,
                child: OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).pushNamed(
                    '/projects/${widget.projectId}/material-requests',
                  ),
                  icon: const Icon(Icons.inventory_2_outlined),
                  label: const Text('Material Requests'),
                ),
              ),
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton(
                  onPressed: () => Navigator.of(context).pushNamed(
                    AppRoutes.newConversation('PROJECT', widget.projectId),
                  ),
                  child: const Text('Start conversation'),
                ),
              ),
              if (canViewBuyerRfqs(widget.auth.current!))
                Align(
                  alignment: Alignment.centerLeft,
                  child: OutlinedButton.icon(
                    onPressed: () =>
                        Navigator.of(context)
                            .pushNamed('/projects/${widget.projectId}/rfqs'),
                    icon: const Icon(Icons.request_quote_outlined),
                    label: const Text('Requests for Quotation'),
                  ),
                ),
              if (_message != null) ProjectNotice(_message!),
              if (!_editing && _write.error != null)
                ProjectNotice(_write.error!.message, error: true),
              if (_write.error != null)
                OutlinedButton(
                  onPressed: _read.refresh,
                  child: const Text('Reload latest details'),
                ),
              if (current.project.status == 'COMPLETED')
                const ProjectNotice(
                  'This Project is completed. Its business details are read-only.',
                ),
              if (canManageProjects(widget.auth.current!)) ...[
                if (current.project.status == 'ACTIVE') ...[
                  const SizedBox(height: 16),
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
                          child: const Text('Rename Project'),
                        ),
                        FilledButton(
                          onPressed: _write.pending ? null : _complete,
                          child: const Text('Complete Project'),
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
