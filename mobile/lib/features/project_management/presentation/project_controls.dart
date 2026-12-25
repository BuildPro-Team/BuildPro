import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/l10n/app_language.dart';
import '../../../shared/widgets/bp_navigation.dart';
import '../../../shared/widgets/bp_theme_button.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../application/project_controller.dart';
import '../data/project_models.dart';

/// Shared authenticated page frame: architectural app bar, role-aware bottom navigation (when the app provides a
/// [BpNavigationScope]) and a width-limited, safe-area body so tablets do not stretch phone layouts.
class ProjectFrame extends StatelessWidget {
  const ProjectFrame({
    super.key,
    required this.auth,
    required this.title,
    required this.child,
    this.confirmLeave,
  });
  final AuthController auth;
  final String title;
  final Widget child;
  final Future<bool> Function()? confirmLeave;
  @override
  Widget build(BuildContext context) {
    final scope = BpNavigationScope.maybeOf(context);
    final path = ModalRoute.of(context)?.settings.name ?? '/';
    Future<void> navigate(String route) async {
      if (confirmLeave != null && !await confirmLeave!()) return;
      if (!context.mounted) return;
      Navigator.of(context).pushNamedAndRemoveUntil(route, (_) => false);
    }

    return Scaffold(
      appBar: AppBar(
        title: Text(context.tr(title), overflow: TextOverflow.ellipsis),
        actions: [
          const BpThemeButton(),
          IconButton(
            tooltip: context.tr('Account'),
            onPressed: () => navigate('/'),
            icon: const Icon(Icons.account_circle_outlined),
          ),
          ConstrainedBox(
            // Long translations at large text sizes must not push the app bar out of bounds.
            constraints: const BoxConstraints(maxWidth: 118),
            child: TextButton(
              onPressed: auth.pending ? null : auth.logout,
              child: Text(
                context.tr('Sign out'),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(color: Colors.white),
              ),
            ),
          ),
        ],
      ),
      // Tabs appear on top-level destinations only; detail screens use the back arrow and keep their full height,
      // and the account hub (which lists every destination) has none.
      bottomNavigationBar: scope == null || !scope.isTopLevel(path)
          ? null
          : BpBottomNavigation(scope: scope, path: path, onNavigate: navigate),
      body: SafeArea(
        child: Align(
          alignment: Alignment.topCenter,
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 840),
            child: SizedBox(width: double.infinity, child: child),
          ),
        ),
      ),
    );
  }
}

class ProjectNotice extends StatelessWidget {
  const ProjectNotice(this.message, {super.key, this.error = false});
  final String message;
  final bool error;
  @override
  Widget build(BuildContext context) => Semantics(
    liveRegion: true,
    child: Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: error
          ? Container(
              width: double.infinity,
              padding: const EdgeInsets.all(BpSpace.md),
              decoration: BoxDecoration(
                color: context.bpColors.errorContainer,
                borderRadius: BorderRadius.circular(BpRadius.md),
                border: Border.all(
                  color: context.bpColors.error.withValues(alpha: 0.3),
                ),
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  ExcludeSemantics(
                    child: Icon(
                      Icons.error_outline,
                      color: context.bpColors.error,
                      size: 20,
                    ),
                  ),
                  const SizedBox(width: BpSpace.sm),
                  Expanded(
                    child: Text(
                      context.tr(message),
                      style: TextStyle(
                        color: context.bpColors.error,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                ],
              ),
            )
          : Text(context.tr(message)),
    ),
  );
}

String projectDate(BuildContext context, DateTime date) =>
    MaterialLocalizations.of(context).formatMediumDate(date.toLocal());
Widget projectStatus(String status) => Builder(
  builder: (context) => BpStatusPill(
    context.tr(status == 'ACTIVE' ? 'Active' : 'Completed'),
    tone: status == 'ACTIVE' ? BpTone.success : BpTone.neutral,
  ),
);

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
        title: Text(context.tr(title)),
        content: SingleChildScrollView(child: Text(context.tr(message))),
        actions: [
          TextButton(
            autofocus: true,
            onPressed: () => Navigator.pop(context, false),
            child: Text(context.tr('Cancel')),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: Text(context.tr(confirm)),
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
              labelText: context.tr('Project name'),
              helperMaxLines: 4,
              errorMaxLines: 4,
              helperText: context.tr('1–200 Unicode characters'),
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
          BpFormActions(
            primary: FilledButton(
              onPressed: widget.write.pending ? null : _submit,
              child: Text(
                context.tr(
                  widget.write.pending ? 'Saving…' : widget.submitLabel,
                ),
              ),
            ),
            secondary: [
              OutlinedButton(
                onPressed: widget.write.pending ? null : widget.onCancel,
                child: Text(context.tr('Cancel')),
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
        Text(
          context.tr(widget.title),
          style: Theme.of(context).textTheme.titleLarge,
        ),
        const SizedBox(height: 16),
        Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextFormField(
                controller: _search,
                decoration: InputDecoration(
                  labelText: context.tr('Search {title}', {
                    'title': context.isArabic
                        ? context.tr(widget.title)
                        : widget.title.toLowerCase(),
                  }),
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
              SizedBox(height: 8),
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
                    child: Text(context.tr('Search')),
                  ),
                  OutlinedButton(
                    onPressed: _read.refresh,
                    child: Text(
                      context.tr('Refresh {title}', {
                        'title': context.isArabic
                            ? context.tr(widget.title)
                            : widget.title.toLowerCase(),
                      }),
                    ),
                  ),
                ],
              ),
              SizedBox(height: 12),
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
                        decoration: InputDecoration(
                          labelText: context.tr('Status'),
                        ),
                        items: [
                          DropdownMenuItem(
                            value: '',
                            child: Text(context.tr('All statuses')),
                          ),
                          DropdownMenuItem(
                            value: 'ACTIVE',
                            child: Text(context.tr('Active')),
                          ),
                          DropdownMenuItem(
                            value: 'COMPLETED',
                            child: Text(context.tr('Completed')),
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
                      decoration: InputDecoration(
                        labelText: context.tr('Name order'),
                      ),
                      items: [
                        DropdownMenuItem(
                          value: 'asc',
                          child: Text(context.tr('A to Z')),
                        ),
                        DropdownMenuItem(
                          value: 'desc',
                          child: Text(context.tr('Z to A')),
                        ),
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
                      decoration: InputDecoration(
                        labelText: context.tr('Per page'),
                      ),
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
            child: Text(context.tr('Reload latest data')),
          ),
        ],
        if (_read.data case final page?) ...[
          Semantics(
            liveRegion: true,
            child: Text(
              context.tr('{totalItems} results', {
                'totalItems': page.totalItems,
              }),
            ),
          ),
          if (page.data.isEmpty)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 24),
              child: Text(context.tr(widget.empty)),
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
                  child: Text(context.tr('Previous')),
                ),
                Text(
                  context.tr('Page {number} of {totalPages}', {
                    'number': page.number,
                    'totalPages': page.totalPages < page.number
                        ? page.number
                        : page.totalPages,
                  }),
                ),
                OutlinedButton(
                  onPressed: page.number < page.totalPages
                      ? () => _update(_query.copy(page: page.number + 1))
                      : null,
                  child: Text(context.tr('Next')),
                ),
              ],
            ),
        ],
      ],
    ),
  );
}
