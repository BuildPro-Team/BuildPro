import 'dart:async';

import 'package:flutter/material.dart';

import '../../authentication/data/authenticated_transport.dart';
import '../../material_management/application/material_catalog_validation.dart';
import '../../material_management/data/material_catalog_api.dart';
import '../../material_management/data/material_catalog_models.dart';
import '../../material_management/data/material_catalog_query.dart';
import '../../project_management/presentation/project_controls.dart';
import '../application/supplier_task.dart';
import '../data/supplier_input.dart';
import '../data/supplier_models.dart';
import '../../../core/l10n/app_language.dart';

class SupplierProblem extends StatelessWidget {
  const SupplierProblem(this.error, {super.key, this.onRetry});
  final Object error;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      ProjectNotice(supplierFailureText(error), error: true),
      if (onRetry != null)
        OutlinedButton(onPressed: onRetry, child: Text(context.tr('Retry'))),
    ],
  );
}

class SupplierPager extends StatelessWidget {
  const SupplierPager({super.key, required this.page, required this.onPage});
  final PageMetadata page;
  final ValueChanged<int> onPage;

  @override
  Widget build(BuildContext context) {
    if (page.totalPages < 2) return const SizedBox.shrink();
    return Wrap(
      spacing: 12,
      runSpacing: 8,
      crossAxisAlignment: WrapCrossAlignment.center,
      children: [
        OutlinedButton(
          onPressed: page.number > 1 ? () => onPage(page.number - 1) : null,
          child: Text(context.tr('Previous')),
        ),
        Semantics(
          liveRegion: true,
          child: Text(
            context.tr('Page {number} of {totalPages}', {
              'number': page.number,
              'totalPages': page.totalPages,
            }),
          ),
        ),
        OutlinedButton(
          onPressed: page.number < page.totalPages && page.number < 10000
              ? () => onPage(page.number + 1)
              : null,
          child: Text(context.tr('Next')),
        ),
      ],
    );
  }
}

class SupplierPagedList<T> extends StatefulWidget {
  const SupplierPagedList({
    super.key,
    required this.searchLabel,
    required this.empty,
    required this.catalog,
    required this.load,
    required this.itemBuilder,
    this.refresh = 0,
  });
  final String searchLabel;
  final String empty;
  final MaterialCatalogApi catalog;
  final Future<CatalogPage<T>> Function(SupplierQuery, RequestCancellation)
  load;
  final Widget Function(BuildContext, T) itemBuilder;
  final int refresh;

  @override
  State<SupplierPagedList<T>> createState() => _SupplierPagedListState<T>();
}

class _SupplierPagedListState<T> extends State<SupplierPagedList<T>> {
  final _search = TextEditingController();
  final _read = SupplierTask<CatalogPage<T>>();
  SupplierQuery _query = const SupplierQuery();
  CatalogChoice? _material;
  CatalogChoice? _category;
  String? _availability;
  String? _searchError;

  @override
  void initState() {
    super.initState();
    _load(_query);
  }

