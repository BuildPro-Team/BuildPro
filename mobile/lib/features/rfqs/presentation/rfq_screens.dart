import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../supplier_catalog/data/supplier_catalog_api.dart';
import '../data/rfq_api.dart';
import 'rfq_controls.dart';
import 'rfq_draft_screen.dart';
import '../../../shared/widgets/bp_status.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

class RfqListScreen extends StatefulWidget {
  const RfqListScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.suppliers,
    this.projectId,
  });
  final AuthController auth;
  final RfqApi api;
  final SupplierCatalogApi suppliers;
  final String? projectId;

  @override
  State<RfqListScreen> createState() => _RfqListScreenState();
}

class _RfqListScreenState extends State<RfqListScreen> {
  int _page = 1;
  late final _read = ProjectRead<RfqListPage>(
    (cancel) => widget.api.list(widget.projectId, _page, cancel),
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

  Future<void> _open(String id) async {
    final buyer = widget.projectId != null;
    await Navigator.of(context)
        .pushNamed('${buyer ? '' : '/supplier'}/rfqs/$id');
    if (mounted) await _read.refresh();
  }

  Future<void> _create() async {
    final saved = await Navigator.of(context).push<RfqDetail>(
      MaterialPageRoute(
        builder: (_) => RfqDraftScreen(
          auth: widget.auth,
          api: widget.api,
          suppliers: widget.suppliers,
          projectId: widget.projectId!,
        ),
      ),
    );
    if (!mounted) return;
    if (saved != null) await _open(saved.summary.id);
  }

  @override
  Widget build(BuildContext context) {
    final buyer = widget.projectId != null;
    return ProjectFrame(
      auth: widget.auth,
      title: buyer ? 'Project RFQs' : 'RFQ invitations',
      child: AnimatedBuilder(
        animation: _read,
        builder: (context, _) {
          final page = _read.data?.rfqs;
          return SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (_read.data?.canCreate == true)
                  FilledButton.icon(
                    onPressed: _create,
                    icon: const Icon(Icons.add),
                    label: Text(context.tr('Create RFQ draft')),
                  ),
                if (_read.loading)
                  const Center(
                    child: CircularProgressIndicator(
                      semanticsLabel: 'Loading RFQs',
                    ),
                  ),
                if (_read.error case final error?) ...[
                  ProjectNotice(error.message, error: true),
                  OutlinedButton(
                    onPressed: _read.refresh,
                    child: Text(context.tr('Reload RFQs')),
                  ),
                ],
                if (page != null) ...[
                  if (page.data.isEmpty)
                    ProjectNotice(
                      buyer
                          ? 'This Project has no RFQs.'
                          : 'You have no RFQ invitations.',
                    ),
                  for (final row in page.data)
                    Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.symmetric(
                          horizontal: BpSpace.lg,
                          vertical: BpSpace.sm,
                        ),
                        leading: const CircleAvatar(
                          backgroundColor: BpColors.brand,
                          foregroundColor: BpColors.accent,
                          child: Icon(Icons.request_quote_outlined),
                        ),
                        title: Text(row.title),
                        subtitle: Padding(
                          padding: const EdgeInsets.only(top: BpSpace.xs),
                          child: Wrap(
                            spacing: BpSpace.sm,
                            runSpacing: BpSpace.xs,
                            crossAxisAlignment: WrapCrossAlignment.center,
                            children: [
                              BpStatusPill(
                                rfqStatus(row.status),
                                tone: statusTone(row.status),
                              ),
                              Text(
                                context.tr('{currency} · Due {rfqDeadline}', {
                                  'currency': row.currency,
                                  'rfqDeadline': rfqDeadline(
                                    context,
                                    row.deadline,
                                  ),
                                }),
                              ),
                            ],
                          ),
                        ),
                        trailing: const Icon(Icons.chevron_right),
                        onTap: () => _open(row.id),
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
                  TextButton(
                    onPressed: _read.refresh,
                    child: Text(context.tr('Refresh RFQs')),
                  ),
                ],
              ],
            ),
          );
        },
      ),
    );
  }
}

class RfqDetailScreen extends StatefulWidget {
  const RfqDetailScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.suppliers,
    required this.id,
    required this.buyer,
  });
  final AuthController auth;
  final RfqApi api;
  final SupplierCatalogApi suppliers;
  final String id;
  final bool buyer;

  @override
  State<RfqDetailScreen> createState() => _RfqDetailScreenState();
}

class _RfqDetailScreenState extends State<RfqDetailScreen> {
  late final _read = ProjectRead<RfqDetail>(
    (cancel) => widget.api.detail(widget.id, cancel, buyer: widget.buyer),
  );
  final _write = ProjectWrite();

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

  Future<void> _edit(RfqDetail detail) async {
    final updated = await Navigator.of(context).push<RfqDetail>(
      MaterialPageRoute(
        builder: (_) => RfqDraftScreen(
          auth: widget.auth,
          api: widget.api,
          suppliers: widget.suppliers,
          projectId: detail.projectId!,
          initial: detail,
        ),
      ),
    );
    if (!mounted) return;
    if (updated == null) {
      await _read.refresh();
    } else {
      _read.replace(updated);
    }
  }

