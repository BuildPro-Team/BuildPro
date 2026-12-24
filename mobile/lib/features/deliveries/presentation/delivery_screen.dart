import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../purchase_orders/data/purchase_order_api.dart'
    show selectionQuantity;
import '../../rfqs/presentation/rfq_controls.dart';
import '../data/delivery_api.dart';
import 'delivery_forms.dart';
import '../../../shared/widgets/bp_status.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

const _statuses = {
  'PREPARING': 'Preparing',
  'DISPATCHED': 'Dispatched',
  'DELIVERED': 'Delivered',
};
typedef _DeliveryRead = ({
  ShipmentView? detail,
  FulfillmentView? order,
  ProjectPage<Shipment>? page,
});

class DeliveryScreen extends StatefulWidget {
  const DeliveryScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.supplier,
    this.id,
    this.orderId,
  });
  final AuthController auth;
  final DeliveryApi api;
  final bool supplier;
  final String? id, orderId;

  @override
  State<DeliveryScreen> createState() => _DeliveryScreenState();
}

class _DeliveryScreenState extends State<DeliveryScreen> {
  int _page = 1;
  bool _creating = false, _confirming = false;
  String? _receiptItem;
  final _write = ProjectWrite();
  late final _read = ProjectRead<_DeliveryRead>((cancel) async {
    if (widget.id case final id?) {
      return (
        detail: await widget.api.detail(widget.supplier, id, cancel),
        order: null,
        page: null,
      );
    }
    if (widget.orderId case final id?) {
      return (
        detail: null,
        order: await widget.api.fulfillment(widget.supplier, id, cancel),
        page: null,
      );
    }
    return (
      detail: null,
      order: null,
      page: await widget.api.list(widget.supplier, _page, cancel),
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
    _write.dispose();
    super.dispose();
  }

  Future<void> _reload() async {
    setState(() {
      _receiptItem = null;
      _creating = false;
    });
    _write.clear();
    await _read.refresh();
  }

  Future<void> _save(
    Future<ShipmentView> Function(RequestCancellation) operation, {
    bool create = false,
  }) async {
    final result = await _write.run(operation);
    if (!mounted) return;
    if (_write.error case final error?
        when error.denied || error.status == 401) {
      _read.fail(error);
    }
    if (result == null) return;
    setState(() {
      _creating = false;
      _receiptItem = null;
    });
    if (create) {
      await Navigator.of(context)
          .pushNamed(AppRoutes.delivery(result.shipment.id, supplier: true));
      if (mounted) await _reload();
    } else {
      _read.replace((detail: result, order: null, page: null));
    }
  }

  Future<void> _confirm(
    String title,
    String caption,
    String message,
    Future<ShipmentView> Function(RequestCancellation) operation,
  ) async {
    if (_confirming || _write.pending) return;
    _confirming = true;
    final yes = await confirmProjectAction(
      context,
      title: title,
      message: message,
      confirm: caption,
    );
    _confirming = false;
    if (mounted && yes) await _save(operation);
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: widget.id != null
        ? 'Shipment details'
        : widget.orderId != null
        ? 'Order fulfillment'
        : 'Deliveries',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write]),
      builder: (context, _) => SingleChildScrollView(
        padding: const EdgeInsets.all(20),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (_read.loading)
              const Center(
                child: CircularProgressIndicator(
                  semanticsLabel: 'Loading delivery information',
                ),
              ),
            if (_read.error case final error?) ...[
              ProjectNotice(error.message, error: true),
              OutlinedButton(
                onPressed: _reload,
                child: Text(context.tr('Reload')),
              ),
            ],
            if (_read.data != null && _write.error != null)
              ProjectNotice(_write.error!.message, error: true),
            if (_read.data?.detail case final view?) ..._detail(context, view),
            if (_read.data?.order case final view?)
              ..._workspace(context, view),
            if (_read.data?.page case final page?) ...[
              ..._shipments(page.data),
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
      ),
    ),
  );

