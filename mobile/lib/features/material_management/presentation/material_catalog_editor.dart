import 'dart:async';

import 'package:flutter/material.dart';

import '../application/material_catalog_controller.dart';
import '../data/material_catalog_models.dart';
import '../data/material_catalog_query.dart';
import '../../../core/l10n/app_language.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';

final class MaterialCatalogEditor extends StatefulWidget {
  const MaterialCatalogEditor({
    super.key,
    required this.controller,
    required this.onCancel,
    required this.onSaved,
    required this.onRefreshCurrent,
    this.currentCategory,
    this.currentMaterial,
  });

  final MaterialCatalogController controller;
  final VersionedResource<MaterialCategoryDto>? currentCategory;
  final VersionedResource<MaterialDto>? currentMaterial;
  final Future<void> Function() onCancel;
  final Future<void> Function(String message) onSaved;
  final Future<void> Function() onRefreshCurrent;

  @override
  State<MaterialCatalogEditor> createState() => _MaterialCatalogEditorState();
}

final class _MaterialCatalogEditorState extends State<MaterialCatalogEditor> {
  late final TextEditingController _name;
  late final TextEditingController _unit;
  late final TextEditingController _specification;
  final _categorySearch = TextEditingController();
  final _nameFocus = FocusNode();
  final _categoryFocus = FocusNode();
  final _unitFocus = FocusNode();
  final _specificationFocus = FocusNode();
  int _categoryPage = 1;
  String _categoryId = '';
  late final Object _initialDraft;

  CatalogEditorState get _editor => widget.controller.editor;
  bool get _material =>
      _editor.kind == CatalogEditorKind.createMaterial ||
      _editor.kind == CatalogEditorKind.editMaterial;
  bool get _edit =>
      _editor.kind == CatalogEditorKind.editMaterial ||
      _editor.kind == CatalogEditorKind.editCategory;
  bool get _pending => _editor.status == CatalogViewStatus.submitting;