  Future<void> _transition(RfqDetail detail, RfqCommand command) async {
    final issue = command == RfqCommand.issue;
    final confirmed = await confirmProjectAction(
      context,
      title: issue ? 'Issue this RFQ?' : 'Cancel this RFQ?',
      message: issue
          ? 'Issuing claims these quantities and gives the selected suppliers access.'
          : 'Cancelling removes supplier access and releases effective allocations.',
      confirm: issue ? 'Confirm issue' : 'Confirm cancellation',
    );
    if (!mounted || !confirmed) return;
    final updated = await _write.run(
      (cancel) => widget.api.transition(detail, command, cancel),
    );
    if (!mounted) return;
    if (updated != null) {
      _read.replace(updated);
    } else if (_write.error case final error?
        when error.denied || error.status == 401) {
      _read.fail(error);
    }
  }

  Future<void> _refresh() async {
    _write.clear();
    await _read.refresh();
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'RFQ details',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write]),
      builder: (context, _) {
        final detail = _read.data;
        final theme = Theme.of(context);
        return SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (_read.loading)
                const Center(
                  child: CircularProgressIndicator(
                    semanticsLabel: 'Loading RFQ details',
                  ),
                ),
              if (_read.error case final error?)
                ProjectNotice(error.message, error: true),
              if (_write.error case final error? when _read.error == null)
                ProjectNotice(error.message, error: true),
              if (detail != null) ...[
                Align(
                  alignment: AlignmentDirectional.centerStart,
                  child: BpStatusPill(
                    rfqStatus(detail.summary.status),
                    tone: statusTone(detail.summary.status),
                  ),
                ),
                Text(
                  detail.summary.title,
                  style: theme.textTheme.headlineSmall,
                ),
                Text(
                  context.tr('{currency} · Due {rfqDeadline}', {
                    'currency': detail.summary.currency,
                    'rfqDeadline': rfqDeadline(
                      context,
                      detail.summary.deadline,
                    ),
                  }),
                ),
                const SizedBox(height: 16),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    if (detail.canEdit)
                      OutlinedButton(
                        onPressed: _write.pending ? null : () => _edit(detail),
                        child: Text(context.tr('Edit draft')),
                      ),
                    if (detail.canIssue)
                      FilledButton(
                        onPressed: _write.pending
                            ? null
                            : () => _transition(detail, RfqCommand.issue),
                        child: Text(context.tr('Issue RFQ')),
                      ),
                    if (detail.canCancel)
                      OutlinedButton(
                        onPressed: _write.pending
                            ? null
                            : () => _transition(detail, RfqCommand.cancel),
                        child: Text(context.tr('Cancel RFQ')),
                      ),
                  ],
                ),
                const SizedBox(height: 16),
                if (widget.buyer && detail.summary.status == 'ISSUED')
                  OutlinedButton(
                    onPressed: _write.pending
                        ? null
                        : () async {
                            await Navigator.of(context).pushNamed(
                              AppRoutes.quotationComparison(detail.summary.id),
                            );
                            if (mounted) await _refresh();
                          },
                    child: Text(context.tr('Compare quotations')),
                  ),
                if (widget.buyer)
                  TextButton(
                    onPressed: () => Navigator.of(context).pushNamed(
                      AppRoutes.newConversation('RFQ', detail.summary.id),
                    ),
                    child: Text(context.tr('Start conversation')),
                  ),
                if (!widget.buyer || detail.summary.status != 'DRAFT')
                  OutlinedButton(
                    onPressed: () => Navigator.of(context).pushNamed(
                      '${widget.buyer ? '' : '/supplier'}/rfqs/${detail.summary.id}/quotations',
                    ),
                    child: Text(
                      widget.buyer ? 'Submitted quotations' : 'Your quotation',
                    ),
                  ),
                const BpSectionHeader(
                  'Requested materials',
                  subtitle: 'Approved demand lines in this RFQ and their source requests.',
                ),
                if (detail.items.isEmpty)
                  const ProjectNotice('No materials selected.'),
                for (final item in detail.items)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(12),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(item.name, style: theme.textTheme.titleMedium),
                          const SizedBox(height: BpSpace.sm),
                          BpQuantityBreakdown(
                            unit: item.unit,
                            items: [BpQuantity('Requested', item.quantity)],
                          ),
                          if (item.specification != null)
                            Text(item.specification!),
                          if (item.deliveryDate != null)
                            Text(
                              context.tr('Required delivery {deliveryDate}', {
                                'deliveryDate': item.deliveryDate,
                              }),
                            ),
                          for (final source in detail.sources.where(
                            (row) => row.lineId == item.id,
                          ))
                            TextButton(
                              onPressed: () => Navigator.of(context).pushNamed(
                                '/material-requests/${source.requestId}',
                              ),
                              child: Text(
                                context.tr(
                                  'Request {substring} · {quantity} {unit}',
                                  {
                                    'substring': source.requestId.substring(
                                      0,
                                      8,
                                    ),
                                    'quantity': source.quantity,
                                    'unit': item.unit,
                                  },
                                ),
                              ),
                            ),
                        ],
                      ),
                    ),
                  ),
                if (widget.buyer) ...[
                  const BpSectionHeader(
                    'Invited suppliers',
                    subtitle: 'Invitation status is separate from the RFQ status and from any quotation.',
                  ),
                  if (detail.suppliers.isEmpty)
                    const ProjectNotice('No suppliers selected.'),
                  for (final supplier in detail.suppliers)
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      leading: const Icon(Icons.storefront_outlined),
                      title: Text(supplier.name),
                      trailing: BpStatusPill(
                        rfqStatus(supplier.status),
                        tone: statusTone(supplier.status),
                      ),
                    ),
                ],
              ],
              if (!_read.loading)
                TextButton(
                  onPressed: _write.pending ? null : _refresh,
                  child: Text(context.tr('Reload latest RFQ')),
                ),
            ],
          ),
        );
      },
    ),
  );
}
