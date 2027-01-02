import 'dart:async';

import 'package:flutter/material.dart';

import '../../material_requests/data/material_request_models.dart'
    show quantityError;
import '../../project_management/application/project_controller.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../rfqs/data/rfq_api.dart';
import '../data/quotation_api.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';
import '../../../shared/theme/build_pro_tokens.dart';

typedef _DraftLine = ({String quantity, String price, String days});
final _price = RegExp(r'^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,4})?$');
final _days = RegExp(r'^(?:0|[1-9][0-9]{0,9})$');

BigInt _quantity(String value) {
  final parts = value.split('.');
  return BigInt.parse(
    parts.first + (parts.length == 2 ? parts.last.padRight(3, '0') : '000'),
  );
}

class QuotationDraftForm extends StatefulWidget {
  const QuotationDraftForm({
    super.key,
    required this.workspace,
    required this.initial,
    required this.write,
    required this.onSave,
    required this.onClose,
    required this.onReload,
  });
  final QuotationWorkspace workspace;
  final QuotationTerms? initial;
  final ProjectWrite write;
  final Future<void> Function(Map<String, Object?>) onSave;
  final VoidCallback onClose, onReload;

  @override
  State<QuotationDraftForm> createState() => _QuotationDraftFormState();
}

class _QuotationDraftFormState extends State<QuotationDraftForm> {
  final _key = GlobalKey<FormState>();
  late final _payment = TextEditingController(
    text: widget.initial?.paymentTerms,
  );
  late final _selected = <String, _DraftLine>{
    for (final line in widget.initial?.items ?? <OfferedLine>[])
      line.rfqItemId: (
        quantity: line.quantity,
        price: line.price,
        days: line.days?.toString() ?? '',
      ),
  };

  @override
  void dispose() {
    _payment.dispose();
    super.dispose();
  }

  void _save() {
    if (widget.write.pending || !(_key.currentState?.validate() ?? false)) {
      return;
    }
    FocusScope.of(context).unfocus();
    final payment = _payment.text.trim();
    unawaited(
      widget.onSave({
        'currencyCode': widget.workspace.currency,
        'paymentTerms': payment.isEmpty ? null : payment,
        'items': [
          for (final line in _selected.entries)
            {
              'rfqItemId': line.key,
              'offeredQuantity': line.value.quantity,
              'unitPrice': line.value.price,
              'estimatedDeliveryDays': int.tryParse(line.value.days),
            },
        ],
      }),
    );
  }

  void _choose(RfqLine row, bool? checked) => setState(() {
    if (checked == true) {
      _selected[row.id] = (quantity: row.quantity, price: '', days: '');
    } else {
      _selected.remove(row.id);
    }
  });

