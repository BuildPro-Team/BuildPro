import 'dart:async';

import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../rfqs/presentation/rfq_controls.dart';
import '../data/quotation_api.dart';
import 'quotation_draft_form.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

class SupplierQuotationScreen extends StatefulWidget {
  const SupplierQuotationScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.rfqId,
  });
  final AuthController auth;
  final QuotationApi api;
  final String rfqId;

  @override
  State<SupplierQuotationScreen> createState() =>
      _SupplierQuotationScreenState();
}

class _SupplierQuotationScreenState extends State<SupplierQuotationScreen> {
  late final _read = ProjectRead<SupplierQuotationView>(
    (cancel) => widget.api.workspace(widget.rfqId, cancel),
  );
  final _write = ProjectWrite();
  bool _editing = false, _confirming = false;

  @override
  void initState() {
    super.initState();
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.dispose();
    _write.dispose();
    super.dispose();
  }

  Future<void> _save(Map<String, Object?> input) async {
    final current = _read.data;
    if (current == null) return;
    final terms = await _write.run(
      (cancel) => widget.api.save(widget.rfqId, current.terms, input, cancel),
    );
    if (!mounted || _denyWrite()) return;
    if (terms != null) {
      setState(() => _editing = false);
      _read.replace((workspace: current.workspace, terms: terms));
    }
  }

  Future<void> _reload() async {
    final latest = await _write.run(
      (cancel) => widget.api.workspace(widget.rfqId, cancel),
    );
    if (!mounted || _denyWrite()) return;
    if (latest != null) {
      if (latest.terms?.canEdit == false ||
          latest.terms == null && !latest.workspace.canCreate) {
        setState(() => _editing = false);
      }
      _read.replace(latest);
    }
  }

  Future<void> _submit(SupplierQuotationView current) async {
    if (_confirming || _write.pending) return;
    _confirming = true;
    final yes = await confirmProjectAction(
      context,
      title: 'Submit this quotation?',
      message: 'Submitting sends these terms to the buyer. Submitted terms are read-only.',
      confirm: 'Confirm submission',
    );
    _confirming = false;
    if (!mounted || !yes) return;
    final terms = await _write.run(
      (cancel) => widget.api.submit(current.terms!, cancel),
    );
    if (!mounted || _denyWrite()) return;
    if (terms != null) {
      _read.replace((workspace: current.workspace, terms: terms));
    }
  }

  bool _denyWrite() {
    if (_write.error case final error?
        when error.denied || error.status == 401) {
      setState(() => _editing = false);
      _read.fail(error);
      return true;
    }
    return false;
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Supplier quotation',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write]),
      builder: (context, _) {
        final current = _read.data;
        final terms = current?.terms;
        return SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (_read.loading)
                const Center(
                  child: CircularProgressIndicator(
                    semanticsLabel: 'Loading quotation',
                  ),
                ),
              if (_read.error case final error?) ...[
                ProjectNotice(error.message, error: true),
                OutlinedButton(
                  onPressed: _read.refresh,
                  child: Text(context.tr('Reload quotation')),
                ),
              ],
              if (current != null) ...[
                const BpEyebrow('Commercial quotation'),
                const SizedBox(height: BpSpace.sm),
                Text(
                  current.workspace.title,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                Text(
                  context.tr('{currency} · Due {rfqDeadline}', {
                    'currency': current.workspace.currency,
                    'rfqDeadline': rfqDeadline(
                      context,
                      current.workspace.deadline,
                    ),
                  }),
                ),
                const SizedBox(height: 16),
                if (_editing)
                  QuotationDraftForm(
                    workspace: current.workspace,
                    initial: terms,
                    write: _write,
                    onSave: _save,
                    onReload: _reload,
                    onClose: () {
                      setState(() => _editing = false);
                      _write.clear();
                    },
                  )
                else ...[
                  if (_write.error case final error?)
                    ProjectNotice(error.message, error: true),
                  if (terms == null)
                    ProjectNotice(
                      current.workspace.canCreate
                          ? 'You have no quotation for this RFQ.'
                          : 'The response deadline has passed.',
                    )
                  else
                    QuotationTermsPanel(terms: terms),
                  if (terms?.canEdit ?? current.workspace.canCreate)
                    OutlinedButton(
                      onPressed: _write.pending
                          ? null
                          : () {
                              _write.clear();
                              setState(() => _editing = true);
                            },
                      child: Text(
                        context.tr(
                          terms == null
                              ? 'Create draft quotation'
                              : 'Edit draft quotation',
                        ),
                      ),
                    ),
                  if (terms?.canSubmit == true)
                    FilledButton(
                      onPressed: _write.pending ? null : () => _submit(current),
                      child: Text(context.tr('Submit quotation')),
                    ),
                  TextButton(
                    onPressed: _write.pending ? null : _reload,
                    child: Text(context.tr('Reload latest quotation')),
                  ),
                ],
              ],
            ],
          ),
        );
      },
    ),
  );
}

