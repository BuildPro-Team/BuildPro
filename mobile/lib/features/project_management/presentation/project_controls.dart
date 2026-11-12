import 'dart:async';

import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../application/project_controller.dart';
import '../data/project_models.dart';

class ProjectFrame extends StatelessWidget {
  const ProjectFrame({
    super.key,
    required this.auth,
    required this.title,
    required this.child,
  });
  final AuthController auth;
  final String title;
  final Widget child;
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(title, overflow: TextOverflow.ellipsis),
      actions: [
        IconButton(
          tooltip: 'Account',
          onPressed: () =>
              Navigator.of(context)
                  .pushNamedAndRemoveUntil('/', (route) => false),
          icon: const Icon(Icons.account_circle_outlined),
        ),
        TextButton(
          onPressed: auth.pending ? null : auth.logout,
          child: const Text('Sign out', style: TextStyle(color: Colors.white)),
        ),
      ],
    ),
    body: SafeArea(child: child),
  );
}

class ProjectNotice extends StatelessWidget {
  const ProjectNotice(this.message, {super.key, this.error = false});
  final String message;
  final bool error;
  @override
  Widget build(BuildContext context) => Semantics(
    liveRegion: true,
    child: Padding(
      padding: const EdgeInsets.symmetric(vertical: 12),
      child: Text(
        message,
        style: TextStyle(
          color: error ? Theme.of(context).colorScheme.error : null,
        ),
      ),
    ),
  );
}

String projectDate(BuildContext context, DateTime date) =>
    MaterialLocalizations.of(context).formatMediumDate(date.toLocal());
Widget projectStatus(String status) =>
    Chip(label: Text(status == 'ACTIVE' ? 'Active' : 'Completed'));

Future<bool> confirmProjectAction(
  BuildContext context, {
  required String title,
  required String message,
  required String confirm,
}) async =>
    await showDialog<bool>(
      context: context,
      // Private modals share the authenticated workspace lifetime.
      useRootNavigator: false,
      builder: (context) => AlertDialog(
        title: Text(title),
        content: SingleChildScrollView(child: Text(message)),
        actions: [
          TextButton(
            autofocus: true,
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: Text(confirm),
          ),
        ],
      ),
    ) ??
    false;

class ProjectNameForm extends StatefulWidget {
  const ProjectNameForm({
    super.key,
    required this.controller,
    required this.write,
    required this.submitLabel,
    required this.onSubmit,
    required this.onCancel,
  });
  final TextEditingController controller;
  final ProjectWrite write;
  final String submitLabel;
  final Future<void> Function(String) onSubmit;
  final VoidCallback onCancel;
  @override
  State<ProjectNameForm> createState() => _ProjectNameFormState();
}

class _ProjectNameFormState extends State<ProjectNameForm> {
  final _form = GlobalKey<FormState>();
  void _submit() {
    if (widget.write.pending || !(_form.currentState?.validate() ?? false)) {
      return;
    }
    FocusScope.of(context).unfocus();
    unawaited(widget.onSubmit(trimProjectText(widget.controller.text)));
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: widget.write,
    builder: (context, _) => Form(
      key: _form,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextFormField(
            controller: widget.controller,
            autofocus: true,
            enabled: !widget.write.pending,
            decoration: InputDecoration(
              labelText: 'Project name',
              helperMaxLines: 4,
              errorMaxLines: 4,
              helperText: '1–200 Unicode characters',
              border: const OutlineInputBorder(),
              errorText: widget.write.error?.status == 422
                  ? 'Enter a valid Project name of 1–200 characters.'
                  : null,
            ),
            validator: projectNameError,
            textInputAction: TextInputAction.done,
            onFieldSubmitted: (_) => _submit(),
          ),
          if (widget.write.error case final error?)
            ProjectNotice(error.message, error: true),
          const SizedBox(height: 16),
          Wrap(
            spacing: 12,
            runSpacing: 8,
            children: [
              FilledButton(
                onPressed: widget.write.pending ? null : _submit,
                child: Text(
                  widget.write.pending ? 'Saving…' : widget.submitLabel,
                ),
              ),
              OutlinedButton(
                onPressed: widget.write.pending ? null : widget.onCancel,
                child: const Text('Cancel'),
              ),
            ],
          ),
        ],
      ),
    ),
  );
}

/// Query/filter changes cancel the old page; only its current result is rendered.
class ProjectPagedView<T> extends StatefulWidget {
  const ProjectPagedView({
    super.key,
    required this.title,
    required this.load,
    required this.itemBuilder,
    this.projects = false,
    this.onDenied,
    this.onReady,
    this.empty = 'No results found.',
  });
  final String title, empty;
  final bool projects;
  final Future<ProjectPage<T>> Function(ProjectQuery, RequestCancellation) load;
  final Widget Function(T) itemBuilder;
  final void Function(ProjectFailure)? onDenied;
  final VoidCallback? onReady;
  @override
  State<ProjectPagedView<T>> createState() => _ProjectPagedViewState<T>();
}

