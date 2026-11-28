class AppRoutes {
  const AppRoutes._();

  static const String home = '/';
  static const String login = '/login';
  static const String projects = '/projects';
  static const String createProject = '/projects/new';
  static const String supplierRfqs = '/supplier/rfqs';
  static const String purchaseOrders = '/purchase-orders';
  static const String supplierPurchaseOrders = '/supplier/purchase-orders';

  static String quotationComparison(String rfqId) =>
      '/rfqs/$rfqId/quotation-comparison';

  static String purchaseOrder(String orderId, {required bool supplier}) =>
      '${supplier ? supplierPurchaseOrders : purchaseOrders}/$orderId';
  static const String supplierCatalog = '/supplier-catalog';
  static const String supplierDirectory = '/suppliers';
  static const String materialCatalog = '/material-catalog';
}
