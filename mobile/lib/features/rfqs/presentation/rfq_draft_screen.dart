import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../material_management/data/material_catalog_models.dart';
import '../../material_requests/data/material_request_models.dart'
    show quantityError;
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../supplier_catalog/data/supplier_catalog_api.dart';
import '../../supplier_catalog/data/supplier_input.dart';
import '../../supplier_catalog/data/supplier_models.dart';
import '../data/rfq_api.dart';
import 'rfq_controls.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';
import '../../../shared/theme/build_pro_tokens.dart';

class RfqDraftScreen extends StatefulWidget {
  const RfqDraftScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.suppliers,
    required this.projectId,
    this.initial,
  });
  final AuthController auth;
  final RfqApi api;
  final SupplierCatalogApi suppliers;
  final String projectId;
  final RfqDetail? initial;

  @override
  State<RfqDraftScreen> createState() => _RfqDraftScreenState();
}

class _RfqDraftScreenState extends State<RfqDraftScreen> {
  var _form = GlobalKey<FormState>();
  final _write = ProjectWrite();
  final _title = TextEditingController();
  final _currency = TextEditingController();
  DateTime? _deadline;
  late RfqDetail? _current = widget.initial;
  final _search = TextEditingController();
  String? _supplierSearch;
  String? _localError;
  bool _accessLost = false;
  int _demandPage = 1, _supplierPage = 1;
  final _selected =
      <
        String,
        ({String label, String request, String unit, String quantity})
      >{};
  final _invites = <String, String>{};
  late final _demand = ProjectRead<ProjectPage<RfqDemand>>(
    (cancel) => widget.api.demand(widget.projectId, _demandPage, cancel),
  );
  late final _suppliers = ProjectRead<CatalogPage<BuyerSupplier>>(
    _loadSuppliers,
  );

  Future<CatalogPage<BuyerSupplier>> _loadSuppliers(
    RequestCancellation cancel,
  ) async {
    try {
      return await widget.suppliers.directory(
        SupplierQuery(search: _supplierSearch, page: _supplierPage),
        cancel,
      );
    } on ResourceFailure catch (error) {
      throw RfqFailure(status: error.status, code: error.code);
    } on SupplierInputError {
      throw const RfqFailure(status: 422);
    }
  }

  @override
  void initState() {
    super.initState();
    final initial = widget.initial;
    if (initial != null) _loadDraft(initial);
    unawaited(_demand.refresh());
    unawaited(_suppliers.refresh());
  }

  void _loadDraft(RfqDetail draft) {
    _current = draft;
    _title.text = draft.summary.title;
    _currency.text = draft.summary.currency;
    _deadline = draft.summary.deadline;
    _selected.clear();
    final materials = {for (final item in draft.items) item.id: item};
    for (final row in draft.sources) {
      final item = materials[row.lineId];
      _selected[row.id] = (
        label: item?.name ?? 'Approved demand',
        request: row.requestId,
        unit: item?.unit ?? '',
        quantity: row.quantity,
      );
    }
    _invites
      ..clear()
      ..addEntries(draft.suppliers.map((row) => MapEntry(row.id, row.name)));
  }

  @override
  void dispose() {
    _title.dispose();
    _currency.dispose();
    _search.dispose();
    _demand.dispose();
    _suppliers.dispose();
    _write.dispose();
    super.dispose();
  }

  Future<void> _pickDeadline() async {
    final now = DateTime.now();
    final previous = _deadline?.toLocal() ?? now;
    final date = await showDatePicker(
      context: context,
      useRootNavigator: false,
      initialDate: previous.isBefore(now) ? now : previous,
      firstDate: now,
      lastDate: DateTime(9999, 12, 31),
    );
    if (!mounted || date == null) return;
    final time = await showTimePicker(
      context: context,
      useRootNavigator: false,
      initialTime: TimeOfDay.fromDateTime(previous),
    );
    if (!mounted || time == null) return;
    setState(
      () => _deadline = DateTime(
        date.year,
        date.month,
        date.day,
        time.hour,
        time.minute,
      ).toUtc(),
    );
  }