class _ProjectPagedViewState<T> extends State<ProjectPagedView<T>> {
  ProjectQuery _query = const ProjectQuery();
  final _search = TextEditingController();
  final _form = GlobalKey<FormState>();
  late final _read = ProjectRead<ProjectPage<T>>(
    (cancel) => widget.load(_query, cancel),
  );
  @override
  void initState() {
    super.initState();
    _read.addListener(_changed);
    unawaited(_read.refresh());
  }

  void _changed() {
    if (_read.data != null) widget.onReady?.call();
    if (_read.error?.denied ?? false) widget.onDenied?.call(_read.error!);
  }

  void _update(ProjectQuery query) {
    setState(() => _query = query);
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.removeListener(_changed);
    _read.dispose();
    _search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: _read,
    builder: (context, _) => Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(widget.title, style: Theme.of(context).textTheme.titleLarge),
        const SizedBox(height: 16),
        Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextFormField(
                controller: _search,
                decoration: InputDecoration(
                  labelText: 'Search ${widget.title.toLowerCase()}',
                  border: const OutlineInputBorder(),
                ),
                validator: projectSearchError,
                textInputAction: TextInputAction.search,
                onFieldSubmitted: (_) {
                  if (_form.currentState!.validate()) {
                    _update(
                      _query.copy(
                        search: trimProjectText(_search.text),
                        page: 1,
                      ),
                    );
                  }
                },
              ),
              const SizedBox(height: 8),
              Wrap(
                spacing: 12,
                runSpacing: 8,
                children: [
                  OutlinedButton(
                    onPressed: () {
                      if (_form.currentState!.validate()) {
                        _update(
                          _query.copy(
                            search: trimProjectText(_search.text),
                            page: 1,
                          ),
                        );
                      }
                    },
                    child: const Text('Search'),
                  ),
                  OutlinedButton(
                    onPressed: _read.refresh,
                    child: Text('Refresh ${widget.title.toLowerCase()}'),
                  ),
                ],
              ),
              const SizedBox(height: 12),
              Wrap(
                spacing: 16,
                runSpacing: 12,
                children: [
                  if (widget.projects)
                    SizedBox(
                      width: 160,
                      child: DropdownButtonFormField<String>(
                        isExpanded: true,
                        initialValue: _query.status,
                        decoration: const InputDecoration(labelText: 'Status'),
                        items: const [
                          DropdownMenuItem(
                            value: '',
                            child: Text('All statuses'),
                          ),
                          DropdownMenuItem(
                            value: 'ACTIVE',
                            child: Text('Active'),
                          ),
                          DropdownMenuItem(
                            value: 'COMPLETED',
                            child: Text('Completed'),
                          ),
                        ],
                        onChanged: (value) =>
                            _update(_query.copy(status: value, page: 1)),
                      ),
                    ),
                  SizedBox(
                    width: 140,
                    child: DropdownButtonFormField<String>(
                      isExpanded: true,
                      initialValue: _query.direction,
                      decoration: const InputDecoration(
                        labelText: 'Name order',
                      ),
                      items: const [
                        DropdownMenuItem(value: 'asc', child: Text('A to Z')),
                        DropdownMenuItem(value: 'desc', child: Text('Z to A')),
                      ],
                      onChanged: (value) =>
                          _update(_query.copy(direction: value, page: 1)),
                    ),
                  ),
                  SizedBox(
                    width: 110,
                    child: DropdownButtonFormField<int>(
                      isExpanded: true,
                      initialValue: _query.pageSize,
                      decoration: const InputDecoration(labelText: 'Per page'),
                      items: [10, 25, 50]
                          .map(
                            (size) => DropdownMenuItem(
                              value: size,
                              child: Text('$size'),
                            ),
                          )
                          .toList(),
                      onChanged: (value) =>
                          _update(_query.copy(pageSize: value, page: 1)),
                    ),
                  ),
                ],
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        if (_read.loading)
          Semantics(
            label: 'Loading Projects',
            child: const Center(child: CircularProgressIndicator()),
          ),
        if (_read.error case final error?) ...[
          ProjectNotice(error.message, error: true),
          OutlinedButton(
            onPressed: _read.refresh,
            child: const Text('Reload latest data'),
          ),
        ],
        if (_read.data case final page?) ...[
          Semantics(
            liveRegion: true,
            child: Text('${page.totalItems} results'),
          ),
          if (page.data.isEmpty)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 24),
              child: Text(widget.empty),
            ),
          ...page.data.map(widget.itemBuilder),
          if (page.totalPages > 1 || page.number > 1)
            Wrap(
              spacing: 12,
              runSpacing: 8,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                OutlinedButton(
                  onPressed: page.number > 1
                      ? () => _update(_query.copy(page: page.number - 1))
                      : null,
                  child: const Text('Previous'),
                ),
                Text(
                  'Page ${page.number} of ${page.totalPages < page.number ? page.number : page.totalPages}',
                ),
                OutlinedButton(
                  onPressed: page.number < page.totalPages
                      ? () => _update(_query.copy(page: page.number + 1))
                      : null,
                  child: const Text('Next'),
                ),
              ],
            ),
        ],
      ],
    ),
  );
}
