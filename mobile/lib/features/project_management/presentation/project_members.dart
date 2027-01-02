import 'package:flutter/material.dart';

import '../application/project_controller.dart';
import '../data/project_api.dart';
import '../data/project_models.dart';
import 'project_controls.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';

class ProjectMembers extends StatefulWidget {
  const ProjectMembers({
    super.key,
    required this.api,
    required this.projectId,
    required this.currentUserId,
    required this.onDenied,
  });
  final ProjectApi api;
  final String projectId, currentUserId;
  final void Function(ProjectFailure) onDenied;
  @override
  State<ProjectMembers> createState() => _ProjectMembersState();
}

class _ProjectMembersState extends State<ProjectMembers> {
  final _write = ProjectWrite();
  int _version = 0;
  bool _adding = false;
  String? _message;
  @override
  void dispose() {
    _write.dispose();
    super.dispose();
  }

  void _changed(String? message) {
    setState(() {
      _version++;
      _message = message;
    });
  }

  void _failed() {
    final failure = _write.error;
    if (failure == null) return;
    if (failure.denied) {
      widget.onDenied(failure);
    } else if (failure.conflict) {
      _changed(
        'Latest membership is being loaded. Review it before another action.',
      );
    }
  }

  Future<void> _remove(ProjectMember member) async {
    if (_write.pending) return;
    _write.clear();
    final yes = await confirmProjectAction(
      context,
      title: 'Remove Project member?',
      message:
          'Remove ${member.fullName} from this Project?${member.userId == widget.currentUserId ? '\nYour organization-wide Manager authority is independent of this membership.' : ''}',
      confirm: 'Remove member',
    );
    if (!mounted || !yes || _write.pending) return;
    final result = await _write.run((cancel) async {
      await widget.api.remove(widget.projectId, member, cancel);
      return true;
    });
    if (!mounted) return;
    if (result == true) {
      _changed('Member removed.');
    } else {
      _failed();
    }
  }

  Future<void> _add(EligibleProjectUser user) async {
    final result = await _write.run(
      (cancel) => widget.api.add(widget.projectId, user.userId, cancel),
    );
    if (!mounted) return;
    if (result != null) {
      _changed('Member added.');
    } else {
      _failed();
    }
  }

  static String _initials(String name) => name
      .trim()
      .split(RegExp(r'\s+'))
      .where((part) => part.isNotEmpty)
      .take(2)
      .map((part) => part.characters.first.toUpperCase())
      .join();

  Widget _person(
    String name,
    List<String> roles,
    Widget action, {
    String? date,
  }) => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              CircleAvatar(
                radius: 20,
                backgroundColor: BpColors.brand,
                foregroundColor: BpColors.accent,
                child: ExcludeSemantics(child: Text(_initials(name))),
              ),
              const SizedBox(width: BpSpace.md),
              Expanded(
                child: Text(
                  name,
                  style: Theme.of(context).textTheme.titleMedium,
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: roles
                .map(
                  (role) =>
                      BpStatusPill(buyerRoleLabel(role), tone: BpTone.info),
                )
                .toList(),
          ),
          if (date != null) Text(context.tr('Joined {date}', {'date': date})),
          const SizedBox(height: 8),
          Align(alignment: Alignment.centerLeft, child: action),
        ],
      ),
    ),
  );
  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: _write,
    builder: (context, _) => Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const BpSectionHeader(
          'Project team',
          subtitle: 'People with access to this Project and their roles.',
        ),
        Text(
          context.tr(
            'Manage access, including after Project completion. A listed association alone does not prove active access.',
          ),
        ),
        if (_write.error case final error?)
          ProjectNotice(error.message, error: true),
        if (_message != null) ProjectNotice(_message!),
        const SizedBox(height: 12),
        OutlinedButton(
          onPressed: _write.pending
              ? null
              : () => setState(() => _adding = !_adding),
          child: Text(
            context.tr(_adding ? 'Close member picker' : 'Add members'),
          ),
        ),
        if (_adding) ...[
          const SizedBox(height: 24),
          ProjectPagedView<EligibleProjectUser>(
            key: ValueKey('eligible-$_version'),
            title: 'Eligible people',
            load: (query, cancel) =>
                widget.api.eligible(widget.projectId, query, cancel),
            onDenied: widget.onDenied,
            empty: 'No eligible people match this search.',
            itemBuilder: (user) => _person(
              user.fullName,
              user.roles,
              OutlinedButton(
                onPressed: _write.pending ? null : () => _add(user),
                child: Text(
                  context.tr('Add {fullName}', {'fullName': user.fullName}),
                ),
              ),
            ),
          ),
        ],
        const SizedBox(height: 24),
        ProjectPagedView<ProjectMember>(
          key: ValueKey('members-$_version'),
          title: 'Project members',
          load: (query, cancel) =>
              widget.api.members(widget.projectId, query, cancel),
          onDenied: widget.onDenied,
          empty: 'No members match this search.',
          itemBuilder: (member) => _person(
            '${member.fullName}${member.userId == widget.currentUserId ? ' ${context.tr('(you)')}' : ''}',
            member.buyerRoles,
            OutlinedButton(
              onPressed: _write.pending ? null : () => _remove(member),
              child: Text(
                context.tr('Remove {fullName}', {'fullName': member.fullName}),
              ),
            ),
            date: projectDate(context, member.joinedAt),
          ),
        ),
      ],
    ),
  );
}
