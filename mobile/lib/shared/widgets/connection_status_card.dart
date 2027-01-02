import 'package:flutter/material.dart';

import '../../core/l10n/app_language.dart';
import '../theme/build_pro_tokens.dart';

class ConnectionStatusCard extends StatelessWidget {
  const ConnectionStatusCard({
    super.key,
    required this.loading,
    required this.available,
    required this.title,
    required this.message,
    required this.onRetry,
  });

  final bool loading;
  final bool available;
  final String title;
  final String message;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    final color = loading
        ? context.bpColors.warning
        : available
        ? context.bpColors.success
        : context.bpColors.error;

    return Container(
      padding: const EdgeInsets.all(22),
      decoration: BoxDecoration(
        color: context.bpColors.surface,
        border: Border.all(color: context.bpColors.outline),
        borderRadius: BorderRadius.circular(14),
        boxShadow: const [
          BoxShadow(
            color: Color(0x10132C28),
            blurRadius: 24,
            offset: Offset(0, 10),
          ),
        ],
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 10,
                height: 10,
                decoration: BoxDecoration(color: color, shape: BoxShape.circle),
              ),
              const SizedBox(width: 9),
              Text(
                context.tr(
                  loading
                      ? 'CHECKING API'
                      : available
                      ? 'API AVAILABLE'
                      : 'API UNAVAILABLE',
                ),
                style: Theme.of(context).textTheme.labelSmall,
              ),
            ],
          ),
          const SizedBox(height: 16),
          Text(
            context.tr(title),
            style: Theme.of(context).textTheme.titleLarge,
          ),
          const SizedBox(height: 8),
          Text(
            context.tr(message),
            style: Theme.of(context).textTheme.bodyMedium,
          ),
          if (!loading && !available) ...[
            const SizedBox(height: 16),
            OutlinedButton.icon(
              onPressed: onRetry,
              icon: const Icon(Icons.refresh, size: 18),
              label: Text(context.tr('Retry connection')),
            ),
          ],
          if (loading) ...[
            const SizedBox(height: 18),
            const LinearProgressIndicator(minHeight: 3),
          ],
        ],
      ),
    );
  }
}
