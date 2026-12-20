import 'package:flutter/material.dart';

import '../../core/l10n/app_language.dart';
import '../theme/build_pro_theme.dart';
import '../theme/build_pro_tokens.dart';

/// Licensed local photographs (Unsplash License, see assets/CREDITS.md). Illustrative scenes only.
class BpPhotos {
  const BpPhotos._();
  static const signIn = 'assets/images/auth-construction-site.webp';
  static const manager = 'assets/images/role-manager-skyline.webp';
  static const siteEngineer = 'assets/images/role-site-engineer-plans.webp';
  static const procurement = 'assets/images/role-procurement-warehouse.webp';
  static const supplier = 'assets/images/role-supplier-mixer-truck.webp';

  static String forRole(String role) => switch (role) {
    'MANAGER' => manager,
    'SITE_ENGINEER' => siteEngineer,
    'PROCUREMENT_OFFICER' => procurement,
    'SUPPLIER' => supplier,
    _ => signIn,
  };
}

/// Decorative local photograph decoded at display size; a failed decode shows a branded plate instead.
class BpPhoto extends StatelessWidget {
  const BpPhoto(this.asset, {super.key, this.icon = Icons.apartment_outlined});
  final String asset;
  final IconData icon;
  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, constraints) {
      final ratio = MediaQuery.devicePixelRatioOf(context);
      final width = constraints.maxWidth.isFinite
          ? (constraints.maxWidth * ratio).round()
          : null;
      return Image.asset(
        asset,
        fit: BoxFit.cover,
        cacheWidth: width?.clamp(1, 1200),
        excludeFromSemantics: true,
        gaplessPlayback: true,
        errorBuilder: (_, _, _) => BpPlate(icon: icon),
      );
    },
  );
}

/// Typographic fallback used where no licensed photograph exists or decoding fails.
class BpPlate extends StatelessWidget {
  const BpPlate({
    super.key,
    this.icon = Icons.inventory_2_outlined,
    this.label,
  });
  final IconData icon;
  final String? label;
  @override
  Widget build(BuildContext context) => DecoratedBox(
    decoration: const BoxDecoration(
      gradient: LinearGradient(
        colors: [BpColors.brand, BpColors.brandSecondary],
        begin: Alignment.topLeft,
        end: Alignment.bottomRight,
      ),
    ),
    child: Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, color: BpColors.accent, size: 28),
          if (label != null) ...[
            const SizedBox(height: 6),
            Text(
              label!.toUpperCase(),
              textAlign: TextAlign.center,
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(
                color: Colors.white,
                fontSize: 11,
                fontWeight: FontWeight.w700,
                letterSpacing: 0.6,
              ),
            ),
          ],
        ],
      ),
    ),
  );
}

/// Small "Illustrative" caption for photographs that never depict real records.
class BpIllustrativeTag extends StatelessWidget {
  const BpIllustrativeTag({super.key});
  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
    decoration: BoxDecoration(
      color: Colors.black.withValues(alpha: 0.55),
      borderRadius: BorderRadius.circular(BpRadius.sm),
    ),
    child: Text(
      context.tr('Illustrative image'),
      style: const TextStyle(
        color: BpColors.onBrandMuted,
        fontSize: 11,
        fontWeight: FontWeight.w600,
      ),
    ),
  );
}

/// Architectural hero: photograph with a deep-green scrim, gold eyebrow, display title and optional content.
class BpHero extends StatelessWidget {
  const BpHero({
    super.key,
    required this.photo,
    required this.eyebrow,
    required this.title,
    this.subtitle,
    this.children = const [],
    this.compact = false,
  });
  final String photo;
  final String eyebrow;
  final String title;
  final String? subtitle;
  final List<Widget> children;