  Future<void> _save() async {
    if (_write.pending) return;
    final valid = _form.currentState?.validate() ?? false;
    final deadline = _deadline;
    if (!valid || deadline == null || !deadline.isAfter(DateTime.now())) {
      setState(
        () => _localError =
            'Check the draft fields and choose a future response deadline.',
      );
      return;
    }
    if (_selected.length > 200 || _invites.length > 100) {
      setState(
        () => _localError = 'Choose up to 200 source lines and 100 suppliers.',
      );
      return;
    }
    FocusScope.of(context).unfocus();
    setState(() => _localError = null);
    final result = await _write.run(
      (cancel) => widget.api.save(widget.projectId, _current, {
        'title': trimProjectText(_title.text),
        'currencyCode': _currency.text.trim().toUpperCase(),
        'submissionDeadline': deadline.toIso8601String(),
        'sources': [
          for (final row in _selected.entries)
            {
              'materialRequestItemId': row.key,
              'allocatedQuantity': row.value.quantity,
            },
        ],
        'supplierIds': _invites.keys.toList(),
      }, cancel),
    );
    if (!mounted) return;
    if (result != null) {
      Navigator.of(context).pop(result);
    } else if (_write.error case final failure?
        when failure.denied || failure.status == 401) {
      setState(() => _accessLost = true);
    }
  }

  Future<void> _reload() async {
    final current = _current;
    if (current == null || _write.pending) return;
    final reload = await confirmProjectAction(
      context,
      title: 'Reload latest RFQ',
      message: 'Reloading replaces your unsaved RFQ changes with the saved draft.',
      confirm: 'Reload',
    );
    if (!mounted || !reload) return;
    final result = await _write.run(
      (cancel) => widget.api.detail(current.summary.id, cancel, buyer: true),
    );
    if (!mounted) return;
    if (result != null && !result.canEdit) {
      Navigator.of(context).pop(result);
    } else if (result != null) {
      setState(() {
        _loadDraft(result);
        _form = GlobalKey<FormState>();
        _localError = null;
      });
      unawaited(_demand.refresh());
      unawaited(_suppliers.refresh());
    } else if (_write.error case final failure?
        when failure.denied || failure.status == 401) {
      setState(() => _accessLost = true);
    }
  }

