import '../features/images/record_image.dart';

import 'package:buildpro_mobile/core/routing/app_routes.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/authentication/presentation/auth_gate.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_theme.dart';
import 'package:buildpro_mobile/shared/theme/theme_preference.dart';

import 'dart:async';

import 'package:buildpro_mobile/app/workspace_destinations.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/shared/widgets/bp_navigation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:buildpro_mobile/core/l10n/app_language.dart';

import '../features/project_management/data/project_api.dart';
import '../features/project_management/data/project_models.dart';
import '../features/project_management/presentation/project_controls.dart';
import '../features/project_management/presentation/project_list_screen.dart';
import '../features/project_management/presentation/project_detail_screen.dart';
import '../features/project_management/presentation/project_form.dart';
import '../features/material_requests/data/material_request_api.dart';
import '../features/material_requests/data/material_request_models.dart';
import '../features/material_requests/presentation/material_request_screens.dart';
import '../features/material_management/data/authenticated_catalog_transport.dart';
import '../features/material_management/data/material_catalog_api.dart';
import '../features/material_management/presentation/authenticated_material_catalog.dart';
import '../features/supplier_catalog/data/supplier_catalog_api.dart';
import '../features/rfqs/data/rfq_api.dart';
import '../features/task_management/data/task_api.dart';
import '../features/task_management/presentation/task_screens.dart';
import '../features/dashboard/data/dashboard_api.dart';
import '../features/dashboard/presentation/dashboard_screen.dart';
import '../features/notifications/data/notification_api.dart';
import '../features/notifications/presentation/notification_screen.dart';
import '../features/messaging/data/messaging_api.dart';
import '../features/messaging/presentation/messaging_screen.dart';
import '../features/deliveries/data/delivery_api.dart';
import '../features/deliveries/presentation/delivery_screen.dart';
import '../features/purchase_orders/data/purchase_order_api.dart';
import '../features/purchase_orders/presentation/purchase_order_screens.dart';
import '../features/quotations/data/quotation_api.dart';
import '../features/quotations/presentation/quotation_screens.dart';
import '../features/rfqs/presentation/rfq_screens.dart';
import '../features/supplier_catalog/data/supplier_models.dart';
import '../features/supplier_catalog/presentation/supplier_buyer_screen.dart';
import '../features/supplier_catalog/presentation/supplier_owner_screen.dart';

class BuildProApp extends StatefulWidget {
  const BuildProApp({
    super.key,
    this.authController,
    this.initialRoute,
    this.languageStore,
    this.themeStore,
  });
  final AuthController? authController;
  final LanguageStore? languageStore;
  final ThemeStore? themeStore;
  final String? initialRoute;
  @override
  State<BuildProApp> createState() => _BuildProAppState();
}

