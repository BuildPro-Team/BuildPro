class AppRoutes {
  const AppRoutes._();

  static const String home = '/';
  static const String login = '/login';
  static const String dashboard = '/dashboard';
  static const String projects = '/projects';
  static const String createProject = '/projects/new';
  static String tasks(String projectId) => '/projects/$projectId/tasks';
  static String task(String taskId) => '/tasks/$taskId';
  static const String supplierRfqs = '/supplier/rfqs';
  static const String purchaseOrders = '/purchase-orders';
  static const String supplierPurchaseOrders = '/supplier/purchase-orders';

  static const String notifications = '/notifications';
  static const String messages = '/messages';
  static String conversation(String id) => '$messages/$id';
  static String newConversation(String type, String id) =>
      '$messages/new/$type/$id';

  static const String deliveries = '/deliveries';
  static const String supplierDeliveries = '/supplier/deliveries';

  static String delivery(String id, {required bool supplier}) =>
      '${supplier ? supplierDeliveries : deliveries}/$id';

  static String deliveryFulfillment(String orderId, {required bool supplier}) =>
      '${purchaseOrder(orderId, supplier: supplier)}/deliveries';

  static String quotationComparison(String rfqId) =>
      '/rfqs/$rfqId/quotation-comparison';

  static String purchaseOrder(String orderId, {required bool supplier}) =>
      '${supplier ? supplierPurchaseOrders : purchaseOrders}/$orderId';
  static const String supplierCatalog = '/supplier-catalog';
  static const String supplierDirectory = '/suppliers';
  static const String materialCatalog = '/material-catalog';
}