  void _searchSuppliers() {
    final entered = _search.text.trim();
    _supplierSearch = entered.isEmpty ? null : entered;
    _supplierPage = 1;
    unawaited(_suppliers.refresh());
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: widget.initial == null ? 'Create RFQ draft' : 'Edit RFQ draft',
    child: AnimatedBuilder(
      animation: Listenable.merge([_demand, _suppliers, _write]),
      builder: (context, _) {
        if (_accessLost || _demand.error?.denied == true) {
          return const Padding(
            padding: EdgeInsets.all(20),
            child: ProjectNotice(
              'This RFQ or Project is unavailable to your account.',
              error: true,
            ),
          );
        }
        return Form(
          key: _form,
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _StepCard(
                  step: 1,
                  title: 'RFQ terms',
                  subtitle: 'Title, currency and response deadline. The currency is locked when the RFQ is issued.',
                  children: [
                    TextFormField(
                      controller: _title,
                      enabled: !_write.pending,
                      maxLength: 160,
                      decoration: InputDecoration(
                        labelText: context.tr('Title'),
                        prefixIcon: const Icon(Icons.title),
                      ),
                      validator: (value) => (value ?? '').trim().isEmpty
                          ? context.tr('Enter a title.')
                          : null,
                    ),
                    TextFormField(
                      controller: _currency,
                      enabled: !_write.pending,
                      maxLength: 3,
                      textCapitalization: TextCapitalization.characters,
                      inputFormatters: [
                        FilteringTextInputFormatter.allow(RegExp('[a-zA-Z]')),
                      ],
                      decoration: InputDecoration(
                        labelText: context.tr('Currency (ISO 4217)'),
                        hintText: context.tr('USD, ILS, EUR or JOD'),
                        prefixIcon: const Icon(Icons.payments_outlined),
                      ),
                      validator: (value) =>
                          !RegExp(r'^[A-Za-z]{3}$').hasMatch(value ?? '')
                          ? context.tr('Enter a three-letter currency code.')
                          : null,
                    ),
                    OutlinedButton.icon(
                      onPressed: _write.pending ? null : _pickDeadline,
                      icon: const Icon(Icons.event_outlined),
                      label: Text(
                        _deadline == null
                            ? context.tr('Choose response deadline')
                            : '${context.tr('Response deadline')} · ${rfqDeadline(context, _deadline!)}',
                      ),
                    ),
                  ],
                ),
                _StepCard(
                  step: 2,
                  title: 'Approved demand',
                  subtitle: 'Choose approved request lines from this Project and their quantities.',
                  children: [
                    ..._demandControls(),
                    if (_selected.isNotEmpty)
                      Padding(
                        padding: const EdgeInsets.only(top: 12, bottom: 8),
                        child: Text(
                          context.tr('Allocated quantities'),
                          style: Theme.of(context).textTheme.titleSmall,
                        ),
                      ),
                    for (final row in _selected.entries)
                      Container(
                        margin: const EdgeInsets.only(bottom: 8),
                        padding: const EdgeInsets.fromLTRB(12, 12, 4, 4),
                        decoration: BoxDecoration(
                          color: context.bpColors.surfaceSubtle,
                          borderRadius: BorderRadius.circular(BpRadius.md),
                        ),
                        child: Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Expanded(
                              child: TextFormField(
                                key: ValueKey(row.key),
                                initialValue: row.value.quantity,
                                enabled: !_write.pending,
                                textDirection: TextDirection.ltr,
                                decoration: InputDecoration(
                                  labelText: context.tr(
                                    'Quantity for {name} ({unit})',
                                    {
                                      'name': row.value.label,
                                      'unit': row.value.unit,
                                    },
                                  ),
                                  helperText:
                                      '${context.tr('Request')} ${row.value.request.substring(0, 8)}',
                                  prefixIcon: const Icon(Icons.scale_outlined),
                                ),
                                keyboardType:
                                    const TextInputType.numberWithOptions(
                                      decimal: true,
                                    ),
                                maxLength: 19,
                                validator: quantityError,
                                onChanged: (quantity) => _selected[row.key] = (
                                  label: row.value.label,
                                  request: row.value.request,
                                  unit: row.value.unit,
                                  quantity: quantity,
                                ),
                              ),
                            ),
                            IconButton(
                              tooltip: context.tr('Remove {label}', {
                                'label': row.value.label,
                              }),
                              onPressed: _write.pending
                                  ? null
                                  : () => setState(
                                      () => _selected.remove(row.key),
                                    ),
                              icon: const Icon(Icons.close),
                            ),
                          ],
                        ),
                      ),
                  ],
                ),
                _StepCard(
                  step: 3,
                  title: 'Invited suppliers',
                  subtitle: 'Choose active suppliers. Invitations are sent only when the RFQ is issued.',
                  children: [
                    TextField(
                      controller: _search,
                      enabled: !_write.pending,
                      maxLength: 200,
                      textInputAction: TextInputAction.search,
                      onSubmitted: (_) => _searchSuppliers(),
                      decoration: InputDecoration(
                        labelText: context.tr('Search suppliers'),
                        suffixIcon: IconButton(
                          tooltip: context.tr('Search suppliers'),
                          onPressed: _write.pending ? null : _searchSuppliers,
                          icon: const Icon(Icons.search),
                        ),
                      ),
                    ),
                    ..._supplierControls(),
                    for (final row in _invites.entries)
                      ListTile(
                        contentPadding: EdgeInsets.zero,
                        leading: const Icon(Icons.storefront_outlined),
                        title: Text(row.value),
                        trailing: IconButton(
                          tooltip: context.tr('Remove {value}', {
                            'value': row.value,
                          }),
                          onPressed: _write.pending
                              ? null
                              : () => setState(() => _invites.remove(row.key)),
                          icon: const Icon(Icons.close),
                        ),
                      ),
                  ],
                ),
                BpSection(
                  title: 'Sourcing Draft',
                  subtitle: 'Saving does not notify suppliers. Issuing is a separate, confirmed step.',
                  children: [
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        BpStatusPill(
                          '${_selected.length} ${context.tr('Approved lines')}',
                          tone: BpTone.info,
                        ),
                        BpStatusPill(
                          '${_invites.length} ${context.tr('Invited suppliers')}',
                          tone: BpTone.info,
                        ),
                      ],
                    ),
                  ],
                ),
                if (_localError case final error?)
                  ProjectNotice(error, error: true),
                if (_write.error case final error?) ...[
                  ProjectNotice(error.message, error: true),
                  if (_current != null)
                    OutlinedButton(
                      onPressed: _write.pending ? null : _reload,
                      child: Text(context.tr('Reload latest RFQ')),
                    ),
                ],
                BpFormActions(
                  primary: FilledButton(
                    onPressed: _write.pending ? null : _save,
                    child: Text(
                      context.tr(_write.pending ? 'Saving…' : 'Save draft'),
                    ),
                  ),
                ),
              ],
            ),
          ),
        );
      },
    ),
  );

  List<Widget> _demandControls() {
    final page = _demand.data;
    return [
      if (_demand.loading)
        Center(
          child: CircularProgressIndicator(
            semanticsLabel: 'Loading approved demand',
          ),
        ),
      if (_demand.error case final error?) ...[
        ProjectNotice(error.message, error: true),
        TextButton(
          onPressed: _demand.refresh,
          child: Text(context.tr('Reload approved demand')),
        ),
      ],
      if (page != null) ...[
        if (page.data.isEmpty)
          ProjectNotice('No approved Material Request items.'),
        for (final row in page.data)
          CheckboxListTile(
            contentPadding: EdgeInsets.zero,
            secondary: Icon(Icons.inventory_2_outlined),
            title: Text(row.name),
            subtitle: Text(
              '${context.tr('{available} {unit} available of {approved}', {'available': row.available, 'unit': row.unit, 'approved': row.approved})}'
              ' · ${context.tr('Request')} ${row.requestId.substring(0, 8)}'
              '${row.specification == null ? '' : ' · ${row.specification}'}',
            ),
            value: _selected.containsKey(row.id),
            onChanged: _write.pending
                ? null
                : (checked) => setState(() {
                    if (checked == true) {
                      _selected[row.id] = (
                        label: row.name,
                        request: row.requestId,
                        unit: row.unit,
                        quantity: quantityError(row.available) == null
                            ? row.available
                            : '',
                      );
                    } else {
                      _selected.remove(row.id);
                    }
                  }),
          ),
        RfqPaging(
          number: page.number,
          pages: page.totalPages,
          onPage: (value) {
            _demandPage = value;
            unawaited(_demand.refresh());
          },
        ),
      ],
    ];
  }

  List<Widget> _supplierControls() {
    final page = _suppliers.data;
    return [
      if (_suppliers.loading)
        const Center(
          child: CircularProgressIndicator(semanticsLabel: 'Loading suppliers'),
        ),
      if (_suppliers.error case final error?) ...[
        ProjectNotice(error.message, error: true),
        TextButton(
          onPressed: _suppliers.refresh,
          child: Text(context.tr('Reload suppliers')),
        ),
      ],
      if (page != null) ...[
        if (page.data.isEmpty)
          const ProjectNotice('No active suppliers match.'),
        for (final row in page.data)
          CheckboxListTile(
            contentPadding: EdgeInsets.zero,
            title: Text(row.name),
            value: _invites.containsKey(row.id),
            onChanged: _write.pending
                ? null
                : (checked) => setState(() {
                    if (checked == true) {
                      _invites[row.id] = row.name;
                    } else {
                      _invites.remove(row.id);
                    }
                  }),
          ),
        RfqPaging(
          number: page.page.number,
          pages: page.page.totalPages,
          onPage: (value) {
            _supplierPage = value;
            unawaited(_suppliers.refresh());
          },
        ),
      ],
    ];
  }
}

/// Numbered composition step: groups one stage of the RFQ draft in its own card.
class _StepCard extends StatelessWidget {
  const _StepCard({
    required this.step,
    required this.title,
    required this.subtitle,
    required this.children,
  });
  final int step;
  final String title;
  final String subtitle;
  final List<Widget> children;
  @override
  Widget build(BuildContext context) => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              CircleAvatar(
                radius: 16,
                backgroundColor: BpColors.accent,
                foregroundColor: BpColors.brand,
                child: Text(
                  '$step',
                  style: const TextStyle(fontWeight: FontWeight.w700),
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Semantics(
                      header: true,
                      child: Text(
                        context.tr(title),
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                    ),
                    Text(
                      context.tr(subtitle),
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 12),
          ...children,
        ],
      ),
    ),
  );
}