  /// Compact heroes keep operational content (shortcuts, metrics) on the first screen.
  final bool compact;
  @override
  Widget build(BuildContext context) => ClipRRect(
    borderRadius: BorderRadius.circular(BpRadius.lg),
    child: Stack(
      children: [
        Positioned.fill(child: BpPhoto(photo)),
        Positioned.fill(
          child: DecoratedBox(
            decoration: BoxDecoration(
              gradient: LinearGradient(
                begin: Alignment.topCenter,
                end: Alignment.bottomCenter,
                colors: [
                  BpColors.brand.withValues(alpha: 0.55),
                  BpColors.brand.withValues(alpha: 0.94),
                ],
              ),
            ),
          ),
        ),
        Padding(
          padding: EdgeInsets.fromLTRB(
            BpSpace.xl,
            compact ? BpSpace.md : BpSpace.lg,
            BpSpace.xl,
            compact ? BpSpace.lg : BpSpace.xl,
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const BpIllustrativeTag(),
              SizedBox(height: compact ? 16 : 48),
              BpEyebrow(eyebrow, onDark: true),
              const SizedBox(height: BpSpace.sm),
              Semantics(
                header: true,
                child: Text(
                  title,
                  style: Theme.of(context).textTheme.headlineMedium
                      ?.copyWith(color: Colors.white),
                ),
              ),
              if (subtitle != null) ...[
                const SizedBox(height: BpSpace.sm),
                Text(
                  context.tr(subtitle!),
                  style: Theme.of(context).textTheme.bodyMedium
                      ?.copyWith(color: BpColors.onBrandMuted),
                ),
              ],
              ...children,
            ],
          ),
        ),
      ],
    ),
  );
}

/// Gold bar + uppercase label used above section and page titles.
class BpEyebrow extends StatelessWidget {
  const BpEyebrow(this.label, {super.key, this.onDark = false});
  final String label;
  final bool onDark;
  @override
  Widget build(BuildContext context) => Row(
    mainAxisSize: MainAxisSize.min,
    children: [
      Container(
        width: 22,
        height: 3,
        decoration: BoxDecoration(
          color: BpColors.accent,
          borderRadius: BorderRadius.circular(2),
        ),
      ),
      const SizedBox(width: BpSpace.sm),
      Flexible(
        child: Text(
          context.tr(label),
          overflow: TextOverflow.ellipsis,
          style: Theme.of(context).textTheme.labelSmall?.copyWith(
            color: onDark ? BpColors.accent : context.bpColors.secondary,
          ),
        ),
      ),
    ],
  );
}

class BpSectionHeader extends StatelessWidget {
  const BpSectionHeader(this.title, {super.key, this.subtitle, this.trailing});
  final String title;
  final String? subtitle;
  final Widget? trailing;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: BpSpace.lg, bottom: BpSpace.sm),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.end,
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Semantics(
                header: true,
                child: Text(
                  context.tr(title),
                  style: Theme.of(context).textTheme.titleLarge,
                ),
              ),
              if (subtitle != null)
                Text(
                  context.tr(subtitle!),
                  style: Theme.of(context).textTheme.bodySmall,
                ),
            ],
          ),
        ),
        ?trailing,
      ],
    ),
  );
}

/// Dashboard metric card: label, server count (tabular figures) and an optional definition.
class BpMetricCard extends StatelessWidget {
  const BpMetricCard({
    super.key,
    required this.label,
    required this.value,
    this.description,
    this.tone = BpTone.neutral,
  });
  final String label;
  final String value;
  final String? description;
  final BpTone tone;
  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context).textTheme;
    final highlighted = tone != BpTone.neutral;
    return Container(
      padding: const EdgeInsets.all(BpSpace.lg),
      decoration: BoxDecoration(
        color: highlighted
            ? tone.background(context.bpColors)
            : context.bpColors.surface,
        borderRadius: BorderRadius.circular(BpRadius.md),
        border: Border.all(
          color: highlighted
              ? tone.foreground(context.bpColors).withValues(alpha: 0.35)
              : context.bpColors.outline,
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(context.tr(label), style: theme.titleSmall),
          const SizedBox(height: BpSpace.xs),
          Text(
            value,
            style: theme.headlineSmall
                ?.merge(BuildProTheme.numeric)
                .copyWith(
                  color: highlighted
                      ? tone.foreground(context.bpColors)
                      : context.bpColors.primary,
                ),
          ),
          if (description != null)
            Padding(
              padding: const EdgeInsets.only(top: 4),
              child: Text(context.tr(description!), style: theme.bodySmall),
            ),
        ],
      ),
    );
  }
}

