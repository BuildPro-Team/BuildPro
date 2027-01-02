import 'package:flutter/material.dart';

import '../../project_management/presentation/project_controls.dart';
import '../../purchase_orders/data/purchase_order_api.dart'
    show selectionQuantity;
import '../data/delivery_api.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_theme.dart';
import '../../../core/l10n/app_language.dart';

const discrepancyNames = {
  'SHORTAGE': 'Shortage',
  'EXCESS': 'Excess',
  'DAMAGED': 'Damaged',
  'INCORRECT': 'Incorrect material',
  'QUALITY': 'Quality issue',
  'REJECTED': 'Rejected',
};
const _manualTypes = ['DAMAGED', 'INCORRECT', 'QUALITY', 'REJECTED'];

bool _dateValid(String value) {
  if (value.isEmpty) return true;
  if (!RegExp(r'^[0-9]{4}-[0-9]{2}-[0-9]{2}$').hasMatch(value) ||
      value.startsWith('0000')) {
    return false;
  }
  return DateTime.tryParse(value)?.toIso8601String().startsWith('${value}T') ??
      false;
}

Widget _quantityInput(
  String label,
  ValueChanged<String> change,
  bool enabled, {
  String? helper,
}) => Padding(
  padding: const EdgeInsets.symmetric(vertical: 8),
  child: TextFormField(
    enabled: enabled,
    maxLength: 19,
    keyboardType: const TextInputType.numberWithOptions(decimal: true),
    // Quantities are exact decimal strings; keep digits left-to-right in Arabic too.
    textDirection: TextDirection.ltr,
    style: BuildProTheme.numeric,
    decoration: InputDecoration(
      prefixIcon: const Icon(Icons.scale_outlined),
      labelText: label,
      helperText: helper,
      helperMaxLines: 3,
    ),
    onChanged: change,
  ),
);

class ExpectedDateEditor extends StatefulWidget {
  const ExpectedDateEditor({
    super.key,
    required this.initial,
    required this.pending,
    required this.onSave,
  });
  final String? initial;
  final bool pending;
  final ValueChanged<String?> onSave;
  @override
  State<ExpectedDateEditor> createState() => _ExpectedDateEditorState();
}

class _ExpectedDateEditorState extends State<ExpectedDateEditor> {
  late String _value = widget.initial ?? '';
  String? _error;

  @override
  Widget build(BuildContext context) => Column(
    children: [
      TextFormField(
        enabled: !widget.pending,
        initialValue: widget.initial,
        decoration: InputDecoration(
          labelText: context.tr('Expected arrival (YYYY-MM-DD)'),
          errorText: _error,
        ),
        onChanged: (value) => setState(() => _value = value.trim()),
      ),
      OutlinedButton(
        onPressed: widget.pending || _value == (widget.initial ?? '')
            ? null
            : () {
                if (_dateValid(_value)) {
                  setState(() => _error = null);
                  widget.onSave(_value.isEmpty ? null : _value);
                } else {
                  setState(() => _error = 'Enter a date in YYYY-MM-DD format.');
                }
              },
        child: Text(context.tr('Save expected arrival')),
      ),
    ],
  );
}

class ShipmentForm extends StatefulWidget {
  const ShipmentForm({
    super.key,
    required this.lines,
    required this.pending,
    required this.onSave,
    required this.onClose,
  });
  final List<FulfillmentLine> lines;
  final bool pending;
  final ValueChanged<Map<String, Object?>> onSave;
  final VoidCallback onClose;
  @override
  State<ShipmentForm> createState() => _ShipmentFormState();
}

class _ShipmentFormState extends State<ShipmentForm> {
  String _date = '';
  String? _error;
  final _values = <String, String>{};

  void _submit() {
    if (!_dateValid(_date)) {
      setState(() => _error = 'Enter a date in YYYY-MM-DD format.');
      return;
    }
    final items = <Map<String, String>>[];
    for (final line in widget.lines) {
      final value = _values[line.id]?.trim() ?? '';
      if (value.isEmpty) continue;
      final amount = selectionQuantity(value);
      if (amount == null ||
          amount <= BigInt.zero ||
          amount > (selectionQuantity(line.available) ?? BigInt.zero)) {
        setState(
          () => _error = 'Enter positive shipment quantities within the available amounts, with up to three decimals.',
        );
        return;
      }
      items.add({'purchaseOrderItemId': line.id, 'shippedQuantity': value});
    }
    if (items.isEmpty) {
      setState(() => _error = 'Enter a quantity for at least one line.');
      return;
    }
    setState(() => _error = null);
    widget.onSave({
      'expectedDeliveryDate': _date.isEmpty ? null : _date,
      'items': items,
    });
  }

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      const BpSectionHeader(
        'New shipment',
        subtitle: 'Leave a quantity blank to skip that order line.',
      ),
      TextFormField(
        enabled: !widget.pending,
        decoration: InputDecoration(
          labelText: context.tr('Expected arrival (YYYY-MM-DD, optional)'),
        ),
        onChanged: (value) => _date = value.trim(),
      ),
      for (final line in widget.lines)
        _quantityInput(
          'Shipment quantity for ${line.name}',
          (value) => _values[line.id] = value,
          !widget.pending &&
              (selectionQuantity(line.available) ?? BigInt.zero) > BigInt.zero,
          helper:
              '${line.available} ${line.unit} available${line.specification == null ? '' : ' · ${line.specification}'}',
        ),
      if (_error case final value?) ProjectNotice(value, error: true),
      Wrap(
        spacing: 8,
        children: [
          FilledButton(
            onPressed: widget.pending ? null : _submit,
            child: Text(context.tr('Save shipment')),
          ),
          TextButton(
            onPressed: widget.pending ? null : widget.onClose,
            child: Text(context.tr('Close shipment form')),
          ),
        ],
      ),
    ],
  );
}