class BuyerQuotationScreen extends StatefulWidget {
  const BuyerQuotationScreen({
    super.key,
    required this.auth,
    required this.api,
    this.rfqId,
    this.quotationId,
  });
  final AuthController auth;
  final QuotationApi api;
  final String? rfqId, quotationId;

  @override
  State<BuyerQuotationScreen> createState() => _BuyerQuotationScreenState();
}

class _BuyerQuotationScreenState extends State<BuyerQuotationScreen> {
  int _page = 1;
  late final _read = ProjectRead<BuyerQuotationView>(
    (cancel) => widget.quotationId != null
        ? widget.api.buyerDetail(widget.quotationId!, cancel)
        : widget.api.buyerList(widget.rfqId!, _page, cancel),
  );

  @override
  void initState() {
    super.initState();
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: widget.quotationId == null
        ? 'Submitted quotations'
        : 'Quotation details',
    child: AnimatedBuilder(
      animation: _read,
      builder: (context, _) {
        final view = _read.data;
        final page = view?.page;
        return SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (_read.loading)
                const Center(
                  child: CircularProgressIndicator(
                    semanticsLabel: 'Loading quotations',
                  ),
                ),
              if (_read.error case final error?) ...[
                ProjectNotice(error.message, error: true),
                OutlinedButton(
                  onPressed: _read.refresh,
                  child: Text(context.tr('Reload quotations')),
                ),
              ],
              if (view != null) ...[
                const BpEyebrow('Quotations'),
                const SizedBox(height: BpSpace.sm),
                Text(
                  view.title,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                Text(view.currency),
                if (view.cancelled)
                  const ProjectNotice(
                    'Cancelled RFQ · Submitted terms are available as history.',
                  ),
                if (view.terms case final terms?) ...[
                  Text(
                    context.tr('Supplier · {supplier}', {
                      'supplier': view.supplier,
                    }),
                  ),
                  QuotationTermsPanel(terms: terms),
                ],
                if (page != null) ...[
                  if (page.data.isEmpty)
                    const ProjectNotice('No submitted quotations.'),
                  for (final row in page.data)
                    Card(
                      child: ListTile(
                        leading: const CircleAvatar(
                          backgroundColor: BpColors.brand,
                          foregroundColor: BpColors.accent,
                          child: Icon(Icons.storefront_outlined),
                        ),
                        title: Text(row.supplier),
                        subtitle: Text(
                          context.tr(
                            '{itemCount} offered lines · Submitted {rfqDeadline}',
                            {
                              'itemCount': row.itemCount,
                              'rfqDeadline': rfqDeadline(
                                context,
                                row.submittedAt,
                              ),
                            },
                          ),
                        ),
                        trailing: const Icon(Icons.chevron_right),
                        onTap: () async {
                          await Navigator.of(context)
                              .pushNamed('/quotations/${row.id}');
                          if (mounted) await _read.refresh();
                        },
                      ),
                    ),
                  RfqPaging(
                    number: page.number,
                    pages: page.totalPages,
                    onPage: (value) {
                      _page = value;
                      unawaited(_read.refresh());
                    },
                  ),
                ],
              ],
            ],
          ),
        );
      },
    ),
  );
}

class QuotationTermsPanel extends StatelessWidget {
  const QuotationTermsPanel({super.key, required this.terms});
  final QuotationTerms terms;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      Text(
        terms.submittedAt == null ? 'Draft quotation' : 'Submitted quotation',
        style: Theme.of(context).textTheme.titleLarge,
      ),
      if (terms.submittedAt case final submitted?)
        Text(
          context.tr('Submitted {rfqDeadline}', {
            'rfqDeadline': rfqDeadline(context, submitted),
          }),
        ),
      if (terms.paymentTerms case final payment?)
        Text(context.tr('Payment terms · {payment}', {'payment': payment})),
      if (terms.items.isEmpty) ProjectNotice('No lines offered yet.'),
      for (final row in terms.items)
        Card(
          child: ListTile(
            leading: Icon(Icons.inventory_2_outlined),
            title: Text(row.materialName),
            subtitle: Text(
              context.tr('{quantity} {unit} · {price} {currency} per {unit2}', {
                    'quantity': row.quantity,
                    'unit': row.unit,
                    'price': row.price,
                    'currency': terms.currency,
                    'unit2': row.unit,
                  }) +
                  (row.days == null
                      ? ''
                      : '\n${context.tr('Estimated delivery in {days} days', {'days': row.days})}'),
            ),
          ),
        ),
    ],
  );
}
