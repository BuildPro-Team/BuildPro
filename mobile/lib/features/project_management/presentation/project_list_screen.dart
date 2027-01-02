import 'package:flutter/material.dart';

import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../authentication/application/auth_controller.dart';
import '../data/project_api.dart';
import '../data/project_models.dart';
import 'project_controls.dart';
import '../../../core/l10n/app_language.dart';

class ProjectListScreen extends StatefulWidget {
  const ProjectListScreen({super.key, required this.auth, required this.api});
  final AuthController auth;
  final ProjectApi api;
  @override
  State<ProjectListScreen> createState() => _ProjectListScreenState();
}

class _ProjectListScreenState extends State<ProjectListScreen> {
  int _version = 0;
  bool _denied = false;
  Future<void> _open(String path) async {
    await Navigator.of(context).pushNamed(path);
    if (mounted) setState(() => _version++);
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Projects',
    child: SingleChildScrollView(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const BpEyebrow('Construction portfolio'),
          const SizedBox(height: BpSpace.md),
          if (canManageProjects(widget.auth.current!) && !_denied)
            Padding(
              padding: const EdgeInsets.only(bottom: 20),
              child: FilledButton(
                onPressed: () => _open('/projects/new'),
                child: Text(context.tr('New Project')),
              ),
            ),
          ProjectPagedView<Project>(
            key: ValueKey(_version),
            title: 'Projects',
            projects: true,
            load: widget.api.list,
            empty: 'No Projects found. Projects appear when you have authorized access.',
            onReady: () {
              if (_denied) setState(() => _denied = false);
            },
            onDenied: (_) {
              if (!_denied) setState(() => _denied = true);
            },
            itemBuilder: (project) => Card(
              clipBehavior: Clip.antiAlias,
              child: DecoratedBox(
                decoration: const BoxDecoration(
                  border: BorderDirectional(
                    start: BorderSide(color: BpColors.accent, width: 6),
                  ),
                ),
                child: Padding(
                  padding: const EdgeInsets.all(BpSpace.lg),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      projectStatus(project.status),
                      const SizedBox(height: BpSpace.sm),
                      Text(
                        project.name,
                        style: Theme.of(context).textTheme.titleLarge,
                      ),
                      const SizedBox(height: BpSpace.xs),
                      Text(
                        context.tr('Created {projectDate}', {
                          'projectDate': projectDate(
                            context,
                            project.createdAt,
                          ),
                        }),
                        style: Theme.of(context).textTheme.bodySmall,
                      ),
                      const SizedBox(height: BpSpace.sm),
                      TextButton.icon(
                        onPressed: () => _open('/projects/${project.id}'),
                        icon: const Icon(Icons.arrow_forward),
                        label: Text(context.tr('Open Project')),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    ),
  );
}