class ReceiptForm extends StatefulWidget {
  const ReceiptForm({
    super.key,
    required this.item,
    required this.remaining,
    required this.pending,
    required this.onReview,
    required this.onClose,
  });
  final ShipmentLine item;
  final String remaining;
  final bool pending;
  final ValueChanged<Map<String, Object?>> onReview;
  final VoidCallback onClose;
  @override
  State<ReceiptForm> createState() => _ReceiptFormState();
}

class _ReceiptFormState extends State<ReceiptForm> {
  String _received = '', _accepted = '';
  final _quantities = <String, String>{};
  final _descriptions = <String, String>{};
  String? _error;

  void _review() {
    final received = selectionQuantity(_received);
    final accepted = selectionQuantity(_accepted);
    final shipped = selectionQuantity(widget.item.shipped);
    final remaining = selectionQuantity(widget.remaining);
    if (received == null ||
        accepted == null ||
        shipped == null ||
        remaining == null ||
        accepted > received ||
        accepted > shipped ||
        accepted > remaining) {
      setState(
        () => _error = 'Enter actual and accepted quantities. Acceptance must fit the receipt, shipment and remaining order.',
      );
      return;
    }
    final entries = <Map<String, Object?>>[];
    var explained = BigInt.zero;
    for (final type in _manualTypes) {
      final value = _quantities[type]?.trim() ?? '';
      if (value.isEmpty) continue;
      final amount = selectionQuantity(value);
      if (amount == null || amount <= BigInt.zero) {
        setState(
          () => _error = 'Each reported discrepancy needs a positive quantity.',
        );
        return;
      }
      explained += amount;
      final description = _descriptions[type]?.trim();
      entries.add({
        'type': type,
        'affectedQuantity': value,
        'description': description?.isNotEmpty == true ? description : null,
      });
    }
    if (explained != (received < shipped ? received : shipped) - accepted) {
      setState(
        () => _error = 'Account for the unaccepted portion with discrepancy quantities. Shortage and excess are recorded automatically.',
      );
      return;
    }
    setState(() => _error = null);
    widget.onReview({
      'receivedQuantity': _received,
      'acceptedQuantity': _accepted,
      'discrepancies': entries,
    });
  }

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Text(
        context.tr(
          'Enter the full physical quantity. Shortages and excess are recorded automatically.',
        ),
      ),
      _quantityInput(
        'Actual received quantity',
        (value) => _received = value.trim(),
        !widget.pending,
      ),
      _quantityInput(
        'Accepted quantity',
        (value) => _accepted = value.trim(),
        !widget.pending,
      ),
      ExpansionTile(
        title: Text(context.tr('Discrepancies in the unaccepted portion')),
        maintainState: true,
        children: [
          for (final type in _manualTypes) ...[
            _quantityInput(
              '${discrepancyNames[type]} quantity',
              (value) => setState(() => _quantities[type] = value),
              !widget.pending,
            ),
            if (_quantities[type]?.isNotEmpty == true)
              TextFormField(
                enabled: !widget.pending,
                initialValue: _descriptions[type],
                maxLength: 2000,
                decoration: InputDecoration(
                  labelText: context.tr(
                    '{discrepancyNamestype} description (optional)',
                    {'discrepancyNamestype': discrepancyNames[type]},
                  ),
                ),
                onChanged: (value) => _descriptions[type] = value,
              ),
          ],
        ],
      ),
      if (_error case final value?) ProjectNotice(value, error: true),
      Wrap(
        spacing: 8,
        children: [
          FilledButton(
            onPressed: widget.pending ? null : _review,
            child: Text(context.tr('Review receipt')),
          ),
          TextButton(
            onPressed: widget.pending ? null : widget.onClose,
            child: Text(context.tr('Close receipt form')),
          ),
        ],
      ),
    ],
  );
}