class _BuildProAppState extends State<BuildProApp> with WidgetsBindingObserver {
  late final _auth =
      widget.authController ??
      AuthController(MobileAuthApi(), DeviceCredentialStore());
  late final _api = ProjectApi(_auth.request);
  late final _materialRequestApi = MaterialRequestApprovalApi(_auth.request);
  late final _rfqApi = RfqApi(_auth.request);
  late final _taskApi = TaskApi(_auth.request);
  late final _dashboardApi = DashboardApi(_auth.request);
  late final _notificationApi = NotificationApi(_auth.request);
  late final _messagingApi = MessagingApi(_auth.request);
  late final _deliveryApi = DeliveryApi(_auth.request);
  late final _purchaseOrderApi = PurchaseOrderApi(_auth.request);
  late final _quotationApi = QuotationApi(_auth.request);
  late final _supplierApi = SupplierCatalogApi(_auth.request);
  late final _catalogApi = HttpMaterialCatalogApi(
    AuthenticatedCatalogTransport(_auth.request),
  );
  late String _entryRoute =
      widget.initialRoute ??
      WidgetsBinding.instance.platformDispatcher.defaultRouteName;
  late final _language = LanguageController(
    widget.languageStore ?? DeviceLanguageStore(),
  );
  late final _theme = ThemePreference(widget.themeStore ?? DeviceThemeStore());
  late final _lightTheme = BuildProTheme.light();
  late final _darkTheme = BuildProTheme.dark();
  bool _hadIdentity = false;
  int _navigationGeneration = -1;
  GlobalKey<NavigatorState> _privateNavigator = GlobalKey<NavigatorState>();
  Widget _workspace(BuildContext context, Object session) {
    if (_navigationGeneration != _auth.generation) {
      _navigationGeneration = _auth.generation;
      _privateNavigator = GlobalKey<NavigatorState>();
    }
    final destinations = workspaceDestinations(session as CurrentSession);
    return BpNavigationScope(
      primary: destinations.primary,
      more: destinations.more,
      onSignOut: () => unawaited(_auth.logout()),
      child: NavigatorPopHandler<Object?>(
        onPopWithResult: (result) {
          final navigator = _privateNavigator.currentState;
          if (navigator != null) unawaited(navigator.maybePop(result));
        },
        child: Navigator(
          key: _privateNavigator,
          initialRoute: _entryRoute,
          onGenerateInitialRoutes: (_, _) => [
            _route(RouteSettings(name: _entryRoute)),
          ],
          onGenerateRoute: _route,
        ),
      ),
    );
  }

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _auth.addListener(_identityChanged);
    unawaited(_language.restore());
    unawaited(_theme.restore());
  }

  @override
  Future<bool> didPushRouteInformation(
    RouteInformation routeInformation,
  ) async {
    final path = routeInformation.uri.path;
    if (!path.startsWith('/')) return false;
    final navigator = _privateNavigator.currentState;
    // Warm links use the current private stack and expire with that session.
    if (_auth.current != null && navigator != null) {
      unawaited(navigator.pushNamed<void>(path));
    }
    return true;
  }

  void _identityChanged() {
    if (_auth.status == AuthStatus.authenticated) _hadIdentity = true;
    if (_hadIdentity && _auth.status == AuthStatus.anonymous) {
      _entryRoute = AppRoutes.home;
    }
  }

  Route<void> _route(RouteSettings settings) => MaterialPageRoute<void>(
    settings: settings,
    builder: (context) {
      final session = _auth.current;
      if (session == null) return const SizedBox.shrink();
      final path = settings.name ?? AppRoutes.home;
      if (path == AppRoutes.home || path == AppRoutes.login) {
        return ProjectFrame(
          auth: _auth,
          title: 'BuildPro',
          child: AccountView(
            session: session,
            onCheck: _auth.restore,
            onDashboard: dashboardRoles(session).isNotEmpty
                ? () => Navigator.of(context).pushNamed(AppRoutes.dashboard)
                : null,
            onProjects: canReadProjects(session)
                ? () => Navigator.of(context).pushNamed(AppRoutes.projects)
                : null,
            onMaterialCatalog: canBrowseMaterialCatalog(session)
                ? () =>
                      Navigator.of(context).pushNamed(AppRoutes.materialCatalog)
                : null,
            onNotifications: () =>
                Navigator.of(context).pushNamed(AppRoutes.notifications),
            onMessages: canReadMessages(session)
                ? () => Navigator.of(context).pushNamed(AppRoutes.messages)
                : null,
            onDeliveries:
                canViewSupplierRfqs(session) || canViewBuyerDeliveries(session)
                ? () => Navigator.of(context).pushNamed(
                    canViewSupplierRfqs(session)
                        ? AppRoutes.supplierDeliveries
                        : AppRoutes.deliveries,
                  )
                : null,
            onPurchaseOrders:
                canViewSupplierRfqs(session) || canViewBuyerRfqs(session)
                ? () => Navigator.of(context).pushNamed(
                    canViewSupplierRfqs(session)
                        ? AppRoutes.supplierPurchaseOrders
                        : AppRoutes.purchaseOrders,
                  )
                : null,
            onRfqInvitations: canViewSupplierRfqs(session)
                ? () => Navigator.of(context).pushNamed(AppRoutes.supplierRfqs)
                : null,
            onSupplierCatalog: canManageSupplierCatalog(session)
                ? () =>
                      Navigator.of(context).pushNamed(AppRoutes.supplierCatalog)
                : null,
            onSupplierDirectory: canDiscoverSuppliers(session)
                ? () =>
                      Navigator.of(context)
                          .pushNamed(AppRoutes.supplierDirectory)
                : null,
          ),
        );
      }
      if (path == AppRoutes.supplierRfqs) {
        return canViewSupplierRfqs(session)
            ? RfqListScreen(auth: _auth, api: _rfqApi, suppliers: _supplierApi)
            : _rfqUnavailable();
      }
      final comparison = RegExp(r'^/rfqs/([^/]+)/quotation-comparison$')
          .firstMatch(path);
      if (comparison != null && projectIdPattern.hasMatch(comparison[1]!)) {
        return canViewBuyerRfqs(session)
            ? OrderComparisonScreen(
                auth: _auth,
                api: _purchaseOrderApi,
                rfqId: comparison[1]!.toLowerCase(),
              )
            : _orderUnavailable();
      }
      if (path == AppRoutes.dashboard) {
        return DashboardScreen(auth: _auth, api: _dashboardApi);
      }
      if (path == AppRoutes.notifications) {
        return NotificationScreen(auth: _auth, api: _notificationApi);
      }
      final newThread = RegExp(
        r'^/messages/new/(PROJECT|RFQ|PO|DELIVERY)/([^/]+)$',
      ).firstMatch(path);
      final thread = RegExp(r'^/messages(?:/([^/]+))?$').firstMatch(path);
      if ((newThread != null && projectIdPattern.hasMatch(newThread[2]!)) ||
          (thread != null &&
              (thread[1] == null || projectIdPattern.hasMatch(thread[1]!)))) {
        final canCreate = canStartConversation(session);
        return canReadMessages(session) && (newThread == null || canCreate)
            ? MessagingScreen(
                auth: _auth,
                api: _messagingApi,
                canCreate: canCreate,
                conversationId: thread?[1]?.toLowerCase(),
                contextType: newThread?[1],
                resourceId: newThread?[2]?.toLowerCase(),
              )
            : ProjectFrame(
                auth: _auth,
                title: 'Messaging access unavailable',
                child: Padding(
                  padding: EdgeInsets.all(24),
                  child: Text(
                    context.tr(
                      'This conversation or resource is unavailable to your account.',
                    ),
                  ),
                ),
              );
      }
      final shipment = RegExp(r'^(/supplier)?/deliveries(?:/([^/]+))?$')
          .firstMatch(path);
      final fulfillment = RegExp(
        r'^(/supplier)?/purchase-orders/([^/]+)/deliveries$',
      ).firstMatch(path);
      final deliveryRoute = shipment ?? fulfillment;
      if (deliveryRoute != null &&
          (deliveryRoute[2] == null ||
              projectIdPattern.hasMatch(deliveryRoute[2]!))) {
        final supplier = deliveryRoute[1] != null;
        return (supplier
                ? canViewSupplierRfqs(session)
                : canViewBuyerDeliveries(session))
            ? DeliveryScreen(
                auth: _auth,
                api: _deliveryApi,
                supplier: supplier,
                id: shipment?[2]?.toLowerCase(),
                orderId: fulfillment?[2]?.toLowerCase(),
              )
            : ProjectFrame(
                auth: _auth,
                title: 'Delivery access unavailable',
                child: Padding(
                  padding: EdgeInsets.all(24),
                  child: Text(
                    context.tr(
                      'This delivery resource is unavailable to your account.',
                    ),
                  ),
                ),
              );
      }
      final order = RegExp(r'^(/supplier)?/purchase-orders(?:/([^/]+))?$')
          .firstMatch(path);
      if (order != null &&
          (order[2] == null || projectIdPattern.hasMatch(order[2]!))) {
        final supplier = order[1] != null;
        return (supplier
                ? canViewSupplierRfqs(session)
                : canViewBuyerRfqs(session))
            ? PurchaseOrdersScreen(
                auth: _auth,
                api: _purchaseOrderApi,
                supplier: supplier,
                orderId: order[2]?.toLowerCase(),
              )
            : _orderUnavailable();
      }
      final quotes = RegExp(r'^(/supplier)?/rfqs/([^/]+)/quotations$')
          .firstMatch(path);
      if (quotes != null && projectIdPattern.hasMatch(quotes[2]!)) {
        final id = quotes[2]!.toLowerCase();
        if (quotes[1] != null && canViewSupplierRfqs(session)) {
          return SupplierQuotationScreen(
            auth: _auth,
            api: _quotationApi,
            rfqId: id,
          );
        }
        if (quotes[1] == null && canViewBuyerRfqs(session)) {
          return BuyerQuotationScreen(
            auth: _auth,
            api: _quotationApi,
            rfqId: id,
          );
        }
        return _rfqUnavailable();
      }
      final quote = RegExp(r'^/quotations/([^/]+)$').firstMatch(path);
      if (quote != null && projectIdPattern.hasMatch(quote[1]!)) {
        return canViewBuyerRfqs(session)
            ? BuyerQuotationScreen(
                auth: _auth,
                api: _quotationApi,
                quotationId: quote[1]!.toLowerCase(),
              )
            : _rfqUnavailable();
      }
      final rfq = RegExp(r'^(/supplier)?/rfqs/([^/]+)$').firstMatch(path);
      if (rfq != null && projectIdPattern.hasMatch(rfq[2]!)) {
        final buyer = rfq[1] == null;
        final allowed = buyer
            ? canViewBuyerRfqs(session)
            : canViewSupplierRfqs(session);
        return allowed
            ? RfqDetailScreen(
                auth: _auth,
                api: _rfqApi,
                suppliers: _supplierApi,
                id: rfq[2]!.toLowerCase(),
                buyer: buyer,
              )
            : _rfqUnavailable();
      }
      final projectRfqs = RegExp(r'^/projects/([^/]+)/rfqs$').firstMatch(path);
      if (projectRfqs != null && projectIdPattern.hasMatch(projectRfqs[1]!)) {
        return canViewBuyerRfqs(session)
            ? RfqListScreen(
                auth: _auth,
                api: _rfqApi,
                suppliers: _supplierApi,
                projectId: projectRfqs[1]!.toLowerCase(),
              )
            : _rfqUnavailable();
      }
      if (path == AppRoutes.supplierCatalog) {
        return canManageSupplierCatalog(session)
            ? SupplierOwnerScreen(
                auth: _auth,
                api: _supplierApi,
                catalog: _catalogApi,
              )
            : _supplierUnavailable();
      }
      if (path == AppRoutes.supplierDirectory ||
          path.startsWith('${AppRoutes.supplierDirectory}/')) {
        if (!canDiscoverSuppliers(session)) return _supplierUnavailable();
        if (path == AppRoutes.supplierDirectory) {
          return SupplierDirectoryScreen(
            auth: _auth,
            api: _supplierApi,
            catalog: _catalogApi,
          );
        }
        final id = path.substring(AppRoutes.supplierDirectory.length + 1);
        if (!projectIdPattern.hasMatch(id) ||
            id == '00000000-0000-0000-0000-000000000000') {
          return _supplierUnavailable();
        }
        return SupplierBuyerDetailScreen(
          auth: _auth,
          api: _supplierApi,
          catalog: _catalogApi,
          supplierId: id,
        );
      }
      if (path == AppRoutes.materialCatalog) {
        if (!canBrowseMaterialCatalog(session)) {
          return ProjectFrame(
            auth: _auth,
            title: 'Material Catalog unavailable',
            child: Padding(
              padding: EdgeInsets.all(24),
              child: Text(
                context.tr(
                  'Your current roles do not include Material Catalog access.',
                ),
              ),
            ),
          );
        }
        return AuthenticatedMaterialCatalog(auth: _auth, api: _catalogApi);
      }
      if (!canReadProjects(session)) {
        return ProjectFrame(
          auth: _auth,
          title: 'Project access unavailable',
          child: Padding(
            padding: EdgeInsets.all(24),
            child: Text(
              context.tr(
                'Your role does not include a general Project directory.',
              ),
            ),
          ),
        );
      }
      if (path == AppRoutes.projects) {
        return ProjectListScreen(auth: _auth, api: _api);
      }
      if (path == AppRoutes.createProject && canManageProjects(session)) {
        return CreateProjectScreen(auth: _auth, api: _api);
      }
      final taskList = RegExp(r'^/projects/([^/]+)/tasks$').firstMatch(path);
      if (taskList != null && projectIdPattern.hasMatch(taskList[1]!)) {
        return TaskListScreen(
          auth: _auth,
          api: _taskApi,
          projectId: taskList[1]!.toLowerCase(),
        );
      }
      final taskDetail = RegExp(r'^/tasks/([^/]+)$').firstMatch(path);
      if (taskDetail != null && projectIdPattern.hasMatch(taskDetail[1]!)) {
        return TaskDetailScreen(
          auth: _auth,
          api: _taskApi,
          taskId: taskDetail[1]!.toLowerCase(),
        );
      }
      final requests = RegExp(r'^/projects/([^/]+)/material-requests$')
          .firstMatch(path);
      if (requests != null && projectIdPattern.hasMatch(requests[1]!)) {
        return MaterialRequestListScreen(
          auth: _auth,
          api: _materialRequestApi,
          projectId: requests[1]!.toLowerCase(),
        );
      }
      final requestId = path.startsWith('/material-requests/')
          ? path.substring('/material-requests/'.length)
          : '';
      if (projectIdPattern.hasMatch(requestId)) {
        final initial = settings.arguments;
        return MaterialRequestDetailScreen(
          auth: _auth,
          api: _materialRequestApi,
          requestId: requestId.toLowerCase(),
          initial:
              initial is VersionedMaterialRequest &&
                  initial.request.id == requestId.toLowerCase()
              ? initial
              : null,
        );
      }
      final id = path.startsWith('/projects/')
          ? path.substring('/projects/'.length)
          : '';
      if (projectIdPattern.hasMatch(id)) {
        final initial = settings.arguments;
        return ProjectDetailScreen(
          auth: _auth,
          api: _api,
          projectId: id,
          initial: initial is VersionedProject && initial.project.id == id
              ? initial
              : null,
        );
      }
      return ProjectFrame(
        auth: _auth,
        title: 'Project unavailable',
        child: Padding(
          padding: EdgeInsets.all(24),
          child: Text(
            context.tr(
              'This Project address is invalid or outside your available actions.',
            ),
          ),
        ),
      );
    },
  );
  Widget _rfqUnavailable() => ProjectFrame(
    auth: _auth,
    title: 'RFQ access unavailable',
    child: Padding(
      padding: EdgeInsets.all(24),
      child: Text(
        context.tr('This RFQ or invitation is unavailable to your account.'),
      ),
    ),
  );

  Widget _orderUnavailable() => ProjectFrame(
    auth: _auth,
    title: 'Purchase order access unavailable',
    child: Padding(
      padding: EdgeInsets.all(24),
      child: Text(
        context.tr('This procurement resource is unavailable to your account.'),
      ),
    ),
  );

  Widget _supplierUnavailable() => ProjectFrame(
    auth: _auth,
    title: 'Supplier Catalog unavailable',
    child: Padding(
      padding: EdgeInsets.all(24),
      child: Text(
        context.tr('Your account cannot open this supplier workspace.'),
      ),
    ),
  );

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _auth.removeListener(_identityChanged);
    if (widget.authController == null) _auth.dispose();
    _language.dispose();
    _theme.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ImageRequestScope(
    request: const bool.fromEnvironment('BUILDPRO_RECORD_IMAGES_PREVIEW')
        ? _auth.request
        : null,
    child: ThemePreferenceScope(
      preference: _theme,
      child: LanguageScope(
        controller: _language,
        child: ListenableBuilder(
          listenable: Listenable.merge([_language, _theme]),
          builder: (context, _) => MaterialApp(
            title: 'BuildPro',
            debugShowCheckedModeBanner: false,
            theme: _lightTheme,
            darkTheme: _darkTheme,
            themeMode: _theme.mode,
            locale: _language.locale,
            supportedLocales: supportedAppLocales,
            localeResolutionCallback: (device, supported) =>
                resolveAppLocale(device, supported),
            localizationsDelegates: const [
              GlobalMaterialLocalizations.delegate,
              GlobalWidgetsLocalizations.delegate,
              GlobalCupertinoLocalizations.delegate,
            ],
            // The root Navigator supplies login's Overlay; one gate owns a disposable
            // private Navigator, so route pushes never create another session owner.
            initialRoute: AppRoutes.home,
            home: AuthenticationGate(
              controller: _auth,
              authenticatedBuilder: _workspace,
            ),
          ),
        ),
      ),
    ),
  );
}