  @override
  void didUpdateWidget(covariant SupplierPagedList<T> oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.refresh != widget.refresh) _load(_query);
  }

  void _load(SupplierQuery query) {
    _query = query;
    unawaited(_read.run((cancel) => widget.load(query, cancel)));
  }

  void _apply() {
    final query = SupplierQuery(
      search: _search.text,
      materialId: _material?.id,
      categoryId: _category?.id,
      availability: _availability,
    );
    try {
      query.parameters();
    } on SupplierInputError catch (failure) {
      setState(() => _searchError = failure.message);
      // The invalid input must not continue rendering results from another search.
      _loadError(failure);
      return;
    }
    setState(() => _searchError = null);
    _load(query);
  }

  void _loadError(SupplierInputError failure) {
    unawaited(_read.run((_) => Future.error(failure)));
  }

  @override
  void dispose() {
    _search.dispose();
    _read.dispose();
    super.dispose();
  }

  int get _activeFilters =>
      (_availability == null ? 0 : 1) +
      (_material == null ? 0 : 1) +
      (_category == null ? 0 : 1);

  /// Filters open in a bottom sheet so the result list keeps the screen on small phones.
  Future<void> _openFilters() async {
    var availability = _availability;
    var material = _material;
    var category = _category;
    final filters =
        await showModalBottomSheet<(String?, CatalogChoice?, CatalogChoice?)>(
          context: context,
          useRootNavigator: false,
          isScrollControlled: true,
          builder: (sheet) => StatefulBuilder(
            builder: (sheet, setSheet) {
              return SafeArea(
                child: SingleChildScrollView(
                  padding: EdgeInsets.fromLTRB(
                    20,
                    0,
                    20,
                    20 + MediaQuery.viewInsetsOf(sheet).bottom,
                  ),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        sheet.tr('Listing filters'),
                        style: Theme.of(sheet).textTheme.titleLarge,
                      ),
                      const SizedBox(height: 16),
                      SupplierAvailabilityChoice(
                        value: availability ?? '',
                        filter: true,
                        onChanged: (value) => setSheet(
                          () => availability = value.isEmpty ? null : value,
                        ),
                      ),
                      const SizedBox(height: 12),
                      CatalogChoiceButton(
                        value: material,
                        catalog: widget.catalog,
                        onChanged: (value) => setSheet(() => material = value),
                      ),
                      CatalogChoiceButton(
                        value: category,
                        catalog: widget.catalog,
                        category: true,
                        onChanged: (value) => setSheet(() => category = value),
                      ),
                      const SizedBox(height: 16),
                      FilledButton(
                        onPressed: () =>
                            Navigator.of(sheet)
                                .pop((availability, material, category)),
                        child: Text(sheet.tr('Apply filters')),
                      ),
                      TextButton(
                        onPressed: () => Navigator.of(sheet).pop(),
                        child: Text(sheet.tr('Cancel')),
                      ),
                    ],
                  ),
                ),
              );
            },
          ),
        );
    if (!mounted || filters == null) return;
    final (appliedAvailability, appliedMaterial, appliedCategory) = filters;
    setState(() {
      _availability = appliedAvailability;
      _material = appliedMaterial;
      _category = appliedCategory;
    });
    _apply();
  }

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      TextField(
        controller: _search,
        decoration: InputDecoration(
          labelText: context.tr(widget.searchLabel),
          errorText: _searchError,
          border: const OutlineInputBorder(),
        ),
        textInputAction: TextInputAction.search,
        onSubmitted: (_) => _apply(),
        onChanged: (_) {
          if (_searchError != null) setState(() => _searchError = null);
        },
      ),
      const SizedBox(height: 8),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        crossAxisAlignment: WrapCrossAlignment.center,
        children: [
          OutlinedButton.icon(
            onPressed: _openFilters,
            icon: const Icon(Icons.tune),
            label: Text(
              _activeFilters == 0
                  ? context.tr('Listing filters')
                  : '${context.tr('Listing filters')} · $_activeFilters',
            ),
          ),
          FilledButton.tonal(
            onPressed: _apply,
            child: Text(context.tr('Apply filters')),
          ),
        ],
      ),
      const SizedBox(height: 12),
      ListenableBuilder(
        listenable: _read,
        builder: (context, _) {
          if (_read.pending) {
            return const LinearProgressIndicator(
              semanticsLabel: 'Loading supplier results',
            );
          }
          if (_read.error case final error?) {
            if (error is SupplierInputError) {
              return const ProjectNotice(
                'Correct the search and apply filters again.',
              );
            }
            return SupplierProblem(error, onRetry: () => _load(_query));
          }
          final result = _read.data;
          if (result == null) return const SizedBox.shrink();
          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (result.data.isEmpty) ProjectNotice(widget.empty),
              for (final row in result.data) widget.itemBuilder(context, row),
              SupplierPager(
                page: result.page,
                onPage: (page) => _load(_query.withPage(page)),
              ),
            ],
          );
        },
      ),
    ],
  );
}

class SupplierAvailabilityChoice extends StatelessWidget {
  const SupplierAvailabilityChoice({
    super.key,
    required this.value,
    required this.onChanged,
    this.filter = false,
    this.error,
  });
  final String value;
  final ValueChanged<String>? onChanged;
  final bool filter;
  final String? error;

  @override
  Widget build(BuildContext context) => InputDecorator(
    decoration: InputDecoration(
      labelText: context.tr(
        filter ? 'Availability filter' : 'Listing availability',
      ),
      errorText: error,
      border: const OutlineInputBorder(),
    ),
    child: DropdownButtonHideUnderline(
      child: DropdownButton<String>(
        isExpanded: true,
        value: value,
        onChanged: onChanged == null
            ? null
            : (value) {
                if (value != null) onChanged!(value);
              },
        items: [
          DropdownMenuItem(
            value: '',
            child: Text(
              context.tr(filter ? 'Any availability' : 'Unspecified'),
            ),
          ),
          for (final option in SupplierAvailability.values)
            DropdownMenuItem(
              value: option.code,
              child: Text(context.tr(option.label)),
            ),
          if (filter)
            DropdownMenuItem(
              value: 'UNSPECIFIED',
              child: Text(context.tr('Unspecified')),
            ),
        ],
      ),
    ),
  );
}

class CatalogChoiceButton extends StatelessWidget {
  const CatalogChoiceButton({
    super.key,
    required this.value,
    required this.catalog,
    required this.onChanged,
    this.category = false,
    this.required = false,
    this.error,
  });
  final CatalogChoice? value;
  final MaterialCatalogApi catalog;
  final ValueChanged<CatalogChoice?>? onChanged;
  final bool category;
  final bool required;
  final String? error;