  @override
  void initState() {
    super.initState();
    _initialDraft = _editor.draft!;
    if (_editor.draft case final CategoryDraft draft) {
      _name = TextEditingController(text: draft.name);
      _unit = TextEditingController();
      _specification = TextEditingController();
    } else {
      final draft = _editor.draft! as MaterialDraft;
      _categoryId = draft.materialCategoryId;
      _name = TextEditingController(text: draft.name);
      _unit = TextEditingController(text: draft.defaultUnit);
      _specification = TextEditingController(text: draft.specification ?? '');
    }
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      (_material ? _categoryFocus : _nameFocus).requestFocus();
    });
  }

  Object get _draft => _material
      ? MaterialDraft(
          materialCategoryId: _categoryId,
          name: _name.text,
          defaultUnit: _unit.text,
          specification: _specification.text,
        )
      : CategoryDraft(_name.text);

  bool get hasUnsavedChanges {
    final draft = _draft;
    if (draft case final CategoryDraft value) {
      return value.name != (_initialDraft as CategoryDraft).name;
    }
    final value = draft as MaterialDraft;
    final initial = _initialDraft as MaterialDraft;
    return value.materialCategoryId != initial.materialCategoryId ||
        value.name != initial.name ||
        value.defaultUnit != initial.defaultUnit ||
        value.specification != initial.specification;
  }

  void _changed() {
    widget.controller.updateDraft(_draft);
    setState(() {});
  }

  Future<void> _requestCancel() async {
    if (!hasUnsavedChanges) {
      await widget.onCancel();
      return;
    }
    final discard = await showDialog<bool>(
      context: context,
      useRootNavigator: false,
      builder: (context) => AlertDialog(
        title: Text(context.tr('Discard unsaved changes?')),
        content: Text(context.tr('Your Catalog changes have not been saved.')),
        actions: [
          TextButton(
            autofocus: true,
            onPressed: () => Navigator.pop(context, false),
            child: Text(context.tr('Keep editing')),
          ),
          FilledButton(
            key: const Key('catalog-editor-confirm-discard'),
            onPressed: () => Navigator.pop(context, true),
            child: Text(context.tr('Discard')),
          ),
        ],
      ),
    );
    if (discard == true && mounted) await widget.onCancel();
  }

  Future<void> _submit() async {
    if (_pending || !widget.controller.canManage) return;
    final onSaved = widget.onSaved;
    final successMessage =
        '${_edit ? 'Updated' : 'Created'} ${_material ? 'material' : 'category'} successfully.';
    final Object? result;
    switch (_editor.kind) {
      case CatalogEditorKind.createCategory:
        result = await widget.controller.createCategory(
          _draft as CategoryDraft,
        );
      case CatalogEditorKind.editCategory:
        final current = widget.currentCategory;
        result = current == null
            ? null
            : await widget.controller.patchCategory(
                current,
                _draft as CategoryDraft,
              );
      case CatalogEditorKind.createMaterial:
        result = await widget.controller.createMaterial(
          _draft as MaterialDraft,
        );
      case CatalogEditorKind.editMaterial:
        final current = widget.currentMaterial;
        result = current == null
            ? null
            : await widget.controller.patchMaterial(
                current,
                _draft as MaterialDraft,
              );
      case null:
        return;
    }
    if (result != null && !widget.controller.editor.isOpen) {
      await onSaved(successMessage);
    }
    if (mounted) _focusFailure();
  }

  void _focusFailure() {
    final fields = widget.controller.editor.fieldErrors;
    final target = fields.containsKey('materialCategoryId')
        ? _categoryFocus
        : fields.containsKey('name')
        ? _nameFocus
        : fields.containsKey('defaultUnit')
        ? _unitFocus
        : fields.containsKey('specification')
        ? _specificationFocus
        : null;
    target?.requestFocus();
  }

  Future<void> _loadCategories() => widget.controller.loadCategoryOptions(
    CategoryQuery(search: _categorySearch.text, page: _categoryPage),
  );

  String? _fieldError(String field) => _editor.fieldErrors[field]?.firstOrNull;

  @override
  void dispose() {
    _name.dispose();
    _unit.dispose();
    _specification.dispose();
    _categorySearch.dispose();
    _nameFocus.dispose();
    _categoryFocus.dispose();
    _unitFocus.dispose();
    _specificationFocus.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final title =
        '${_edit ? 'Edit' : 'Create'} ${_material ? 'material' : 'category'}';
    return SafeArea(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(8, 8, 16, 0),
            child: Row(
              children: [
                IconButton(
                  key: const Key('catalog-editor-cancel'),
                  tooltip: context.tr('Cancel editing'),
                  onPressed: _pending ? null : _requestCancel,
                  icon: const Icon(Icons.close),
                ),
                Expanded(
                  child: Text(
                    context.tr(title),
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                ),
              ],
            ),
          ),
          Expanded(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  _feedback(context),
                  if (_material) ...[
                    const _FormGroup('Classification'),
                    _categoryChoices(context),
                    const SizedBox(height: 16),
                  ],
                  TextField(
                    key: const Key('catalog-editor-name'),
                    controller: _name,
                    focusNode: _nameFocus,
                    enabled: !_pending,
                    decoration: InputDecoration(
                      labelText: context.tr(
                        _material ? 'Material name' : 'Category name',
                      ),
                      prefixIcon: Icon(
                        _material
                            ? Icons.inventory_2_outlined
                            : Icons.layers_outlined,
                      ),
                      errorText: _fieldError('name'),
                      border: const OutlineInputBorder(),
                    ),
                    textInputAction: _material
                        ? TextInputAction.next
                        : TextInputAction.done,
                    onChanged: (_) => _changed(),
                    onSubmitted: (_) {
                      if (!_material) unawaited(_submit());
                    },
                  ),
                  if (_material) ...[
                    const SizedBox(height: 16),
                    TextField(
                      key: const Key('catalog-editor-unit'),
                      controller: _unit,
                      focusNode: _unitFocus,
                      enabled: !_pending,
                      decoration: InputDecoration(
                        labelText: context.tr('Default unit'),
                        prefixIcon: const Icon(Icons.straighten),
                        errorText: _fieldError('defaultUnit'),
                        border: const OutlineInputBorder(),
                      ),
                      textInputAction: TextInputAction.next,
                      onChanged: (_) => _changed(),
                    ),
                    const _FormGroup('Specification'),
                    TextField(
                      key: const Key('catalog-editor-specification'),
                      controller: _specification,
                      focusNode: _specificationFocus,
                      enabled: !_pending,
                      minLines: 3,
                      maxLines: 6,
                      decoration: InputDecoration(
                        labelText: context.tr('Specification (optional)'),
                        errorText: _fieldError('specification'),
                        alignLabelWithHint: true,
                        border: const OutlineInputBorder(),
                      ),
                      onChanged: (_) => _changed(),
                    ),
                  ],
                  const SizedBox(height: 8),
                  BpFormActions(
                    primary: FilledButton.icon(
                      key: const Key('catalog-editor-submit'),
                      onPressed:
                          _pending ||
                              !widget.controller.canManage ||
                              (_material && !_categoryReady)
                          ? null
                          : _submit,
                      icon: _pending
                          ? const SizedBox.square(
                              dimension: 18,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : const Icon(Icons.save_outlined),
                      label: Text(
                        context.tr(
                          _pending
                              ? 'Saving…'
                              : _edit
                              ? 'Save changes'
                              : 'Create ${_material ? 'material' : 'category'}',
                        ),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }

  bool get _categoryReady {
    final state = widget.controller.categoryOptions;
    final currentStillAvailable = widget.currentMaterial != null;
    return (state.status == CatalogViewStatus.ready &&
            (state.value?.data.isNotEmpty ?? false)) ||
        currentStillAvailable;
  }

  Widget _categoryChoices(BuildContext context) {
    final state = widget.controller.categoryOptions;
    final page = state.value;
    final choices = [...?page?.data];
    final current = widget.currentMaterial?.value;
    if (current != null &&
        !choices.any(
          (value) => value.materialCategoryId == current.materialCategoryId,
        )) {
      choices.insert(
        0,
        MaterialCategoryDto(
          materialCategoryId: current.materialCategoryId,
          name: current.materialCategoryName,
        ),
      );
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        TextField(
          key: const Key('catalog-editor-category-search'),
          controller: _categorySearch,
          enabled: !_pending,
          decoration: InputDecoration(
            labelText: context.tr('Search category choices'),
            errorText: state.failure?.fieldErrors['search']?.firstOrNull,
            prefixIcon: const Icon(Icons.search),
            suffixIcon: IconButton(
              tooltip: context.tr('Search categories'),
              onPressed: _pending
                  ? null
                  : () {
                      setState(() => _categoryPage = 1);
                      unawaited(_loadCategories());
                    },
              icon: const Icon(Icons.arrow_forward),
            ),
            border: const OutlineInputBorder(),
          ),
          textInputAction: TextInputAction.search,
          onSubmitted: (_) {
            setState(() => _categoryPage = 1);
            unawaited(_loadCategories());
          },
        ),
        const SizedBox(height: 12),
        if (state.status == CatalogViewStatus.loading ||
            state.status == CatalogViewStatus.idle)
          const Center(child: CircularProgressIndicator())
        else if (state.status == CatalogViewStatus.error)
          _categoryError()
        else if (choices.isEmpty)
          Text(
            context.tr(
              'No categories are available. Create a category before saving a material.',
            ),
          )
        else
          DropdownButtonFormField<String>(
            key: const Key('catalog-editor-category'),
            initialValue:
                choices.any((value) => value.materialCategoryId == _categoryId)
                ? _categoryId
                : null,
            focusNode: _categoryFocus,
            decoration: InputDecoration(
              labelText: context.tr('Material category'),
              errorText: _fieldError('materialCategoryId'),
              border: const OutlineInputBorder(),
            ),
            items: [
              for (final category in choices)
                DropdownMenuItem(
                  value: category.materialCategoryId,
                  child: Text(category.name, overflow: TextOverflow.ellipsis),
                ),
            ],
            onChanged: _pending
                ? null
                : (value) {
                    if (value == null) return;
                    _categoryId = value;
                    _changed();
                  },
          ),
        if (page != null && page.page.totalPages > 1)
          Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              IconButton(
                key: const Key('catalog-editor-category-previous'),
                tooltip: context.tr('Previous category page'),
                onPressed: !_pending && page.page.number > 1
                    ? () {
                        setState(() => _categoryPage = page.page.number - 1);
                        unawaited(_loadCategories());
                      }
                    : null,
                icon: const Icon(Icons.chevron_left),
              ),
              Text(
                context.tr('Page {number} of {totalPages}', {
                  'number': page.page.number,
                  'totalPages': page.page.totalPages,
                }),
              ),
              IconButton(
                key: const Key('catalog-editor-category-next'),
                tooltip: context.tr('Next category page'),
                onPressed: !_pending && page.page.number < page.page.totalPages
                    ? () {
                        setState(() => _categoryPage = page.page.number + 1);
                        unawaited(_loadCategories());
                      }
                    : null,
                icon: const Icon(Icons.chevron_right),
              ),
            ],
          ),
      ],
    );
  }

  Widget _categoryError() => Semantics(
    liveRegion: true,
    child: Column(
      children: [
        Text(
          widget
                  .controller
                  .categoryOptions
                  .failure
                  ?.fieldErrors['search']
                  ?.firstOrNull ??
              'Category choices could not be loaded. Your input is preserved.',
        ),
        TextButton.icon(
          key: const Key('catalog-editor-category-retry'),
          onPressed: _pending ? null : () => unawaited(_loadCategories()),
          icon: const Icon(Icons.refresh),
          label: Text(context.tr('Try again')),
        ),
      ],
    ),
  );

  Widget _feedback(BuildContext context) {
    if (_editor.status == CatalogViewStatus.idle) {
      return const SizedBox.shrink();
    }
    final conflict = _editor.status == CatalogViewStatus.conflict;
    final denied = _editor.status == CatalogViewStatus.permissionDenied;
    final expired = _editor.status == CatalogViewStatus.sessionExpired;
    final uncertain = _editor.persistenceMayBeUnknown;
    final message = expired
        ? 'Your session has ended. Sign in again to continue.'
        : denied
        ? 'Your account is not authorized to manage the shared Catalog.'
        : conflict
        ? 'This record changed or conflicts with current Catalog data. Refresh before deciding whether to submit again.'
        : uncertain
        ? 'The save outcome could not be confirmed. Refresh before deciding whether to try again.'
        : 'The Catalog change could not be saved. Review the values and try again.';
    return Semantics(
      liveRegion: true,
      child: Card(
        color: Theme.of(context).colorScheme.errorContainer,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(message),
              if (_edit && (conflict || uncertain))
                TextButton.icon(
                  key: const Key('catalog-editor-refresh-current'),
                  onPressed: _pending ? null : widget.onRefreshCurrent,
                  icon: const Icon(Icons.refresh),
                  label: Text(context.tr('Refresh current version')),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Labelled group within the catalog editor.
class _FormGroup extends StatelessWidget {
  const _FormGroup(this.title);
  final String title;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(bottom: 4),
    child: Text(
      context.tr(title),
      style: Theme.of(context).textTheme.labelLarge
          ?.copyWith(color: context.bpColors.secondary),
    ),
  );
}