/// Status pill; the label carries the meaning so state is never conveyed by color alone.
class BpStatusPill extends StatelessWidget {
  const BpStatusPill(this.label, {super.key, this.tone = BpTone.neutral});
  final String label;
  final BpTone tone;
  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
    decoration: BoxDecoration(
      color: tone.background(context.bpColors),
      borderRadius: BorderRadius.circular(BpRadius.full),
    ),
    child: Text(
      context.tr(label),
      style: TextStyle(
        color: tone.foreground(context.bpColors),
        fontSize: 12,
        fontWeight: FontWeight.w700,
      ),
    ),
  );
}

/// Loading, error (with retry) and empty states shared by every list and detail view.
class BpStateCard extends StatelessWidget {
  const BpStateCard.loading(this.message, {super.key})
    : _kind = _Kind.loading,
      onRetry = null,
      retryLabel = null;
  const BpStateCard.error(
    this.message, {
    super.key,
    this.onRetry,
    this.retryLabel = 'Try again',
  }) : _kind = _Kind.error;
  const BpStateCard.empty(this.message, {super.key})
    : _kind = _Kind.empty,
      onRetry = null,
      retryLabel = null;
  final String message;
  final VoidCallback? onRetry;
  final String? retryLabel;
  final _Kind _kind;
  @override
  Widget build(BuildContext context) => Container(
    width: double.infinity,
    padding: const EdgeInsets.all(BpSpace.lg),
    decoration: BoxDecoration(
      color: _kind == _Kind.error
          ? context.bpColors.errorContainer
          : context.bpColors.surface,
      borderRadius: BorderRadius.circular(BpRadius.md),
      border: Border.all(
        color: _kind == _Kind.error
            ? context.bpColors.error.withValues(alpha: 0.3)
            : context.bpColors.outline,
      ),
    ),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        ExcludeSemantics(
          child: _kind == _Kind.loading
              ? const SizedBox.square(
                  dimension: 22,
                  child: CircularProgressIndicator(strokeWidth: 3),
                )
              : Icon(
                  _kind == _Kind.error
                      ? Icons.error_outline
                      : Icons.inbox_outlined,
                  color: _kind == _Kind.error
                      ? context.bpColors.error
                      : context.bpColors.muted,
                ),
        ),
        const SizedBox(width: BpSpace.md),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Semantics(liveRegion: true, child: Text(context.tr(message))),
              if (onRetry != null) ...[
                const SizedBox(height: BpSpace.sm),
                OutlinedButton(
                  onPressed: onRetry,
                  child: Text(context.tr(retryLabel!)),
                ),
              ],
            ],
          ),
        ),
      ],
    ),
  );
}

enum _Kind { loading, error, empty }

