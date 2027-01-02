import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/presentation/project_controls.dart';
import '../data/dashboard_api.dart';
import '../../../core/l10n/app_language.dart';

class DashboardScreen extends StatefulWidget {
  const DashboardScreen({super.key, required this.auth, required this.api});
  final AuthController auth;
  final DashboardApi api;

  @override
  State<DashboardScreen> createState() => _DashboardScreenState();
}

class _DashboardScreenState extends State<DashboardScreen> {
  late final _read = ProjectRead<DashboardSummary>(
    (cancel) => widget.api.read(_role!, cancel),
  );
  DashboardRole? _role;

  @override
  void initState() {
    super.initState();
    widget.auth.addListener(_updateRole);
    _updateRole();
  }

  void _updateRole() {
    final session = widget.auth.current;
    final roles = session == null ? <DashboardRole>[] : dashboardRoles(session);
    if (roles.contains(_role)) return;
    _selectRole(roles.firstOrNull);
  }

  void _selectRole(DashboardRole? role) {
    if (role == _role) return;
    setState(() => _role = role);
    if (role != null) unawaited(_read.refresh());
  }

  Future<void> _open(String path) async {
    await Navigator.of(context).pushNamed(path);
    if (mounted && _role != null) await _read.refresh();
  }

  @override
  void dispose() {
    widget.auth.removeListener(_updateRole);
    _read.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final role = _role;
    final session = widget.auth.current;
    final roles = session == null ? <DashboardRole>[] : dashboardRoles(session);
    return ProjectFrame(
      auth: widget.auth,
      title: 'Dashboard',
      child: role == null
          ? const Padding(
              padding: EdgeInsets.all(20),
              child: ProjectNotice(
                'This dashboard is unavailable to your account.',
              ),
            )
          : AnimatedBuilder(
              animation: _read,
              builder: (context, _) => ListView(
                padding: const EdgeInsets.all(BpSpace.lg),
                children: [
                  BpHero(
                    photo: BpPhotos.forRole(role.code),
                    eyebrow: role.scope,
                    title: context.tr('${role.label} dashboard'),
                    compact: true,
                    children: [
                      const SizedBox(height: BpSpace.sm),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        crossAxisAlignment: WrapCrossAlignment.center,
                        children: [
                          if (roles.length > 1)
                            for (final option in roles)
                              ChoiceChip(
                                label: Text(context.tr(option.label)),
                                selected: option == role,
                                onSelected: (selected) {
                                  if (selected) _selectRole(option);
                                },
                              ),
                          OutlinedButton.icon(
                            onPressed: _read.loading ? null : _read.refresh,
                            icon: const Icon(Icons.refresh),
                            label: Text(context.tr('Refresh dashboard')),
                          ),
                        ],
                      ),
                    ],
                  ),
                  if (roles.length > 1)
                    Padding(
                      padding: EdgeInsets.only(top: BpSpace.sm),
                      child: Text(context.tr('Dashboard view')),
                    ),
                  const SizedBox(height: BpSpace.md),
                  if (_read.loading)
                    const BpStateCard.loading('Loading dashboard…'),
                  if (_read.error case final error?)
                    BpStateCard.error(error.message, onRetry: _read.refresh),
                  if (_read.data case final data?) ...[
                    _DashboardLinks(role: role, data: data, onOpen: _open),
                    const SizedBox(height: BpSpace.md),
                    if (data.counts.values.every((count) => count == 0))
                      const ProjectNotice('No activity in this view yet.'),
                    const BpSectionHeader(
                      'Server totals',
                      subtitle: 'Complete counts for your authorized scope.',
                    ),
                    _DashboardMetrics(role: role, data: data),
                    BpSectionHeader(role.previewTitle),
                    if (data.preview.isEmpty)
                      const BpStateCard.empty('No records to show.'),
                    for (final record in data.preview)
                      Card(
                        child: ListTile(
                          leading: const Icon(Icons.description_outlined),
                          title: Text(record.title),
                          trailing: const Icon(Icons.chevron_right),
                          onTap: () => _open(record.path),
                        ),
                      ),
                  ],
                ],
              ),
            ),
    );
  }
}

class _DashboardLinks extends StatelessWidget {
  const _DashboardLinks({
    required this.role,
    required this.data,
    required this.onOpen,
  });
  final DashboardRole role;
  final DashboardSummary data;
  final Future<void> Function(String) onOpen;

  @override
  Widget build(BuildContext context) {
    final supplier = role == DashboardRole.supplier;
    final links = <DashboardLink>[
      if (supplier && data.counts['issuedInvitations']! > 0)
        (title: 'RFQ invitations', path: AppRoutes.supplierRfqs),
      if (!supplier)
        (title: 'Projects and material requests', path: AppRoutes.projects),
      if (role != DashboardRole.engineer)
        (
          title: 'Purchase orders',
          path: supplier
              ? AppRoutes.supplierPurchaseOrders
              : AppRoutes.purchaseOrders,
        ),
      (
        title: supplier ? 'Shipments' : 'Deliveries',
        path: supplier ? AppRoutes.supplierDeliveries : AppRoutes.deliveries,
      ),
    ];
    return Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        for (final link in links)
          TextButton(
            style: TextButton.styleFrom(
              backgroundColor: context.bpColors.surface,
              side: BorderSide(color: context.bpColors.outline),
            ),
            onPressed: () => onOpen(link.path),
            child: Text(context.tr(link.title)),
          ),
      ],
    );
  }
}

const _alertMetrics = {
  'overdueTasks',
  'overdueShipments',
  'pendingApprovals',
  'pendingReceivingLines',
  'ordersAwaitingFulfillment',
};

class _DashboardMetrics extends StatelessWidget {
  const _DashboardMetrics({required this.role, required this.data});
  final DashboardRole role;
  final DashboardSummary data;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context).textTheme;
    final labelSize = theme.titleSmall?.fontSize ?? 14;
    final textScale =
        MediaQuery.textScalerOf(context).scale(labelSize) / labelSize;
    return LayoutBuilder(
      builder: (context, constraints) {
        const spacing = 12.0;
        final minCardWidth = 168 * textScale.clamp(1, double.infinity);
        final columns =
            ((constraints.maxWidth + spacing) ~/ (minCardWidth + spacing))
                .clamp(1, 3);
        final width =
            (constraints.maxWidth - (columns - 1) * spacing) / columns;
        return Wrap(
          spacing: spacing,
          runSpacing: spacing,
          children: [
            for (final metric in role.metrics.entries)
              SizedBox(
                width: width,
                child: BpMetricCard(
                  label: metric.value,
                  value: MaterialLocalizations.of(context)
                      .formatDecimal(data.counts[metric.key]!),
                  description: dashboardMetricDescriptions[metric.key],
                  tone:
                      _alertMetrics.contains(metric.key) &&
                          data.counts[metric.key]! > 0
                      ? BpTone.warning
                      : BpTone.neutral,
                ),
              ),
          ],
        );
      },
    );
  }
}
