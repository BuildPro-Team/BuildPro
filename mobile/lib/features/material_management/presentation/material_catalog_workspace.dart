import '../../images/record_image.dart';

import 'dart:async';

import 'package:flutter/material.dart';

import '../application/material_catalog_controller.dart';
import '../data/material_catalog_models.dart';
import '../data/material_catalog_query.dart';
import 'material_catalog_editor.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

enum CatalogWorkspaceView { materials, categories }

final class MaterialCatalogWorkspace extends StatefulWidget {
  const MaterialCatalogWorkspace({
    super.key,
    required this.controller,
    this.autoLoad = true,
    this.frameBuilder,
  });
  final MaterialCatalogController controller;
  final bool autoLoad;
  final Widget Function(Widget child, Future<bool> Function() confirmLeave)?
  frameBuilder;
  @override
  State<MaterialCatalogWorkspace> createState() =>
      _MaterialCatalogWorkspaceState();
}

final class _MaterialCatalogWorkspaceState
    extends State<MaterialCatalogWorkspace> {
  final _materialSearch = TextEditingController();
  final _categorySearch = TextEditingController();
  final _categoryPickerSearch = TextEditingController();
  final _materialSearchFocus = FocusNode();
  final _categorySearchFocus = FocusNode();
  final _categoryPickerSearchFocus = FocusNode();
  CatalogWorkspaceView _view = CatalogWorkspaceView.materials;
  String? _categoryFilter;
  String? _categoryFilterLabel;
  MaterialSort _materialSort = MaterialSort.name;
  CategorySort _categorySort = CategorySort.name;
  CatalogSortDirection _materialDirection = CatalogSortDirection.asc;
  CatalogSortDirection _categoryDirection = CatalogSortDirection.asc;
  int _materialPage = 1, _categoryPage = 1;
  int _categoryPickerPage = 1;
  bool _categoryPickerOpen = false;
  bool _confirmingLeave = false;
  String? _detail;
  String? _detailId;
  late int _sessionGeneration;
  MaterialCatalogController get _controller => widget.controller;

  @override
  void initState() {
    super.initState();
    _sessionGeneration = _controller.session.generation;
    _controller.addListener(_controllerChanged);
    if (widget.autoLoad && _controller.canBrowse) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _loadWorkspace();
      });
    }
  }

  void _controllerChanged() {
    if (!mounted || _sessionGeneration == _controller.session.generation) {
      return;
    }
    _sessionGeneration = _controller.session.generation;
    _detail = null;
    _detailId = null;
    _categoryPickerOpen = false;
    _categoryPickerSearch.clear();
    if (_controller.canBrowse) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted && _controller.canBrowse) _loadWorkspace();
      });
    }
  }

  void _loadWorkspace() {
    unawaited(_loadMaterials());
    unawaited(_loadCategories());
  }

  MaterialQuery _materialsQuery() => MaterialQuery(
    search: _materialSearch.text,
    materialCategoryId: _categoryFilter,
    page: _materialPage,
    sort: _materialSort,
    direction: _materialDirection,
  );
  CategoryQuery _categoriesQuery() => CategoryQuery(
    search: _categorySearch.text,
    page: _categoryPage,
    sort: _categorySort,
    direction: _categoryDirection,
  );
  Future<void> _loadMaterials({bool refresh = false}) =>
      _controller.loadMaterials(_materialsQuery(), refresh: refresh);
  Future<void> _loadCategories({bool refresh = false}) =>
      _controller.loadCategories(_categoriesQuery(), refresh: refresh);
  Future<void> _loadCategoryOptions() => _controller.loadCategoryOptions(
    CategoryQuery(
      search: _categoryPickerSearch.text,
      page: _categoryPickerPage,
    ),
  );

  void _openCategoryPicker() {
    setState(() {
      _categoryPickerOpen = true;
      _categoryPickerPage = 1;
      _categoryPickerSearch.clear();
    });
    unawaited(_loadCategoryOptions());
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted && _categoryPickerOpen) {
        _categoryPickerSearchFocus.requestFocus();
      }
    });
  }

  void _closeCategoryPicker() {
    _controller.clearCategoryOptions();
    setState(() => _categoryPickerOpen = false);
  }

  void _searchCategoryOptions() {
    setState(() => _categoryPickerPage = 1);
    unawaited(_loadCategoryOptions());
  }

  void _selectCategoryFilter(MaterialCategoryDto category) {
    _controller.clearCategoryOptions();
    setState(() {
      _categoryFilter = category.materialCategoryId;
      _categoryFilterLabel = category.name;
      _materialPage = 1;
      _categoryPickerOpen = false;
    });
    unawaited(_loadMaterials());
  }

  void _clearCategoryFilter() {
    setState(() {
      _categoryFilter = null;
      _categoryFilterLabel = null;
      _materialPage = 1;
    });
    unawaited(_loadMaterials());
  }

  void _submitMaterialSearch() {
    setState(() => _materialPage = 1);
    unawaited(_loadMaterials());
  }

  void _submitCategorySearch() {
    setState(() => _categoryPage = 1);
    unawaited(_loadCategories());
  }

  void _clearMaterialSearch() {
    _materialSearch.clear();
    _submitMaterialSearch();
    _materialSearchFocus.requestFocus();
  }

  void _clearCategorySearch() {
    _categorySearch.clear();
    _submitCategorySearch();
    _categorySearchFocus.requestFocus();
  }

  void _showMaterial(String id) {
    setState(() {
      _detail = 'material';
      _detailId = id;
    });
    unawaited(_controller.loadMaterial(id));
  }

  void _showCategory(String id) {
    setState(() {
      _detail = 'category';
      _detailId = id;
    });
    unawaited(_controller.loadCategory(id));
  }

  void _closeDetail() {
    if (_detail == 'material') _controller.clearSelectedMaterial();
    if (_detail == 'category') _controller.clearSelectedCategory();
    setState(() {
      _detail = null;
      _detailId = null;
    });
  }

  void _openCreateMaterial() {
    if (!_controller.canManage) return;
    _controller.openCreateMaterial(
      const MaterialDraft(
        materialCategoryId: '',
        name: '',
        defaultUnit: '',
        specification: null,
      ),
    );
    unawaited(_controller.loadCategoryOptions(CategoryQuery()));
  }

  void _openCreateCategory() {
    if (_controller.canManage) _controller.openCreateCategory();
  }

  void _openEditMaterial(VersionedResource<MaterialDto> resource) {
    if (!_controller.canManage) return;
    _controller.openEditMaterial(resource);
    unawaited(_controller.loadCategoryOptions(CategoryQuery()));
  }

  void _openEditCategory(VersionedResource<MaterialCategoryDto> resource) {
    if (_controller.canManage) _controller.openEditCategory(resource);
  }

  Future<void> _closeEditor() async {
    _controller.clearCategoryOptions();
    _controller.closeEditor();
  }

  Future<void> _afterSave(String message) async {
    _controller.clearCategoryOptions();
    await Future.wait([
      _loadMaterials(refresh: true),
      _loadCategories(refresh: true),
    ]);
    if (mounted) {
      ScaffoldMessenger.of(context)
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(content: Text(message)));
    }
  }

  Future<void> _refreshEditorCurrent() async {
    if (_controller.editor.kind == CatalogEditorKind.editMaterial &&
        _detailId != null) {
      await _controller.loadMaterial(_detailId!);
    }
    if (_controller.editor.kind == CatalogEditorKind.editCategory &&
        _detailId != null) {
      await _controller.loadCategory(_detailId!);
    }
    final draft = _controller.editor.draft;
    if (draft != null && _controller.editor.isOpen) {
      _controller.updateDraft(draft);
    }
  }

  @override
  void dispose() {
    _controller.removeListener(_controllerChanged);
    _materialSearch.dispose();
    _categorySearch.dispose();
    _categoryPickerSearch.dispose();
    _materialSearchFocus.dispose();
    _categorySearchFocus.dispose();
    _categoryPickerSearchFocus.dispose();
    _controller.clearCategoryOptions();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final workspace = PopScope(
      canPop: _detail == null && !_controller.editor.isOpen,
      onPopInvokedWithResult: (didPop, _) {
        if (didPop) return;
        if (_controller.editor.isOpen) {
          unawaited(_discardFromBack());
        } else if (_detail != null) {
          _closeDetail();
        }
      },
      child: AnimatedBuilder(
        animation: _controller,
        builder: (context, _) {
          if (!_controller.canBrowse) return _accessUnavailable(context);
          if (_controller.editor.isOpen) {
            return MaterialCatalogEditor(
              key: ValueKey(_controller.editor.kind),
              controller: _controller,
              currentCategory: _controller.selectedCategory.value,
              currentMaterial: _controller.selectedMaterial.value,
              onCancel: _closeEditor,
              onSaved: _afterSave,
              onRefreshCurrent: _refreshEditorCurrent,
            );
          }
          if (_detail == 'material') return _materialDetail(context);
          if (_detail == 'category') return _categoryDetail(context);
          return SafeArea(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _catalogHeader(context),
                Expanded(
                  child: _view == CatalogWorkspaceView.materials
                      ? _materialsView(context)
                      : _categoriesView(context),
                ),
              ],
            ),
          );
        },
      ),
    );
    return widget.frameBuilder?.call(workspace, _confirmLeave) ?? workspace;
  }

  Future<void> _discardFromBack() async {
    if (await _confirmLeave() && mounted) await _closeEditor();
  }

  Future<bool> _confirmLeave() async {
    if (_confirmingLeave ||
        _controller.editor.status == CatalogViewStatus.submitting) {
      return false;
    }
    if (!_controller.editor.isOpen) return true;
    final generation = _controller.session.generation;
    _confirmingLeave = true;
    try {
      final discard = await showDialog<bool>(
        context: context,
        useRootNavigator: false,
        builder: (context) => AlertDialog(
          title: Text(context.tr('Discard unsaved changes?')),
          content: Text(
            context.tr('Your Catalog changes have not been saved.'),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: Text(context.tr('Keep editing')),
            ),
            FilledButton(
              key: const Key('catalog-editor-back-discard'),
              onPressed: () => Navigator.pop(context, true),
              child: Text(context.tr('Discard')),
            ),
          ],
        ),
      );
      return discard == true &&
          mounted &&
          generation == _controller.session.generation &&
          _controller.editor.status != CatalogViewStatus.submitting;
    } finally {
      _confirmingLeave = false;
    }
  }

  Widget _catalogHeader(BuildContext context) {
    final compact = MediaQuery.sizeOf(context).width < 400;
    return Padding(
      padding: EdgeInsets.fromLTRB(16, compact ? 8 : 16, 16, 8),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            context.tr('Material Catalog'),
            style: compact
                ? Theme.of(context).textTheme.titleLarge
                : Theme.of(context).textTheme.headlineMedium,
          ),
          if (!compact) ...[
            const SizedBox(height: 4),
            Text(
              context.tr('Browse shared construction reference data.'),
              style: Theme.of(context).textTheme.bodyLarge,
            ),
            const SizedBox(height: 16),
          ] else
            const SizedBox(height: 8),
          SegmentedButton<CatalogWorkspaceView>(
            key: const Key('catalog-view-switcher'),
            showSelectedIcon: false,
            segments: [
              ButtonSegment(
                value: CatalogWorkspaceView.materials,
                label: Text(context.tr('Materials')),
                icon: compact ? null : const Icon(Icons.inventory_2_outlined),
              ),
              ButtonSegment(
                value: CatalogWorkspaceView.categories,
                label: Text(context.tr('Categories')),
                icon: compact ? null : const Icon(Icons.category_outlined),
              ),
            ],
            selected: {_view},
            onSelectionChanged: (selection) => setState(() {
              _view = selection.single;
              _detail = null;
              _detailId = null;
            }),
          ),
          if (_controller.canManage) ...[
            const SizedBox(height: 8),
            Align(
              alignment: Alignment.centerRight,
              child: FilledButton.icon(
                key: Key(
                  _view == CatalogWorkspaceView.materials
                      ? 'create-material'
                      : 'create-category',
                ),
                onPressed: _view == CatalogWorkspaceView.materials
                    ? _openCreateMaterial
                    : _openCreateCategory,
                icon: const Icon(Icons.add),
                label: Text(
                  context.tr(
                    _view == CatalogWorkspaceView.materials
                        ? 'Create material'
                        : 'Create category',
                  ),
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }

  Widget _accessUnavailable(BuildContext context) {
    final expired =
        _controller.session.phase == CatalogSessionPhase.anonymous ||
        _controller.session.phase == CatalogSessionPhase.expired;
    return Center(
      child: Semantics(
        liveRegion: true,
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(Icons.lock_outline, size: 40),
              const SizedBox(height: 12),
              Text(
                expired
                    ? 'Your session has ended'
                    : 'Material Catalog unavailable',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 8),
              Text(
                expired
                    ? 'Sign in again to continue.'
                    : 'Your current roles do not include Catalog access.',
                textAlign: TextAlign.center,
              ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _materialsView(BuildContext context) {
    if (_categoryPickerOpen) {
      return ListView(
        key: const Key('category-picker-scroll-view'),
        children: [_materialControls(context)],
      );
    }
    return LayoutBuilder(
      builder: (context, constraints) => Column(
        children: [
          _controlsViewport(constraints, _materialControls(context)),
          Expanded(
            child: _stateBody<CatalogPage<MaterialDto>>(
              state: _controller.materials,
              emptyTitle: 'No materials found',
              emptyMessage: 'Try a different search or category filter.',
              onRetry: () => _loadMaterials(refresh: true),
              ready: (page) => ListView.separated(
                key: const Key('materials-list'),
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                itemCount: page.data.length + 1,
                separatorBuilder: (_, _) => const SizedBox(height: 8),
                itemBuilder: (context, index) => index == page.data.length
                    ? _pagination(page.page, material: true)
                    : _materialCard(page.data[index]),
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _controlsViewport(BoxConstraints constraints, Widget controls) {
    // On short devices the search/filter panel must not consume the list's
    // entire viewport. Keep the controls reachable in their own scroll area.
    if (!constraints.hasBoundedHeight || constraints.maxHeight >= 360) {
      return controls;
    }
    return ConstrainedBox(
      constraints: BoxConstraints(maxHeight: constraints.maxHeight * 0.6),
      child: SingleChildScrollView(primary: false, child: controls),
    );
  }

  Widget _categoriesView(BuildContext context) => LayoutBuilder(
    builder: (context, constraints) => Column(
      children: [
        _controlsViewport(constraints, _categoryControls(context)),
        Expanded(
          child: _stateBody<CatalogPage<MaterialCategoryDto>>(
            state: _controller.categories,
            emptyTitle: 'No categories found',
            emptyMessage: 'Try a different category search.',
            onRetry: () => _loadCategories(refresh: true),
            ready: (page) => ListView.separated(
              key: const Key('categories-list'),
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
              itemCount: page.data.length + 2,
              separatorBuilder: (_, _) => const SizedBox(height: 8),
              itemBuilder: (context, index) => index == 0
                  ? _categoryRules(context)
                  : index == page.data.length + 1
                  ? _pagination(page.page, material: false)
                  : _categoryCard(page.data[index - 1]),
            ),
          ),
        ),
      ],
    ),
  );

  Widget _materialControls(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16),
      child: Column(
        children: [
          TextField(
            key: const Key('material-search'),
            controller: _materialSearch,
            focusNode: _materialSearchFocus,
            decoration: InputDecoration(
              labelText: context.tr('Search materials'),
              hintText: context.tr('Material name'),
              errorText: _controller
                  .materials
                  .failure
                  ?.fieldErrors['search']
                  ?.firstOrNull,
              prefixIcon: const Icon(Icons.search),
              suffixIcon: _materialSearch.text.isEmpty
                  ? null
                  : IconButton(
                      tooltip: context.tr('Clear material search'),
                      onPressed: _clearMaterialSearch,
                      icon: const Icon(Icons.clear),
                    ),
              border: const OutlineInputBorder(),
            ),
            textInputAction: TextInputAction.search,
            onChanged: (_) => setState(() {}),
            onSubmitted: (_) => _submitMaterialSearch(),
          ),
          const SizedBox(height: 8),
          LayoutBuilder(
            builder: (context, constraints) {
              final menuWidth = constraints.maxWidth < 420
                  ? constraints.maxWidth
                  : 220.0;
              return Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  SizedBox(
                    width: menuWidth,
                    child: OutlinedButton.icon(
                      key: const Key('category-filter'),
                      onPressed: _openCategoryPicker,
                      icon: const Icon(Icons.filter_alt_outlined),
                      label: Text(
                        _categoryFilterLabel ?? context.tr('All categories'),
                        overflow: TextOverflow.ellipsis,
                      ),
                    ),
                  ),
                  if (_categoryFilter != null)
                    IconButton.outlined(
                      key: const Key('clear-category-filter'),
                      tooltip: context.tr('Clear category filter'),
                      onPressed: _clearCategoryFilter,
                      icon: const Icon(Icons.filter_alt_off_outlined),
                    ),
                  SizedBox(
                    width: menuWidth,
                    child: DropdownButton<MaterialSort>(
                      key: Key('material-sort'),
                      value: _materialSort,
                      isExpanded: true,
                      items: [
                        DropdownMenuItem(
                          value: MaterialSort.name,
                          child: Text(context.tr('Sort by name')),
                        ),
                        DropdownMenuItem(
                          value: MaterialSort.categoryName,
                          child: Text(context.tr('Sort by category')),
                        ),
                      ],
                      onChanged: (value) {
                        if (value == null) return;
                        setState(() {
                          _materialSort = value;
                          _materialPage = 1;
                        });
                        unawaited(_loadMaterials());
                      },
                    ),
                  ),
                  _directionButton(material: true),
                ],
              );
            },
          ),
          if (_categoryPickerOpen) ...[
            const SizedBox(height: 8),
            _categoryPicker(context),
          ],
        ],
      ),
    );
  }

  Widget _categoryPicker(BuildContext context) {
    final state = _controller.categoryOptions;
    final page = state.value;
    return Card(
      key: const Key('category-picker'),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: SizedBox(
          height: MediaQuery.sizeOf(context).height < 700 ? 360 : 320,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      context.tr('Choose a category'),
                      style: Theme.of(context).textTheme.titleMedium,
                    ),
                  ),
                  IconButton(
                    tooltip: context.tr('Close category picker'),
                    onPressed: _closeCategoryPicker,
                    icon: const Icon(Icons.close),
                  ),
                ],
              ),
              TextField(
                key: const Key('category-picker-search'),
                controller: _categoryPickerSearch,
                focusNode: _categoryPickerSearchFocus,
                decoration: InputDecoration(
                  labelText: context.tr('Search category names'),
                  errorText: _controller
                      .categoryOptions
                      .failure
                      ?.fieldErrors['search']
                      ?.firstOrNull,
                  hintText: context.tr('Category name'),
                  prefixIcon: Icon(Icons.search),
                  border: OutlineInputBorder(),
                ),
                textInputAction: TextInputAction.search,
                onSubmitted: (_) => _searchCategoryOptions(),
              ),
              const SizedBox(height: 8),
              Expanded(child: _categoryPickerBody(state, page)),
            ],
          ),
        ),
      ),
    );
  }

  Widget _categoryPickerBody(
    CatalogViewState<CatalogPage<MaterialCategoryDto>> state,
    CatalogPage<MaterialCategoryDto>? page,
  ) {
    if (state.status == CatalogViewStatus.loading ||
        state.status == CatalogViewStatus.idle) {
      return const Center(child: CircularProgressIndicator());
    }
    if (state.status == CatalogViewStatus.empty) {
      return Center(
        child: Text(
          context.tr('No categories match this search.'),
          textAlign: TextAlign.center,
        ),
      );
    }
    if (state.status == CatalogViewStatus.error) {
      return Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Text(
            state.failure?.fieldErrors['search']?.firstOrNull ??
                'Category choices could not be loaded.',
            textAlign: TextAlign.center,
          ),
          TextButton.icon(
            key: const Key('retry-category-picker'),
            onPressed: () => unawaited(_loadCategoryOptions()),
            icon: const Icon(Icons.refresh),
            label: Text(context.tr('Try again')),
          ),
        ],
      );
    }
    if (page == null) return const SizedBox.shrink();
    return Column(
      children: [
        Expanded(
          child: ListView(
            children: [
              for (final category in page.data)
                ListTile(
                  key: Key('category-option-${category.materialCategoryId}'),
                  title: Text(category.name),
                  selected: category.materialCategoryId == _categoryFilter,
                  onTap: () => _selectCategoryFilter(category),
                ),
            ],
          ),
        ),
        _categoryPickerPagination(page.page),
      ],
    );
  }

  Widget _categoryPickerPagination(PageMetadata page) => Wrap(
    alignment: WrapAlignment.center,
    crossAxisAlignment: WrapCrossAlignment.center,
    children: [
      IconButton(
        key: const Key('category-picker-previous'),
        tooltip: context.tr('Previous category choices page'),
        onPressed: page.number > 1
            ? () {
                setState(() => _categoryPickerPage = page.number - 1);
                unawaited(_loadCategoryOptions());
              }
            : null,
        icon: const Icon(Icons.chevron_left),
      ),
      Text(
        context.tr('Page {number} of {totalPages}', {
          'number': page.number,
          'totalPages': page.totalPages,
        }),
      ),
      IconButton(
        key: const Key('category-picker-next'),
        tooltip: context.tr('Next category choices page'),
        onPressed: page.number < page.totalPages
            ? () {
                setState(() => _categoryPickerPage = page.number + 1);
                unawaited(_loadCategoryOptions());
              }
            : null,
        icon: const Icon(Icons.chevron_right),
      ),
    ],
  );

  Widget _categoryControls(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(horizontal: 16),
    child: Column(
      children: [
        TextField(
          key: const Key('category-search'),
          controller: _categorySearch,
          focusNode: _categorySearchFocus,
          decoration: InputDecoration(
            labelText: context.tr('Search categories'),
            errorText: _controller
                .categories
                .failure
                ?.fieldErrors['search']
                ?.firstOrNull,
            prefixIcon: const Icon(Icons.search),
            suffixIcon: _categorySearch.text.isEmpty
                ? null
                : IconButton(
                    tooltip: context.tr('Clear category search'),
                    onPressed: _clearCategorySearch,
                    icon: const Icon(Icons.clear),
                  ),
            border: const OutlineInputBorder(),
          ),
          textInputAction: TextInputAction.search,
          onChanged: (_) => setState(() {}),
          onSubmitted: (_) => _submitCategorySearch(),
        ),
        const SizedBox(height: 8),
        LayoutBuilder(
          builder: (context, constraints) => Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              SizedBox(
                width: constraints.maxWidth < 420 ? constraints.maxWidth : 220,
                child: DropdownButton<CategorySort>(
                  key: const Key('category-sort'),
                  value: _categorySort,
                  isExpanded: true,
                  items: [
                    DropdownMenuItem(
                      value: CategorySort.name,
                      child: Text(context.tr('Sort by name')),
                    ),
                  ],
                  onChanged: (value) {
                    if (value == null) return;
                    setState(() {
                      _categorySort = value;
                      _categoryPage = 1;
                    });
                    unawaited(_loadCategories());
                  },
                ),
              ),
              _directionButton(material: false),
            ],
          ),
        ),
      ],
    ),
  );

  Widget _directionButton({required bool material}) {
    final direction = material ? _materialDirection : _categoryDirection;
    return IconButton.outlined(
      key: Key(material ? 'material-direction' : 'category-direction'),
      tooltip: direction == CatalogSortDirection.asc
          ? 'Sort descending'
          : 'Sort ascending',
      onPressed: () {
        setState(() {
          final next = direction == CatalogSortDirection.asc
              ? CatalogSortDirection.desc
              : CatalogSortDirection.asc;
          if (material) {
            _materialDirection = next;
            _materialPage = 1;
          } else {
            _categoryDirection = next;
            _categoryPage = 1;
          }
        });
        unawaited(material ? _loadMaterials() : _loadCategories());
      },
      icon: Icon(
        direction == CatalogSortDirection.asc
            ? Icons.arrow_upward
            : Icons.arrow_downward,
      ),
    );
  }

  Widget _materialCard(MaterialDto value) => Card(
    child: ListTile(
      key: Key('material-${value.materialId}'),
      leading: RecordImage(
        kind: 'materials',
        id: value.materialId,
        label: 'Material image',
        width: 48,
        height: 48,
        fallback: ClipRRect(
          borderRadius: BorderRadius.circular(BpRadius.sm),
          child: const SizedBox.square(
            dimension: 48,
            child: BpPlate(icon: Icons.inventory_2_outlined),
          ),
        ),
      ),
      title: Text(value.name),
      subtitle: Text('${value.materialCategoryName} • ${value.defaultUnit}'),
      trailing: const Icon(Icons.chevron_right),
      onTap: () => _showMaterial(value.materialId),
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
    ),
  );
  Widget _categoryCard(MaterialCategoryDto value) => Card(
    child: ListTile(
      key: Key('category-${value.materialCategoryId}'),
      leading: const CircleAvatar(
        backgroundColor: BpColors.brand,
        foregroundColor: BpColors.accent,
        child: Icon(Icons.layers_outlined),
      ),
      title: Text(value.name),
      subtitle: Text(context.tr('Material category')),
      trailing: const Icon(Icons.chevron_right),
      onTap: () => _showCategory(value.materialCategoryId),
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
    ),
  );

  Widget _pagination(PageMetadata page, {required bool material}) => Padding(
    padding: const EdgeInsets.only(top: 8),
    child: Wrap(
      alignment: WrapAlignment.center,
      crossAxisAlignment: WrapCrossAlignment.center,
      spacing: 12,
      children: [
        IconButton.outlined(
          key: Key(material ? 'materials-previous' : 'categories-previous'),
          tooltip: context.tr('Previous page'),
          onPressed: page.number > 1
              ? () => _changePage(material: material, page: page.number - 1)
              : null,
          icon: const Icon(Icons.chevron_left),
        ),
        Semantics(
          label:
              'Page ${page.number} of ${page.totalPages == 0 ? 1 : page.totalPages}',
          child: Text(
            context.tr('Page {number} of {totalPages}', {
              'number': page.number,
              'totalPages': page.totalPages == 0 ? 1 : page.totalPages,
            }),
          ),
        ),
        IconButton.outlined(
          key: Key(material ? 'materials-next' : 'categories-next'),
          tooltip: context.tr('Next page'),
          onPressed: page.number < page.totalPages
              ? () => _changePage(material: material, page: page.number + 1)
              : null,
          icon: const Icon(Icons.chevron_right),
        ),
      ],
    ),
  );
  void _changePage({required bool material, required int page}) {
    setState(() {
      if (material) {
        _materialPage = page;
      } else {
        _categoryPage = page;
      }
    });
    unawaited(material ? _loadMaterials() : _loadCategories());
  }

  Widget _materialDetail(BuildContext context) => _detailShell(
    context,
    title: 'Material details',
    state: _controller.selectedMaterial,
    retry: () {
      final id = _detailId;
      if (id != null) unawaited(_controller.loadMaterial(id));
    },
    ready: (resource) {
      final value = resource.value;
      return Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          _detailHeader(
            context,
            icon: Icons.inventory_2_outlined,
            eyebrow: value.materialCategoryName,
            title: value.name,
            pills: [BpStatusPill(value.defaultUnit, tone: BpTone.info)],
          ),
          RecordImage(
            kind: 'materials',
            id: _detailId,
            label: 'Material image',
            edit: _controller.canManage,
            width: double.infinity,
          ),
          _detailsCard(context, [
            ('Material', value.name),
            ('Category', value.materialCategoryName),
            ('Default unit', value.defaultUnit),
            if (value.specification != null)
              ('Specification', value.specification!),
          ]),
          if (_controller.canManage) ...[
            const SizedBox(height: 16),
            BpFormActions(
              primary: FilledButton.icon(
                key: const Key('edit-material'),
                onPressed: () => _openEditMaterial(resource),
                icon: const Icon(Icons.edit_outlined),
                label: Text(context.tr('Edit material')),
              ),
            ),
            const SizedBox(height: 8),
            Text(
              context.tr(
                'Materials already used by procurement records keep their recorded details; the server rejects changes to them.',
              ),
              style: Theme.of(context).textTheme.bodySmall,
            ),
          ],
        ],
      );
    },
  );
  Widget _categoryDetail(BuildContext context) => _detailShell(
    context,
    title: 'Category details',
    state: _controller.selectedCategory,
    retry: () {
      final id = _detailId;
      if (id != null) unawaited(_controller.loadCategory(id));
    },
    ready: (resource) => Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _detailHeader(
          context,
          icon: Icons.layers_outlined,
          eyebrow: 'Material category',
          title: resource.value.name,
          translateEyebrow: true,
        ),
        _detailsCard(context, [('Category', resource.value.name)]),
        const SizedBox(height: 16),
        BpFormActions(
          primary: _controller.canManage
              ? FilledButton.icon(
                  key: const Key('edit-category'),
                  onPressed: () => _openEditCategory(resource),
                  icon: const Icon(Icons.edit_outlined),
                  label: Text(context.tr('Edit category')),
                )
              : const SizedBox.shrink(),
          secondary: [
            OutlinedButton.icon(
              key: const Key('category-materials-filter'),
              onPressed: () {
                setState(() {
                  _categoryFilter = resource.value.materialCategoryId;
                  _categoryFilterLabel = resource.value.name;
                  _materialPage = 1;
                  _view = CatalogWorkspaceView.materials;
                  _detail = null;
                  _detailId = null;
                });
                _controller.clearSelectedCategory();
                unawaited(_loadMaterials());
              },
              icon: const Icon(Icons.filter_alt_outlined),
              label: Text(context.tr('View materials in this category')),
            ),
          ],
        ),
      ],
    ),
  );

  Widget _detailShell<T>(
    BuildContext context, {
    required String title,
    required CatalogViewState<T> state,
    required VoidCallback retry,
    required Widget Function(T value) ready,
  }) => SafeArea(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Row(
          children: [
            BackButton(
              key: const Key('catalog-detail-back'),
              onPressed: _closeDetail,
            ),
            Expanded(
              child: Text(
                context.tr(title),
                style: Theme.of(context).textTheme.titleLarge,
              ),
            ),
          ],
        ),
        Expanded(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(16),
            child: _stateBody<T>(
              state: state,
              emptyTitle: 'Details unavailable',
              emptyMessage: 'This resource is no longer available.',
              onRetry: () async => retry(),
              ready: ready,
            ),
          ),
        ),
      ],
    ),
  );
  Widget _detailHeader(
    BuildContext context, {
    required IconData icon,
    required String eyebrow,
    required String title,
    List<Widget> pills = const [],
    bool translateEyebrow = false,
  }) => Padding(
    padding: const EdgeInsets.only(bottom: 12),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        ClipRRect(
          borderRadius: BorderRadius.circular(BpRadius.md),
          child: SizedBox.square(dimension: 72, child: BpPlate(icon: icon)),
        ),
        const SizedBox(width: 16),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                translateEyebrow ? context.tr(eyebrow) : eyebrow,
                style: Theme.of(context).textTheme.labelMedium,
              ),
              Text(title, style: Theme.of(context).textTheme.headlineSmall),
              if (pills.isNotEmpty) ...[
                const SizedBox(height: 6),
                Wrap(spacing: 8, runSpacing: 4, children: pills),
              ],
            ],
          ),
        ),
      ],
    ),
  );

  Widget _categoryRules(BuildContext context) => Container(
    padding: const EdgeInsets.all(12),
    decoration: BoxDecoration(
      color: context.bpColors.infoContainer,
      borderRadius: BorderRadius.circular(BpRadius.md),
    ),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Icon(Icons.info_outline, color: context.bpColors.secondary, size: 20),
        const SizedBox(width: 8),
        Expanded(
          child: Text(
            context.tr(
              _controller.canManage
                  ? 'Categories can be created and renamed. Categories already used by procurement records cannot be renamed, and deletion is not available.'
                  : 'Categories group materials in the shared Catalog.',
            ),
          ),
        ),
      ],
    ),
  );

  Widget _detailsCard(BuildContext context, List<(String, String)> rows) =>
      Card(
        child: Padding(
          padding: const EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              for (final (label, value) in rows) ...[
                Text(
                  context.tr(label),
                  style: Theme.of(context).textTheme.labelSmall,
                ),
                const SizedBox(height: 4),
                SelectableText(
                  value,
                  style: Theme.of(context).textTheme.bodyLarge,
                ),
                const SizedBox(height: 16),
              ],
            ],
          ),
        ),
      );

  Widget _stateBody<T>({
    required CatalogViewState<T> state,
    required String emptyTitle,
    required String emptyMessage,
    required Future<void> Function() onRetry,
    required Widget Function(T value) ready,
  }) {
    if ((state.status == CatalogViewStatus.ready ||
            state.status == CatalogViewStatus.refreshing) &&
        state.value != null) {
      return Stack(
        children: [
          ready(state.value as T),
          if (state.status == CatalogViewStatus.refreshing)
            const Positioned(
              top: 0,
              left: 0,
              right: 0,
              child: LinearProgressIndicator(),
            ),
        ],
      );
    }
    if (state.status == CatalogViewStatus.loading ||
        state.status == CatalogViewStatus.idle) {
      return Center(
        child: Semantics(
          label: 'Loading catalog',
          child: const CircularProgressIndicator(),
        ),
      );
    }
    if (state.status == CatalogViewStatus.empty) {
      return _message(Icons.search_off, emptyTitle, emptyMessage);
    }
    final searchError = state.failure?.fieldErrors['search']?.firstOrNull;
    if (state.status == CatalogViewStatus.error && searchError != null) {
      return _message(Icons.error_outline, 'Invalid search', searchError);
    }
    final denied = state.status == CatalogViewStatus.permissionDenied;
    final expired = state.status == CatalogViewStatus.sessionExpired;
    final notFound = state.failure?.status == 404;
    return _message(
      denied || expired
          ? Icons.lock_outline
          : notFound
          ? Icons.find_in_page_outlined
          : Icons.cloud_off_outlined,
      expired
          ? 'Your session has ended'
          : denied
          ? 'Catalog access unavailable'
          : notFound
          ? 'Resource not found'
          : 'Could not load the Catalog',
      expired
          ? 'Sign in again to continue.'
          : denied
          ? 'Your current roles do not include this Catalog view.'
          : notFound
          ? emptyMessage
          : 'Check your connection and try again.',
      action: denied || expired || notFound
          ? null
          : OutlinedButton.icon(
              onPressed: () => unawaited(onRetry()),
              icon: const Icon(Icons.refresh),
              label: Text(context.tr('Try again')),
            ),
    );
  }

  Widget _message(
    IconData icon,
    String title,
    String message, {
    Widget? action,
  }) => Center(
    child: Semantics(
      liveRegion: true,
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(icon, size: 40),
            const SizedBox(height: 12),
            Text(
              context.tr(title),
              style: Theme.of(context).textTheme.titleLarge,
              textAlign: TextAlign.center,
            ),
            const SizedBox(height: 8),
            Text(context.tr(message), textAlign: TextAlign.center),
            if (action != null) ...[const SizedBox(height: 16), action],
          ],
        ),
      ),
    ),
  );
}