/// Horizontal lifecycle indicator (for example Not started → In progress → Completed).
class BpTimeline extends StatelessWidget {
  const BpTimeline({
    super.key,
    required this.steps,
    required this.current,
    this.label,
  });
  final List<String> steps;
  final int current;
  final String? label;
  @override
  Widget build(BuildContext context) {
    final heading = label == null ? null : context.tr(label!);
    final step = current >= 0 && current < steps.length
        ? context.tr(steps[current])
        : null;
    return Semantics(
      label: heading == null || step == null
          ? heading
          : context.tr('{timelineLabel}: {timelineStep}', {
              'timelineLabel': heading,
              'timelineStep': step,
            }),
      child: ExcludeSemantics(
        child: Row(
          children: [
            for (var index = 0; index < steps.length; index++) ...[
              Expanded(
                child: Column(
                  children: [
                    Container(
                      height: 6,
                      decoration: BoxDecoration(
                        color: index < current
                            ? context.bpColors.success
                            : index == current
                            ? BpColors.accent
                            : context.bpColors.surfaceSubtle,
                        borderRadius: BorderRadius.circular(3),
                      ),
                    ),
                    const SizedBox(height: 6),
                    // RichText: the step names are presentation; the screen's own status text stays the single source.
                    RichText(
                      textAlign: TextAlign.center,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      textScaler: MediaQuery.textScalerOf(context),
                      text: TextSpan(
                        text: context.tr(steps[index]),
                        style: TextStyle(
                          fontSize: 11.5,
                          fontWeight: index == current
                              ? FontWeight.w700
                              : FontWeight.w500,
                          color: index == current
                              ? context.bpColors.text
                              : context.bpColors.muted,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
              if (index < steps.length - 1) const SizedBox(width: 6),
            ],
          ],
        ),
      ),
    );
  }
}

/// Large touch target used for workspace shortcuts on the account and dashboard screens (a real button for
/// accessibility and keyboard focus).
class BpQuickAction extends StatelessWidget {
  const BpQuickAction({
    super.key,
    required this.icon,
    required this.label,
    required this.onTap,
  });
  final IconData icon;
  final String label;
  final VoidCallback onTap;
  @override
  Widget build(BuildContext context) => OutlinedButton(
    onPressed: onTap,
    style: OutlinedButton.styleFrom(
      minimumSize: const Size.fromHeight(60),
      padding: const EdgeInsets.symmetric(
        horizontal: BpSpace.md,
        vertical: BpSpace.sm,
      ),
      alignment: AlignmentDirectional.centerStart,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(BpRadius.md),
      ),
    ),
    child: Row(
      children: [
        Container(
          width: 36,
          height: 36,
          decoration: BoxDecoration(
            color: BpColors.brand,
            borderRadius: BorderRadius.circular(BpRadius.sm),
          ),
          child: Icon(icon, size: 20, color: BpColors.accent),
        ),
        const SizedBox(width: BpSpace.md),
        Expanded(
          child: Text(
            context.tr(label),
            style: Theme.of(context).textTheme.titleSmall,
          ),
        ),
        Icon(Icons.chevron_right, color: context.bpColors.muted),
      ],
    ),
  );
}

/// Centered, width-limited page body so tablets do not stretch phone layouts edge to edge.
class BpContent extends StatelessWidget {
  const BpContent({super.key, required this.child, this.maxWidth = 760});
  final Widget child;
  final double maxWidth;
  @override
  Widget build(BuildContext context) => Align(
    alignment: Alignment.topCenter,
    child: ConstrainedBox(
      constraints: BoxConstraints(maxWidth: maxWidth),
      child: child,
    ),
  );
}

/// Page context header for workflow screens: gold eyebrow, title and optional supporting line and pills.
class BpPageHeader extends StatelessWidget {
  const BpPageHeader({
    super.key,
    required this.eyebrow,
    required this.title,
    this.subtitle,
    this.pills = const [],
    this.translateTitle = true,
  });
  final String eyebrow;
  final String title;
  final String? subtitle;
  final List<Widget> pills;

  /// Record names (user content) must not be translated; pass false for them.
  final bool translateTitle;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(bottom: BpSpace.md),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        BpEyebrow(eyebrow),
        const SizedBox(height: BpSpace.sm),
        Semantics(
          header: true,
          child: Text(
            translateTitle ? context.tr(title) : title,
            style: Theme.of(context).textTheme.headlineSmall,
          ),
        ),
        if (subtitle != null) ...[
          const SizedBox(height: BpSpace.xs),
          Text(
            context.tr(subtitle!),
            style: Theme.of(context).textTheme.bodySmall,
          ),
        ],
        if (pills.isNotEmpty) ...[
          const SizedBox(height: BpSpace.sm),
          Wrap(spacing: BpSpace.sm, runSpacing: BpSpace.xs, children: pills),
        ],
      ],
    ),
  );
}

/// One quantity in a breakdown (for example Ordered 7.5 ton).
class BpQuantity {
  const BpQuantity(this.label, this.value, {this.tone = BpTone.neutral});
  final String label;
  final String value;
  final BpTone tone;
}

/// Ordered / shipped / received / accepted / remaining quantities as labelled tiles. Values are shown exactly as
/// the API returned them (decimal strings), so nothing is recomputed or rounded here.
class BpQuantityBreakdown extends StatelessWidget {
  const BpQuantityBreakdown({super.key, required this.items, this.unit});
  final List<BpQuantity> items;
  final String? unit;
  @override
  Widget build(BuildContext context) => Wrap(
    spacing: BpSpace.sm,
    runSpacing: BpSpace.sm,
    children: [
      for (final item in items)
        Container(
          constraints: const BoxConstraints(minWidth: 92),
          padding: const EdgeInsets.symmetric(
            horizontal: BpSpace.md,
            vertical: BpSpace.sm,
          ),
          decoration: BoxDecoration(
            color: item.tone == BpTone.neutral
                ? context.bpColors.surfaceSubtle
                : item.tone.background(context.bpColors),
            borderRadius: BorderRadius.circular(BpRadius.sm),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(
                context.tr(item.label),
                style: Theme.of(context).textTheme.labelMedium,
              ),
              Text(
                unit == null ? item.value : '${item.value} $unit',
                textDirection: TextDirection.ltr,
                style: Theme.of(context).textTheme.titleSmall
                    ?.merge(BuildProTheme.numeric)
                    .copyWith(
                      color: item.tone == BpTone.neutral
                          ? context.bpColors.text
                          : item.tone.foreground(context.bpColors),
                    ),
              ),
            ],
          ),
        ),
    ],
  );
}

/// Label / value row for detail sections. Values are user or server content and are not translated.
class BpInfoRow extends StatelessWidget {
  const BpInfoRow(this.label, this.value, {super.key});
  final String label;
  final String value;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 6),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          flex: 2,
          child: Text(
            context.tr(label),
            style: Theme.of(context).textTheme.labelMedium,
          ),
        ),
        const SizedBox(width: BpSpace.md),
        Expanded(
          flex: 3,
          child: Text(value, style: Theme.of(context).textTheme.bodyMedium),
        ),
      ],
    ),
  );
}

