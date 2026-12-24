import 'package:flutter/material.dart';

import '../../../core/l10n/app_language.dart';

String rfqStatus(String value) =>
    const {
      'DRAFT': 'Draft',
      'ISSUED': 'Issued',
      'CANCELLED': 'Cancelled',
      'PENDING': 'Pending',
      'INVITED': 'Invited',
      'REVOKED': 'Revoked',
    }[value] ??
    value;

String rfqDeadline(BuildContext context, DateTime utc) {
  final local = utc.toLocal();
  final l10n = MaterialLocalizations.of(context);
  return '${l10n.formatMediumDate(local)} · ${l10n.formatTimeOfDay(TimeOfDay.fromDateTime(local))}';
}

class RfqPaging extends StatelessWidget {
  const RfqPaging({
    super.key,
    required this.number,
    required this.pages,
    required this.onPage,
  });
  final int number, pages;
  final ValueChanged<int> onPage;

  @override
  Widget build(BuildContext context) => pages < 2 && number == 1
      ? const SizedBox.shrink()
      : Wrap(
          spacing: 8,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            TextButton(
              onPressed: number > 1 ? () => onPage(number - 1) : null,
              child: Text(context.tr('Previous')),
            ),
            Text(context.tr('Page {number}', {'number': number})),
            TextButton(
              onPressed: number < pages ? () => onPage(number + 1) : null,
              child: Text(context.tr('Next')),
            ),
          ],
        );
}