  @override
  Widget build(BuildContext context) {
    final noun = category ? 'category' : 'material';
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Wrap(
          spacing: 8,
          children: [
            OutlinedButton(
              onPressed: onChanged == null
                  ? null
                  : () async {
                      final choice = await showModalBottomSheet<CatalogChoice>(
                        context: context,
                        useRootNavigator: false,
                        isScrollControlled: true,
                        useSafeArea: true,
                        builder: (_) => _CatalogChoices(
                          catalog: catalog,
                          category: category,
                        ),
                      );
                      if (context.mounted && choice != null) onChanged!(choice);
                    },
              child: Text(
                value == null
                    ? context.tr(
                        required ? 'Choose {noun} (required)' : 'Choose {noun}',
                        {'noun': context.tr(noun)},
                      )
                    : context.tr('Change {noun}: {name}', {
                        'noun': context.tr(noun),
                        'name': value!.name,
                      }),
              ),
            ),
            if (!required && value != null)
              TextButton(
                onPressed: onChanged == null ? null : () => onChanged!(null),
                child: Text(
                  context.tr('Clear {noun}', {'noun': context.tr(noun)}),
                ),
              ),
          ],
        ),
        if (error != null) ProjectNotice(error!, error: true),
      ],
    );
  }
}

class _CatalogChoices extends StatefulWidget {
  const _CatalogChoices({required this.catalog, required this.category});
  final MaterialCatalogApi catalog;
  final bool category;

  @override
  State<_CatalogChoices> createState() => _CatalogChoicesState();
}

class _CatalogChoicesState extends State<_CatalogChoices> {
  final _search = TextEditingController();
  final _lookup = SupplierTask<CatalogPage<CatalogChoice>>();
  String? _keyword;
  int _page = 1;

  @override
  void initState() {
    super.initState();
    _load(1);
  }

  void _load(int page) {
    _page = page;
    unawaited(
      _lookup.run(
        (cancel) => runCatalogLookup(cancel, (lookupCancel) async {
          if (widget.category) {
            final result = await widget.catalog.getCategories(
              CategoryQuery(search: _keyword, page: page, pageSize: 15),
              lookupCancel,
            );
            return CatalogPage(
              page: result.page,
              data: result.data
                  .map((row) => (id: row.materialCategoryId, name: row.name))
                  .toList(),
            );
          }
          final result = await widget.catalog.getMaterials(
            MaterialQuery(search: _keyword, page: page, pageSize: 15),
            lookupCancel,
          );
          return CatalogPage(
            page: result.page,
            data: result.data
                .map((row) => (id: row.materialId, name: row.name))
                .toList(),
          );
        }),
      ),
    );
  }

  void _apply() {
    try {
      _keyword = widget.category
          ? MaterialCatalogValidation.categorySearch(_search.text)
          : SupplierInput.search(_search.text);
      _load(1);
    } on CatalogValidationException catch (failure) {
      unawaited(
        _lookup.run(
          (_) => Future.error(SupplierInputError('search', failure.message)),
        ),
      );
    } on SupplierInputError catch (failure) {
      unawaited(_lookup.run((_) => Future.error(failure)));
    }
  }

  @override
  void dispose() {
    _search.dispose();
    _lookup.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final noun = widget.category ? 'category' : 'material';
    return FractionallySizedBox(
      heightFactor: .9,
      child: Padding(
        padding: EdgeInsets.fromLTRB(
          16,
          16,
          16,
          MediaQuery.viewInsetsOf(context).bottom + 12,
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              context.tr('Choose a {noun}', {'noun': context.tr(noun)}),
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 8),
            TextField(
              controller: _search,
              decoration: InputDecoration(
                labelText: context.tr('Search by {noun} name', {
                  'noun': context.tr(noun),
                }),
              ),
              textInputAction: TextInputAction.search,
              onSubmitted: (_) => _apply(),
            ),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton(
                onPressed: _apply,
                child: Text(context.tr('Search options')),
              ),
            ),
            Expanded(
              child: ListenableBuilder(
                listenable: _lookup,
                builder: (context, _) {
                  if (_lookup.pending) {
                    return const Center(
                      child: CircularProgressIndicator(
                        semanticsLabel: 'Loading options',
                      ),
                    );
                  }
                  if (_lookup.error case final error?) {
                    return ListView(
                      children: [
                        SupplierProblem(
                          error,
                          onRetry: error is SupplierInputError
                              ? null
                              : () => _load(_page),
                        ),
                      ],
                    );
                  }
                  final result = _lookup.data;
                  if (result == null || result.data.isEmpty) {
                    return const ProjectNotice('No matching options.');
                  }
                  return ListView(
                    children: [
                      for (final item in result.data)
                        ListTile(
                          title: Text(item.name),
                          onTap: () => Navigator.of(context).pop(item),
                        ),
                      SupplierPager(page: result.page, onPage: _load),
                    ],
                  );
                },
              ),
            ),
          ],
        ),
      ),
    );
  }
}