/// Sectioned white surface used to group a screen's content into readable blocks.
class BpSection extends StatelessWidget {
  const BpSection({
    super.key,
    required this.title,
    required this.children,
    this.subtitle,
    this.trailing,
  });
  final String title;
  final String? subtitle;
  final Widget? trailing;
  final List<Widget> children;
  @override
  Widget build(BuildContext context) => Card(
    child: Padding(
      padding: const EdgeInsets.fromLTRB(
        BpSpace.lg,
        BpSpace.xs,
        BpSpace.lg,
        BpSpace.lg,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          BpSectionHeader(title, subtitle: subtitle, trailing: trailing),
          ...children,
        ],
      ),
    ),
  );
}

/// Form action row: the primary action first, secondary actions after it. On narrow screens or large text the
/// buttons stack at full width so labels never truncate and every target stays at least 48dp tall.
class BpFormActions extends StatelessWidget {
  const BpFormActions({
    super.key,
    required this.primary,
    this.secondary = const [],
  });
  final Widget primary;
  final List<Widget> secondary;
  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, constraints) {
      final scale = MediaQuery.textScalerOf(context).scale(14) / 14;
      final stack = constraints.maxWidth < 420 || scale > 1.3;
      if (stack) {
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            primary,
            for (final action in secondary) ...[
              const SizedBox(height: BpSpace.sm),
              action,
            ],
          ],
        );
      }
      return Wrap(
        spacing: BpSpace.md,
        runSpacing: BpSpace.sm,
        children: [primary, ...secondary],
      );
    },
  );
}
