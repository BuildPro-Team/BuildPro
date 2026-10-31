import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../data/project_api.dart';
import '../data/project_models.dart';
import 'project_controls.dart';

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
          if (canManageProjects(widget.auth.current!) && !_denied)
            Padding(
              padding: const EdgeInsets.only(bottom: 20),
              child: FilledButton(
                onPressed: () => _open('/projects/new'),
                child: const Text('New Project'),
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
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    projectStatus(project.status),
                    const SizedBox(height: 8),
                    Text(
                      project.name,
                      style: Theme.of(context).textTheme.titleLarge,
                    ),
                    const SizedBox(height: 8),
                    Text('Created ${projectDate(context, project.createdAt)}'),
                    TextButton(
                      onPressed: () => _open('/projects/${project.id}'),
                      child: const Text('Open Project'),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ],
      ),
    ),
  );
}