  List<Widget> _shipments(List<Shipment> rows) => [
    if (rows.isEmpty) const ProjectNotice('No shipments yet.'),
    for (final shipment in rows)
      Card(
        child: ListTile(
          leading: const CircleAvatar(
            backgroundColor: BpColors.brand,
            foregroundColor: BpColors.accent,
            child: Icon(Icons.local_shipping_outlined),
          ),
          title: Text(
            context.tr('Shipment {substring} · {title}', {
              'substring': shipment.id.substring(shipment.id.length - 8),
              'title': shipment.order.title,
            }),
          ),
          subtitle: Padding(
            padding: const EdgeInsets.only(top: BpSpace.xs),
            child: Wrap(
              spacing: BpSpace.sm,
              runSpacing: BpSpace.xs,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                BpStatusPill(
                  _statuses[shipment.status]!,
                  tone: statusTone(shipment.status),
                ),
                Text(
                  context.tr(
                    '{number} · {confirmedCount} of {itemCount} lines received',
                    {
                      'number': shipment.order.number,
                      'confirmedCount': shipment.confirmedCount,
                      'itemCount': shipment.itemCount,
                    },
                  ),
                ),
              ],
            ),
          ),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => Navigator.of(context).pushNamed(
            AppRoutes.delivery(shipment.id, supplier: widget.supplier),
          ),
        ),
      ),
  ];

  List<Widget> _workspace(BuildContext context, FulfillmentView view) => [
    Text(view.order.title, style: Theme.of(context).textTheme.titleLarge),
    Text('${view.order.number} · ${view.order.supplier}'),
    _Balances(lines: view.lines),
    if (_write.error != null)
      OutlinedButton(
        onPressed: _reload,
        child: Text(context.tr('Reload order')),
      ),
    if (view.canCreate && !_creating)
      FilledButton(
        onPressed:
            view.lines.any(
              (line) =>
                  (selectionQuantity(line.available) ?? BigInt.zero) >
                  BigInt.zero,
            )
            ? () => setState(() => _creating = true)
            : null,
        child: Text(context.tr('Create shipment')),
      ),
    if (_creating)
      ShipmentForm(
        lines: view.lines,
        pending: _write.pending,
        onSave: (body) => _save(
          (cancel) => widget.api.create(view.order.id, view.etag, body, cancel),
          create: true,
        ),
        onClose: () {
          _write.clear();
          setState(() => _creating = false);
        },
      ),
    Text(
      context.tr('Shipments'),
      style: Theme.of(context).textTheme.titleLarge,
    ),
    ..._shipments(view.shipments),
  ];

  List<Widget> _detail(BuildContext context, ShipmentView view) {
    final shipment = view.shipment;
    return [
      Text(shipment.order.title, style: Theme.of(context).textTheme.titleLarge),
      if (!widget.supplier)
        TextButton(
          onPressed: () => Navigator.of(context)
              .pushNamed(AppRoutes.newConversation('DELIVERY', shipment.id)),
          child: Text(context.tr('Start conversation')),
        ),
      Text(shipment.order.supplier),
      TextButton(
        onPressed: () => Navigator.of(context).pushNamed(
          AppRoutes.deliveryFulfillment(
            shipment.order.id,
            supplier: widget.supplier,
          ),
        ),
        child: Text(
          context.tr('{number} fulfillment', {'number': shipment.order.number}),
        ),
      ),
      Padding(
        padding: const EdgeInsets.symmetric(vertical: 12),
        child: BpTimeline(
          label: 'Shipment lifecycle',
          steps: [for (final code in shipmentLifecycle) _statuses[code]!],
          current: shipmentLifecycle.indexOf(shipment.status),
        ),
      ),
      Text(
        context.tr(
          '{status} · {confirmedCount} of {itemCount} lines received',
          {
            'status': _statuses[shipment.status],
            'confirmedCount': shipment.confirmedCount,
            'itemCount': shipment.itemCount,
          },
        ),
      ),
      if (shipment.expectedDate case final expected?)
        Text(context.tr('Expected {expected}', {'expected': expected})),
      if (shipment.dispatchedAt case final time?)
        Text(
          context.tr('Dispatched {rfqDeadline}', {
            'rfqDeadline': rfqDeadline(context, time),
          }),
        ),
      if (shipment.deliveredAt case final time?)
        Text(
          context.tr('Delivered {rfqDeadline}', {
            'rfqDeadline': rfqDeadline(context, time),
          }),
        ),
      OutlinedButton(
        onPressed: _write.pending ? null : _reload,
        child: Text(context.tr('Reload shipment')),
      ),
      if (view.canSetDate)
        ExpectedDateEditor(
          key: ValueKey(shipment.expectedDate),
          initial: shipment.expectedDate,
          pending: _write.pending,
          onSave: (value) => _save(
            (cancel) => widget.api.logistics(
              shipment.id,
              'expected-date',
              view.etag,
              {'expectedDeliveryDate': value},
              cancel,
            ),
          ),
        ),
      if (view.canDispatch)
        FilledButton(
          onPressed: _write.pending
              ? null
              : () => _confirm(
                  'Dispatch this shipment?',
                  'Confirm dispatch',
                  'This updates the shipment status for the buyer.',
                  (cancel) => widget.api.logistics(
                    shipment.id,
                    'dispatch',
                    view.etag,
                    null,
                    cancel,
                  ),
                ),
          child: Text(context.tr('Dispatch shipment')),
        ),
      if (view.canArrive)
        FilledButton(
          onPressed: _write.pending
              ? null
              : () => _confirm(
                  'Mark shipment delivered?',
                  'Confirm arrival',
                  'This allows site receiving to begin.',
                  (cancel) => widget.api.logistics(
                    shipment.id,
                    'deliver',
                    view.etag,
                    null,
                    cancel,
                  ),
                ),
          child: Text(context.tr('Mark delivered')),
        ),
      for (final item in view.items) _item(context, view, item),
      _Balances(lines: view.fulfillment),
    ];
  }

  Widget _item(
    BuildContext context,
    ShipmentView view,
    ShipmentLine item,
  ) => Card(
    child: Padding(
      padding: EdgeInsets.all(12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.inventory_2_outlined, color: context.bpColors.secondary),
              SizedBox(width: BpSpace.sm),
              Expanded(
                child: Text(
                  item.name,
                  style: Theme.of(context).textTheme.titleMedium,
                ),
              ),
            ],
          ),
          if (item.specification case final description?) Text(description),
          Text(
            '${view.shipment.status == 'PREPARING' ? 'Shipment quantity' : 'Shipped'} · ${item.shipped} ${item.unit}',
          ),
          if (item.receivedAt case final confirmed?) ...[
            SizedBox(height: BpSpace.sm),
            Row(
              children: [
                Icon(Icons.lock_outline, size: 18, color: context.bpColors.success),
                SizedBox(width: BpSpace.xs),
                BpStatusPill('Receipt confirmed', tone: BpTone.success),
              ],
            ),
            Text(
              context.tr('Received {received} · Accepted {accepted} {unit}', {
                'received': item.received,
                'accepted': item.accepted,
                'unit': item.unit,
              }),
            ),
            Text(
              'Confirmed ${rfqDeadline(context, confirmed)}${item.receiverName == null ? '' : ' by ${item.receiverName}'}',
            ),
            for (final diff in item.discrepancies) ...[
              Text(
                '${discrepancyNames[diff.type]} · ${diff.quantity} ${item.unit}',
              ),
              if (diff.description case final description?) Text(description),
            ],
          ] else ...[
            const BpStatusPill('Awaiting receipt', tone: BpTone.warning),
            if (view.canReceive && _receiptItem != item.id)
              OutlinedButton(
                onPressed: _write.pending
                    ? null
                    : () {
                        _write.clear();
                        setState(() => _receiptItem = item.id);
                      },
                child: Text(context.tr('Receive {name}', {'name': item.name})),
              ),
            if (view.canReceive && _receiptItem == item.id)
              ReceiptForm(
                key: ValueKey(item.id),
                item: item,
                remaining: view.fulfillment
                    .firstWhere((line) => line.id == item.orderItemId)
                    .remaining,
                pending: _write.pending,
                onClose: () {
                  _write.clear();
                  setState(() => _receiptItem = null);
                },
                onReview: (body) => _confirm(
                  'Confirm this receipt?',
                  'Confirm receipt',
                  'The confirmed quantities and discrepancies become read-only.',
                  (cancel) => widget.api.receive(
                    view.shipment.id,
                    item.id,
                    view.etag,
                    body,
                    cancel,
                  ),
                ),
              ),
          ],
        ],
      ),
    ),
  );
}

class _Balances extends StatelessWidget {
  const _Balances({required this.lines});
  final List<FulfillmentLine> lines;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      const BpSectionHeader(
        'Order quantities',
        subtitle: 'As recorded by the server. Available to ship is the server’s remaining shippable amount.',
      ),
      for (final line in lines)
        Card(
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '${line.name} · ${line.unit}',
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                if (line.specification case final specification?)
                  Text(specification),
                const SizedBox(height: BpSpace.sm),
                BpQuantityBreakdown(
                  items: [
                    BpQuantity('Ordered', line.ordered),
                    BpQuantity('Shipped', line.shipped),
                    BpQuantity('Received', line.received),
                    BpQuantity('Accepted', line.accepted, tone: BpTone.success),
                    BpQuantity(
                      'Remaining',
                      line.remaining,
                      tone: BpTone.accent,
                    ),
                    BpQuantity(
                      'Available to ship',
                      line.available,
                      tone: BpTone.info,
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
    ],
  );
}
