import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../rfqs/presentation/rfq_controls.dart';
import '../data/purchase_order_api.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';

class OrderComparisonScreen extends StatefulWidget {
  const OrderComparisonScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.rfqId,
  });

  final AuthController auth;
  final PurchaseOrderApi api;
  final String rfqId;

  @override
  State<OrderComparisonScreen> createState() => _OrderComparisonScreenState();
}

class _OrderComparisonScreenState extends State<OrderComparisonScreen> {
  late final _read = ProjectRead<OrderComparison>(
    (cancel) => widget.api.compare(widget.rfqId, cancel),
  );
  final _write = ProjectWrite();
  ComparisonOffer? _offer;
  bool _confirming = false;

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

  Future<void> _reload() async {
    setState(() => _offer = null);
    _write.clear();
    await _read.refresh();
  }

  Future<void> _issue(
    OrderComparison comparison,
    ComparisonOffer offer,
    List<SelectedLine> items,
  ) async {
    if (_confirming || _write.pending) return;
    _confirming = true;
    final yes = await confirmProjectAction(
      context,
      title: 'Issue this purchase order?',
      message:
          'Issue an order to ${offer.supplier} for ${items.length} selected lines in ${comparison.currency}. The issued order is read-only.',
      confirm: 'Confirm issue',
    );
    _confirming = false;
    if (!mounted || !yes) return;
    final order = await _write.run(
      (cancel) => widget.api.issue(comparison, offer, items, cancel),
    );
    if (!mounted) return;
    if (_write.error case final error?
        when error.denied || error.status == 401) {
      setState(() => _offer = null);
      _read.fail(error);
    }
    if (order != null) {
      await Navigator.of(context)
          .pushNamed(AppRoutes.purchaseOrder(order.order.id, supplier: false));
      if (mounted) await _reload();
    }
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Quotation comparison',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write]),
      builder: (context, _) {
        final comparison = _read.data;
        final offer = _offer;
        return SingleChildScrollView(
          padding: const EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              _ReadStatus(
                loading: _read.loading,
                error: _read.error,
                onReload: _reload,
              ),
              if (comparison != null) ...[
                Text(
                  comparison.title,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                Text(
                  context.tr('{currency} · Response deadline {rfqDeadline}', {
                    'currency': comparison.currency,
                    'rfqDeadline': rfqDeadline(context, comparison.deadline),
                  }),
                ),
                if (comparison.status != 'ISSUED')
                  ProjectNotice(
                    comparison.status == 'CANCELLED'
                        ? 'This RFQ was cancelled. Submitted quotations remain in its history.'
                        : 'Issue this RFQ to receive and compare offers.',
                  )
                else ...[
                  OutlinedButton(
                    onPressed: _write.pending ? null : _reload,
                    child: Text(context.tr('Reload comparison')),
                  ),
                  if (_write.error case final error?)
                    ProjectNotice(error.message, error: true),
                  if (comparison.offers.isEmpty)
                    ProjectNotice('No eligible offers are available.'),
                  for (final line in comparison.demand.values)
                    _DemandCard(demand: line, comparison: comparison),
                  for (final option in comparison.offers)
                    _OrderCard(
                      title: option.supplier,
                      children: [
                        Text(
                          'Payment terms · ${option.paymentTerms ?? 'None specified'}',
                        ),
                        if (comparison.canIssue && option.id != offer?.id)
                          OutlinedButton(
                            onPressed:
                                _write.pending ||
                                    !option.items.any(
                                      (item) =>
                                          selectionQuantity(
                                            comparison
                                                .demand[item.rfqItemId]!
                                                .remaining,
                                          )! >
                                          BigInt.zero,
                                    )
                                ? null
                                : () {
                                    _write.clear();
                                    setState(() => _offer = option);
                                  },
                            child: Text(
                              context.tr('Select offer from {supplier}', {
                                'supplier': option.supplier,
                              }),
                            ),
                          ),
                        if (option.id == offer?.id)
                          _SelectionForm(
                            key: ValueKey(option.id),
                            comparison: comparison,
                            offer: option,
                            pending: _write.pending,
                            onReview: (items) =>
                                _issue(comparison, option, items),
                            onClose: () => setState(() => _offer = null),
                          ),
                      ],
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

class _DemandCard extends StatelessWidget {
  const _DemandCard({required this.demand, required this.comparison});

  final DemandLine demand;
  final OrderComparison comparison;

  @override
  Widget build(BuildContext context) => _OrderCard(
    title: demand.name,
    children: [
      if (demand.specification case final value?) Text(value),
      if (demand.requiredDate case final value?)
        Text(context.tr('Required {value}', {'value': value})),
      SizedBox(height: BpSpace.sm),
      BpQuantityBreakdown(
        unit: demand.unit,
        items: [
          BpQuantity('Requested', demand.requested),
          BpQuantity('Remaining', demand.remaining, tone: BpTone.accent),
        ],
      ),
      SizedBox(height: BpSpace.sm),
      for (final offer in comparison.offers)
        for (final item in offer.items.where(
          (item) => item.rfqItemId == demand.id,
        ))
          Container(
            width: double.infinity,
            margin: EdgeInsets.only(top: BpSpace.sm),
            padding: EdgeInsets.all(BpSpace.md),
            decoration: BoxDecoration(
              color: context.bpColors.surfaceSubtle,
              borderRadius: BorderRadius.circular(BpRadius.sm),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  offer.supplier,
                  style: Theme.of(context).textTheme.titleSmall,
                ),
                Text(
                  context.tr(
                        '{price} {currency} per {unit} · {quantity} {unit2} offered\n',
                        {
                          'price': item.price,
                          'currency': comparison.currency,
                          'unit': item.unit,
                          'quantity': item.quantity,
                          'unit2': item.unit,
                        },
                      ) +
                      (item.days == null
                          ? context.tr('Delivery estimate unavailable')
                          : context.tr('{days} days estimated', {
                              'days': item.days,
                            })),
                ),
              ],
            ),
          ),
    ],
  );
}

class _SelectionForm extends StatefulWidget {
  const _SelectionForm({
    super.key,
    required this.comparison,
    required this.offer,
    required this.pending,
    required this.onReview,
    required this.onClose,
  });

  final OrderComparison comparison;
  final ComparisonOffer offer;
  final bool pending;
  final ValueChanged<List<SelectedLine>> onReview;
  final VoidCallback onClose;

  @override
  State<_SelectionForm> createState() => _SelectionFormState();
}

class _SelectionFormState extends State<_SelectionForm> {
  final _values = <String, String>{};
  String? _error;

  void _review() {
    final items = <SelectedLine>[];
    for (final line in widget.offer.items) {
      final quantity = _values[line.id]?.trim() ?? '';
      if (quantity.isEmpty) continue;
      final parsed = selectionQuantity(quantity);
      final remaining = widget.comparison.demand[line.rfqItemId]!.remaining;
      if (parsed == null ||
          parsed <= BigInt.zero ||
          parsed > selectionQuantity(line.quantity)! ||
          parsed > selectionQuantity(remaining)!) {
        setState(
          () => _error = 'Enter a positive quantity with up to three decimal places within the offered and remaining quantities.',
        );
        return;
      }
      items.add((id: line.id, quantity: quantity));
    }
    if (items.isEmpty) {
      setState(() => _error = 'Enter a quantity for at least one line.');
      return;
    }
    setState(() => _error = null);
    widget.onReview(items);
  }

  @override
  Widget build(BuildContext context) => _OrderCard(
    title: context.tr('Order from {supplier}', {
      'supplier': widget.offer.supplier,
    }),
    children: [
      Text(context.tr('Leave a quantity blank to skip that line.')),
      for (final line in widget.offer.items)
        _quantityField(line, widget.comparison.demand[line.rfqItemId]!),
      if (_error case final error?) ProjectNotice(error, error: true),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          FilledButton(
            onPressed: widget.pending ? null : _review,
            child: Text(context.tr('Review order')),
          ),
          TextButton(
            onPressed: widget.pending ? null : widget.onClose,
            child: Text(context.tr('Close selection')),
          ),
        ],
      ),
    ],
  );

  Widget _quantityField(ComparisonLine line, DemandLine demand) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 8),
    child: TextFormField(
      enabled:
          !widget.pending && selectionQuantity(demand.remaining)! > BigInt.zero,
      maxLength: 19,
      keyboardType: const TextInputType.numberWithOptions(decimal: true),
      decoration: InputDecoration(
        labelText: context.tr('Ordered quantity for {name}', {
          'name': line.name,
        }),
        helperText: [
          ?demand.specification,
          '${line.price} ${widget.comparison.currency} per ${line.unit}',
          '${line.quantity} offered · ${demand.remaining} remaining',
        ].join('\n'),
        helperMaxLines: 5,
      ),
      onChanged: (value) => _values[line.id] = value,
    ),
  );
}

class PurchaseOrdersScreen extends StatefulWidget {
  const PurchaseOrdersScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.supplier,
    this.orderId,
  });