  @override
  Widget build(BuildContext context) => Form(
    key: _key,
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        BpSectionHeader(
          'Offer terms',
          subtitle: 'Offer some or all lines within the requested quantities. Unit prices use up to four decimals.',
        ),
        TextFormField(
          controller: _payment,
          enabled: !widget.write.pending,
          maxLength: 2000,
          maxLines: 3,
          decoration: InputDecoration(
            labelText: context.tr('Payment terms (optional)'),
            prefixIcon: Icon(Icons.handshake_outlined),
          ),
        ),
        SizedBox(height: 8),
        Text(
          context.tr(
            'Select the lines you can supply. Unit prices are in {currency}.',
            {'currency': widget.workspace.currency},
          ),
          style: Theme.of(context).textTheme.titleSmall,
        ),
        SizedBox(height: 8),
        for (final (index, row) in widget.workspace.items.indexed)
          Card(
            color: _selected.containsKey(row.id)
                ? context.bpColors.surface
                : context.bpColors.surfaceSubtle,
            child: Padding(
              padding: EdgeInsets.fromLTRB(8, 4, 12, 8),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  CheckboxListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(Icons.inventory_2_outlined),
                    title: Text(
                      context.tr('{name} · line {index1}', {
                        'name': row.name,
                        'index1': index + 1,
                      }),
                    ),
                    subtitle: Text(
                      '${context.tr('{quantity} {unit} requested', {'quantity': row.quantity, 'unit': row.unit})}${row.specification == null ? '' : ' · ${row.specification}'}',
                    ),
                    value: _selected.containsKey(row.id),
                    onChanged: widget.write.pending
                        ? null
                        : (checked) => _choose(row, checked),
                  ),
                  if (_selected[row.id] case final terms?)
                    _entry(row, index, terms),
                ],
              ),
            ),
          ),
        if (widget.write.error case final error?) ...[
          ProjectNotice(error.message, error: true),
          OutlinedButton(
            onPressed: widget.write.pending ? null : widget.onReload,
            child: Text(context.tr('Reload latest quotation')),
          ),
        ],
        const SizedBox(height: 8),
        BpFormActions(
          primary: FilledButton(
            onPressed: widget.write.pending ? null : _save,
            child: Text(
              context.tr(
                widget.write.pending ? 'Saving…' : 'Save draft quotation',
              ),
            ),
          ),
          secondary: [
            TextButton(
              onPressed: widget.write.pending ? null : widget.onClose,
              child: Text(context.tr('Close form')),
            ),
          ],
        ),
      ],
    ),
  );

  Widget _entry(RfqLine row, int index, _DraftLine terms) {
    final label = context.tr('{name} · line {index1}', {
      'name': row.name,
      'index1': index + 1,
    });
    return Column(
      key: ValueKey(row.id),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        TextFormField(
          initialValue: terms.quantity,
          enabled: !widget.write.pending,
          maxLength: 19,
          keyboardType: const TextInputType.numberWithOptions(decimal: true),
          textDirection: TextDirection.ltr,
          decoration: InputDecoration(
            labelText: context.tr('{label} quantity ({unit})', {
              'label': label,
              'unit': row.unit,
            }),
            prefixIcon: const Icon(Icons.scale_outlined),
          ),
          validator: (value) =>
              _tr(quantityError(value)) ??
              (_quantity(value!) > _quantity(row.quantity)
                  ? context.tr('Enter at most {quantity}.', {
                      'quantity': row.quantity,
                    })
                  : null),
          onChanged: (value) {
            final previous = _selected[row.id]!;
            _selected[row.id] = (
              quantity: value,
              price: previous.price,
              days: previous.days,
            );
          },
        ),
        TextFormField(
          initialValue: terms.price,
          enabled: !widget.write.pending,
          maxLength: 20,
          keyboardType: const TextInputType.numberWithOptions(decimal: true),
          textDirection: TextDirection.ltr,
          decoration: InputDecoration(
            labelText: context.tr('{label} unit price ({currency})', {
              'label': label,
              'currency': widget.workspace.currency,
            }),
            prefixIcon: const Icon(Icons.sell_outlined),
          ),
          validator: (value) => _price.hasMatch(value ?? '')
              ? null
              : context.tr('Enter a price with up to four decimal places.'),
          onChanged: (value) {
            final previous = _selected[row.id]!;
            _selected[row.id] = (
              quantity: previous.quantity,
              price: value,
              days: previous.days,
            );
          },
        ),
        TextFormField(
          initialValue: terms.days,
          enabled: !widget.write.pending,
          maxLength: 10,
          keyboardType: TextInputType.number,
          textDirection: TextDirection.ltr,
          decoration: InputDecoration(
            labelText: context.tr('{label} delivery days (optional)', {
              'label': label,
            }),
            prefixIcon: const Icon(Icons.local_shipping_outlined),
          ),
          validator: (value) {
            if (value == null || value.isEmpty) return null;
            return !_days.hasMatch(value) || int.parse(value) > 2147483647
                ? context.tr('Enter valid whole delivery days.')
                : null;
          },
          onChanged: (value) {
            final previous = _selected[row.id]!;
            _selected[row.id] = (
              quantity: previous.quantity,
              price: previous.price,
              days: value,
            );
          },
        ),
      ],
    );
  }

  String? _tr(String? message) => message == null ? null : context.tr(message);
}
