import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../application/project_controller.dart';
import '../data/project_api.dart';
import 'project_controls.dart';

class CreateProjectScreen extends StatefulWidget {
  const CreateProjectScreen({super.key, required this.auth, required this.api});
  final AuthController auth;
  final ProjectApi api;
  @override
  State<CreateProjectScreen> createState() => _CreateProjectScreenState();
}

class _CreateProjectScreenState extends State<CreateProjectScreen> {
  final _name = TextEditingController();
  final _write = ProjectWrite();
  bool _denied = false;
  @override
  void dispose() {
    _name.dispose();
    _write.dispose();
    super.dispose();
  }

  Future<void> _create(String name) async {
    final result = await _write.run(
      (cancel) => widget.api.create(name, cancel),
    );
    if (!mounted) return;
    if (result != null) {
      Navigator.of(context).pushReplacementNamed(
        '/projects/${result.project.id}',
        arguments: result,
      );
    } else if (_write.error?.denied ?? false) {
      setState(() => _denied = true);
      _name.clear();
    }
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Create Project',
    child: SingleChildScrollView(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (_denied)
            ProjectNotice(_write.error!.message, error: true)
          else ...[
            const Text(
              'BuildPro assigns your organization, creation date and creator membership.',
            ),
            const SizedBox(height: 24),
            ProjectNameForm(
              controller: _name,
              write: _write,
              submitLabel: 'Create Project',
              onSubmit: _create,
              onCancel: () => Navigator.pop(context),
            ),
          ],
        ],
      ),
    ),
  );
}