  final AuthController auth;
  final PurchaseOrderApi api;
  final bool supplier;
  final String? orderId;

  @override
  State<PurchaseOrdersScreen> createState() => _PurchaseOrdersScreenState();
}

class _PurchaseOrdersScreenState extends State<PurchaseOrdersScreen> {
  int _page = 1;
  late final _read =
      ProjectRead<({OrderDetail? order, ProjectPage<OrderSummary>? page})>((
        cancel,
      ) async {
        final id = widget.orderId;
        if (id == null) {
          return (
            order: null,
            page: await widget.api.list(widget.supplier, _page, cancel),
          );
        }
        return (
          order: await widget.api.detail(widget.supplier, id, cancel),
          page: null,
        );
      });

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
    title: widget.orderId == null ? 'Purchase orders' : 'Purchase order',
    child: AnimatedBuilder(
      animation: _read,
      builder: (context, _) {
        final order = _read.data?.order;
        final page = _read.data?.page;
        return SingleChildScrollView(
          padding: EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              _ReadStatus(
                loading: _read.loading,
                error: _read.error,
                onReload: _read.refresh,
              ),
              if (order != null) ...[
                TextButton(
                  onPressed: () => Navigator.of(context).pushNamed(
                    AppRoutes.deliveryFulfillment(
                      order.order.id,
                      supplier: widget.supplier,
                    ),
                  ),
                  child: Text(context.tr('Delivery and fulfillment')),
                ),
                if (!widget.supplier)
                  TextButton(
                    onPressed: () => Navigator.of(context).pushNamed(
                      AppRoutes.newConversation('PO', order.order.id),
                    ),
                    child: Text(context.tr('Start conversation')),
                  ),
                _OrderCard(
                  title: order.order.number,
                  children: [
                    Text('${order.order.title} · ${order.order.supplier}'),
                    Text(
                      context.tr('Issued {rfqDeadline}', {
                        'rfqDeadline': rfqDeadline(
                          context,
                          order.order.orderedAt,
                        ),
                      }),
                    ),
                    Text(
                      'Payment terms · ${order.paymentTerms ?? 'None specified'}',
                    ),
                  ],
                ),
                for (final item in order.items)
                  _OrderCard(
                    title: item.name,
                    children: [
                      if (item.specification case final value?) Text(value),
                      const SizedBox(height: BpSpace.sm),
                      BpQuantityBreakdown(
                        unit: item.unit,
                        items: [BpQuantity('Ordered', item.quantity)],
                      ),
                      const SizedBox(height: BpSpace.sm),
                      Text(
                        context.tr(
                          '{quantity} {unit} × {price} {currency} per {unit2}',
                          {
                            'quantity': item.quantity,
                            'unit': item.unit,
                            'price': item.price,
                            'currency': order.order.currency,
                            'unit2': item.unit,
                          },
                        ),
                      ),
                      if (item.days case final days?)
                        Text(
                          context.tr('{days} days estimated delivery', {
                            'days': days,
                          }),
                        ),
                      Text(
                        '${item.total} ${order.order.currency}',
                        style: Theme.of(context).textTheme.titleSmall,
                      ),
                    ],
                  ),
                Container(
                  width: double.infinity,
                  padding: const EdgeInsets.all(BpSpace.lg),
                  decoration: BoxDecoration(
                    color: BpColors.brand,
                    borderRadius: BorderRadius.circular(BpRadius.md),
                  ),
                  child: Text(
                    context.tr('Total · {total} {currency}', {
                      'total': order.total,
                      'currency': order.order.currency,
                    }),
                    style: Theme.of(context).textTheme.titleMedium
                        ?.copyWith(color: BpColors.accent),
                  ),
                ),
              ],
              if (page != null) ...[
                if (page.data.isEmpty)
                  const ProjectNotice('No issued purchase orders.'),
                for (final row in page.data)
                  Card(
                    child: ListTile(
                      leading: const CircleAvatar(
                        backgroundColor: BpColors.brand,
                        foregroundColor: BpColors.accent,
                        child: Icon(Icons.receipt_long_outlined),
                      ),
                      title: Text(row.number),
                      subtitle: Text(
                        context.tr(
                          '{title} · {supplier} · {currency}\nIssued {rfqDeadline}',
                          {
                            'title': row.title,
                            'supplier': row.supplier,
                            'currency': row.currency,
                            'rfqDeadline': rfqDeadline(context, row.orderedAt),
                          },
                        ),
                      ),
                      onTap: () => Navigator.of(context).pushNamed(
                        AppRoutes.purchaseOrder(
                          row.id,
                          supplier: widget.supplier,
                        ),
                      ),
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
          ),
        );
      },
    ),
  );
}

class _OrderCard extends StatelessWidget {
  const _OrderCard({required this.title, required this.children});

  final String title;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) => Card(
    clipBehavior: Clip.antiAlias,
    child: DecoratedBox(
      decoration: const BoxDecoration(
        border: BorderDirectional(
          start: BorderSide(color: BpColors.accent, width: 4),
        ),
      ),
      child: Padding(
        padding: const EdgeInsets.all(BpSpace.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: BpSpace.xs),
            ...children,
          ],
        ),
      ),
    ),
  );
}

class _ReadStatus extends StatelessWidget {
  const _ReadStatus({
    required this.loading,
    required this.error,
    required this.onReload,
  });

  final bool loading;
  final ProjectFailure? error;
  final VoidCallback onReload;

  @override
  Widget build(BuildContext context) {
    if (loading) {
      return const Center(
        child: CircularProgressIndicator(
          semanticsLabel: 'Loading purchase order information',
        ),
      );
    }
    if (error case final value?) {
      return Column(
        children: [
          ProjectNotice(value.message, error: true),
          OutlinedButton(
            onPressed: onReload,
            child: Text(context.tr('Reload')),
          ),
        ],
      );
    }
    return const SizedBox.shrink();
  }
}
