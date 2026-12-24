import 'package:flutter/material.dart';

import '../core/routing/app_routes.dart';
import '../features/authentication/data/auth_models.dart';
import '../features/dashboard/data/dashboard_api.dart';
import '../features/deliveries/data/delivery_api.dart';
import '../features/material_management/presentation/authenticated_material_catalog.dart';
import '../features/messaging/data/messaging_api.dart';
import '../features/project_management/data/project_models.dart';
import '../features/rfqs/data/rfq_api.dart';
import '../features/supplier_catalog/data/supplier_models.dart';
import '../shared/widgets/bp_navigation.dart';

/// Role-aware navigation for one session. Destinations come from the same permission helpers the router uses, so a
/// destination is offered only when the router would open it; up to four go in the bottom bar, the rest in More.
({List<BpDestination> primary, List<BpDestination> more}) workspaceDestinations(
  CurrentSession session,
) {
  final available = <String, BpDestination>{
    'account': const BpDestination(
      label: 'Account',
      icon: Icons.person_outline,
      route: AppRoutes.home,
    ),
    if (dashboardRoles(session).isNotEmpty)
      'dashboard': const BpDestination(
        label: 'Dashboard',
        icon: Icons.space_dashboard_outlined,
        route: AppRoutes.dashboard,
      ),
    if (canReadProjects(session))
      'projects': const BpDestination(
        label: 'Projects',
        icon: Icons.apartment_outlined,
        route: AppRoutes.projects,
        prefixes: ['/projects/', '/tasks/', '/material-requests/'],
      ),
    if (canViewBuyerRfqs(session))
      'orders': const BpDestination(
        label: 'Orders',
        icon: Icons.receipt_long_outlined,
        route: AppRoutes.purchaseOrders,
        prefixes: ['/purchase-orders/', '/rfqs/', '/quotations/'],
      ),
    if (canViewBuyerDeliveries(session))
      'deliveries': const BpDestination(
        label: 'Deliveries',
        icon: Icons.local_shipping_outlined,
        route: AppRoutes.deliveries,
        prefixes: ['/deliveries/'],
      ),
    if (canBrowseMaterialCatalog(session))
      'catalog': const BpDestination(
        label: 'Catalog',
        icon: Icons.inventory_2_outlined,
        route: AppRoutes.materialCatalog,
      ),
    if (canDiscoverSuppliers(session))
      'suppliers': const BpDestination(
        label: 'Suppliers',
        icon: Icons.travel_explore_outlined,
        route: AppRoutes.supplierDirectory,
        prefixes: ['/suppliers/'],
      ),
    if (canViewSupplierRfqs(session))
      'invitations': const BpDestination(
        label: 'RFQs',
        icon: Icons.request_quote_outlined,
        route: AppRoutes.supplierRfqs,
        prefixes: ['/supplier/rfqs/'],
      ),
    if (canViewSupplierRfqs(session))
      'supplierOrders': const BpDestination(
        label: 'Orders',
        icon: Icons.receipt_long_outlined,
        route: AppRoutes.supplierPurchaseOrders,
        prefixes: ['/supplier/purchase-orders/'],
      ),
    if (canViewSupplierRfqs(session))
      'shipments': const BpDestination(
        label: 'Shipments',
        icon: Icons.local_shipping_outlined,
        route: AppRoutes.supplierDeliveries,
        prefixes: ['/supplier/deliveries/'],
      ),
    if (canManageSupplierCatalog(session))
      'supplierCatalog': const BpDestination(
        label: 'Supplier Catalog',
        icon: Icons.storefront_outlined,
        route: AppRoutes.supplierCatalog,
      ),
    'notifications': const BpDestination(
      label: 'Inbox',
      icon: Icons.notifications_outlined,
      route: AppRoutes.notifications,
    ),
    if (canReadMessages(session))
      'messages': const BpDestination(
        label: 'Messages',
        icon: Icons.forum_outlined,
        route: AppRoutes.messages,
        prefixes: ['/messages/'],
      ),
  };
  final roles = session.roles;
  final priority = roles.contains('MANAGER')
      ? ['dashboard', 'projects', 'orders', 'notifications']
      : roles.contains('PROCUREMENT_OFFICER')
      ? ['dashboard', 'projects', 'orders', 'catalog']
      : roles.contains('SITE_ENGINEER')
      ? ['dashboard', 'projects', 'deliveries', 'notifications']
      : roles.contains('SUPPLIER')
      ? ['dashboard', 'invitations', 'supplierOrders', 'shipments']
      : ['account', 'notifications'];
  final primaryKeys = priority.where(available.containsKey).take(4).toList();
  return (
    primary: [for (final key in primaryKeys) available[key]!],
    more: [
      for (final entry in available.entries)
        if (!primaryKeys.contains(entry.key)) entry.value,
    ],
  );
}
