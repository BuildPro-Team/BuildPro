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
  final _form = GlobalKey<FormState>();
  final _write = ProjectWrite();
  late final _title = TextEditingController(
    text: widget.initial?.summary.title,
  );
  late final _currency = TextEditingController(
    text: widget.initial?.summary.currency,
  );
  late DateTime? _deadline = widget.initial?.summary.deadline;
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
    if (initial != null) {
      final materials = {for (final item in initial.items) item.id: item};
      for (final row in initial.sources) {
        final item = materials[row.lineId];
        _selected[row.id] = (
          label: item?.name ?? 'Approved demand',
          request: row.requestId,
          unit: item?.unit ?? '',
          quantity: row.quantity,
        );
      }
      for (final row in initial.suppliers) {
        _invites[row.id] = row.name;
      }
    }
    unawaited(_demand.refresh());
    unawaited(_suppliers.refresh());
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
    if (current == null) return;
    final result = await _write.run(
      (cancel) => widget.api.detail(current.summary.id, cancel, buyer: true),
    );
    if (!mounted) return;
    if (result != null && !result.canEdit) {
      Navigator.of(context).pop(result);
    } else if (result != null) {
      setState(() => _current = result);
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
        final heading = Theme.of(context).textTheme.titleLarge;
        return Form(
          key: _form,
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                TextFormField(
                  controller: _title,
                  enabled: !_write.pending,
                  maxLength: 160,
                  decoration: const InputDecoration(labelText: 'Title'),
                  validator: (value) =>
                      (value ?? '').trim().isEmpty ? 'Enter a title.' : null,
                ),
                TextFormField(
                  controller: _currency,
                  enabled: !_write.pending,
                  maxLength: 3,
                  textCapitalization: TextCapitalization.characters,
                  inputFormatters: [
                    FilteringTextInputFormatter.allow(RegExp('[a-zA-Z]')),
                  ],
                  decoration: const InputDecoration(
                    labelText: 'Currency (ISO 4217)',
                    hintText: 'USD, ILS, EUR or JOD',
                  ),
                  validator: (value) =>
                      !RegExp(r'^[A-Za-z]{3}$').hasMatch(value ?? '')
                      ? 'Enter a three-letter currency code.'
                      : null,
                ),
                OutlinedButton.icon(
                  onPressed: _write.pending ? null : _pickDeadline,
                  icon: const Icon(Icons.event_outlined),
                  label: Text(
                    _deadline == null
                        ? 'Choose response deadline'
                        : 'Response deadline · ${rfqDeadline(context, _deadline!)}',
                  ),
                ),
                const SizedBox(height: 20),
                Text('Approved demand', style: heading),
                ..._demandControls(),
                for (final row in _selected.entries)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 8),
                    child: Row(
                      children: [
                        Expanded(
                          child: TextFormField(
                            key: ValueKey(row.key),
                            initialValue: row.value.quantity,
                            enabled: !_write.pending,
                            decoration: InputDecoration(
                              labelText:
                                  'Quantity for ${row.value.label} (${row.value.unit})',
                              helperText:
                                  'Request ${row.value.request.substring(0, 8)}',
                            ),
                            keyboardType: const TextInputType.numberWithOptions(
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
                          tooltip: 'Remove ${row.value.label}',
                          onPressed: _write.pending
                              ? null
                              : () => setState(() => _selected.remove(row.key)),
                          icon: const Icon(Icons.close),
                        ),
                      ],
                    ),
                  ),
                const SizedBox(height: 20),
                Text('Invited suppliers', style: heading),
                TextField(
                  controller: _search,
                  enabled: !_write.pending,
                  maxLength: 200,
                  textInputAction: TextInputAction.search,
                  onSubmitted: (_) => _searchSuppliers(),
                  decoration: InputDecoration(
                    labelText: 'Search suppliers',
                    suffixIcon: IconButton(
                      tooltip: 'Search suppliers',
                      onPressed: _write.pending ? null : _searchSuppliers,
                      icon: const Icon(Icons.search),
                    ),
                  ),
                ),
                ..._supplierControls(),
                for (final row in _invites.entries)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(row.value),
                    trailing: IconButton(
                      tooltip: 'Remove ${row.value}',
                      onPressed: _write.pending
                          ? null
                          : () => setState(() => _invites.remove(row.key)),
                      icon: const Icon(Icons.close),
                    ),
                  ),
                if (_localError case final error?)
                  ProjectNotice(error, error: true),
                if (_write.error case final error?) ...[
                  ProjectNotice(error.message, error: true),
                  if (_current != null)
                    OutlinedButton(
                      onPressed: _write.pending ? null : _reload,
                      child: const Text('Reload latest RFQ'),
                    ),
                ],
                FilledButton(
                  onPressed: _write.pending ? null : _save,
                  child: Text(_write.pending ? 'Saving…' : 'Save draft'),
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
        const Center(
          child: CircularProgressIndicator(
            semanticsLabel: 'Loading approved demand',
          ),
        ),
      if (_demand.error case final error?) ...[
        ProjectNotice(error.message, error: true),
        TextButton(
          onPressed: _demand.refresh,
          child: const Text('Reload approved demand'),
        ),
      ],
      if (page != null) ...[
        if (page.data.isEmpty)
          const ProjectNotice('No approved Material Request items.'),
        for (final row in page.data)
          CheckboxListTile(
            contentPadding: EdgeInsets.zero,
            title: Text(row.name),
            subtitle: Text(
              '${row.available} ${row.unit} available of ${row.approved} '
              '· Request ${row.requestId.substring(0, 8)}'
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
          child: const Text('Reload suppliers'),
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
