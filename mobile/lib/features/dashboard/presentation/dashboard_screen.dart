import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/presentation/project_controls.dart';
import '../data/dashboard_api.dart';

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
                padding: const EdgeInsets.all(20),
                children: [
                  Semantics(
                    header: true,
                    child: Text(
                      '${role.label} dashboard',
                      style: Theme.of(context).textTheme.headlineMedium,
                    ),
                  ),
                  const SizedBox(height: 8),
                  Text(role.scope),
                  const SizedBox(height: 16),
                  if (roles.length > 1) ...[
                    const Text('Dashboard view'),
                    Wrap(
                      spacing: 8,
                      runSpacing: 4,
                      children: [
                        for (final option in roles)
                          ChoiceChip(
                            label: Text(option.label),
                            selected: option == role,
                            onSelected: (selected) {
                              if (selected) _selectRole(option);
                            },
                          ),
                      ],
                    ),
                    const SizedBox(height: 8),
                  ],
                  Align(
                    alignment: AlignmentDirectional.centerStart,
                    child: OutlinedButton(
                      onPressed: _read.loading ? null : _read.refresh,
                      child: const Text('Refresh dashboard'),
                    ),
                  ),
                  const SizedBox(height: 16),
                  if (_read.loading)
                    Card(
                      margin: EdgeInsets.zero,
                      child: ListTile(
                        leading: const ExcludeSemantics(
                          child: SizedBox.square(
                            dimension: 24,
                            child: CircularProgressIndicator(strokeWidth: 3),
                          ),
                        ),
                        title: Semantics(
                          liveRegion: true,
                          child: const Text('Loading dashboard…'),
                        ),
                      ),
                    ),
                  if (_read.error case final error?) ...[
                    Card(
                      margin: EdgeInsets.zero,
                      child: Padding(
                        padding: const EdgeInsets.all(16),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            ProjectNotice(error.message, error: true),
                            OutlinedButton(
                              onPressed: _read.refresh,
                              child: const Text('Try again'),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ],
                  if (_read.data case final data?) ...[
                    _DashboardLinks(role: role, data: data, onOpen: _open),
                    const SizedBox(height: 12),
                    if (data.counts.values.every((count) => count == 0))
                      const ProjectNotice('No activity in this view yet.'),
                    _DashboardMetrics(role: role, data: data),
                    const SizedBox(height: 20),
                    Semantics(
                      header: true,
                      child: Text(
                        role.previewTitle,
                        style: Theme.of(context).textTheme.titleLarge,
                      ),
                    ),
                    if (data.preview.isEmpty)
                      const ProjectNotice('No records to show.'),
                    const SizedBox(height: 8),
                    for (final record in data.preview)
                      Card(
                        margin: const EdgeInsets.only(bottom: 8),
                        child: ListTile(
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
            onPressed: () => onOpen(link.path),
            child: Text(link.title),
          ),
      ],
    );
  }
}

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
                child: Card(
                  margin: EdgeInsets.zero,
                  child: Padding(
                    padding: const EdgeInsets.all(14),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(metric.value, style: theme.titleSmall),
                        const SizedBox(height: 4),
                        Text(
                          MaterialLocalizations.of(context)
                              .formatDecimal(data.counts[metric.key]!),
                          style: theme.headlineSmall?.copyWith(
                            color: Theme.of(context).colorScheme.primary,
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                        if (dashboardMetricDescriptions[metric.key]
                            case final description?)
                          Padding(
                            padding: const EdgeInsets.only(top: 4),
                            child: Text(description, style: theme.bodySmall),
                          ),
                      ],
                    ),
                  ),
                ),
              ),
          ],
        );
      },
    );
  }
}
