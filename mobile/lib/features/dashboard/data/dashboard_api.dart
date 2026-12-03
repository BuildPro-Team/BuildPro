import '../../authentication/data/auth_models.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';

enum DashboardRole {
  manager(
    'MANAGER',
    'Manager',
    'Projects across your organization',
    'Requests awaiting your decision',
    '/material-requests/',
    {
      'activeProjects': 'Active projects',
      'completedProjects': 'Completed projects',
      'tasksNotStarted': 'Tasks not started',
      'tasksInProgress': 'Tasks in progress',
      'tasksCompleted': 'Completed tasks',
      'overdueTasks': 'Overdue tasks',
      'pendingApprovals': 'Pending approvals',
      'approvedRequests': 'Approved requests',
      'openRfqs': 'Open RFQs',
      'ordersAwaitingFulfillment': 'Orders awaiting fulfillment',
      'inTransitShipments': 'Shipments in transit',
      'overdueShipments': 'Overdue shipments',
    },
  ),
  procurement(
    'PROCUREMENT_OFFICER',
    'Procurement Officer',
    'Projects you are currently assigned to',
    'Open RFQs by deadline',
    '/rfqs/',
    {
      'approvedRequests': 'Approved requests',
      'draftRfqs': 'Draft RFQs',
      'openRfqs': 'Open RFQs',
      'submittedQuotations': 'Submitted quotations',
      'issuedOrders': 'Issued purchase orders',
      'ordersAwaitingFulfillment': 'Orders awaiting fulfillment',
    },
  ),
  engineer(
    'SITE_ENGINEER',
    'Site Engineer',
    'Projects you are currently assigned to',
    'Shipments awaiting receipt',
    '/deliveries/',
    {
      'activeProjects': 'Active projects',
      'completedProjects': 'Completed projects',
      'tasksNotStarted': 'Tasks not started',
      'tasksInProgress': 'Tasks in progress',
      'tasksCompleted': 'Completed tasks',
      'overdueTasks': 'Overdue tasks',
      'draftRequests': 'Draft requests',
      'pendingRequests': 'Requests awaiting approval',
      'returnedRequests': 'Requests returned for changes',
      'approvedRequests': 'Approved requests',
      'rejectedRequests': 'Rejected requests',
      'pendingReceivingLines': 'Shipment lines awaiting receipt',
    },
  ),
  supplier(
    'SUPPLIER',
    'Supplier',
    'Invitations, orders and shipments for your organization',
    'Open invitations by deadline',
    '/supplier/rfqs/',
    {
      'issuedInvitations': 'Issued RFQ invitations',
      'openInvitations': 'Open RFQ invitations',
      'draftQuotations': 'Draft quotations',
      'submittedQuotations': 'Submitted quotations',
      'issuedOrders': 'Issued purchase orders',
      'preparingShipments': 'Shipments preparing',
      'inTransitShipments': 'Shipments in transit',
      'deliveredShipments': 'Delivered shipments',
    },
  );

  const DashboardRole(
    this.code,
    this.label,
    this.scope,
    this.previewTitle,
    this.previewPath,
    this.metrics,
  );
  final String code;
  final String label;
  final String scope;
  final String previewTitle;
  final String previewPath;
  final Map<String, String> metrics;
}

List<DashboardRole> dashboardRoles(CurrentSession session) => [
  if (session.organizationId != null)
    for (final role in DashboardRole.values)
      if (session.roles.contains(role.code)) role,
];

const dashboardMetricDescriptions = {
  'overdueTasks': 'Unfinished Tasks due before today (UTC).',
  'pendingApprovals': 'Requests from other users on active projects.',
  'approvedRequests': 'Includes requests already sourced.',
  'openRfqs': 'Issued RFQs with a response deadline still ahead.',
  'openInvitations': 'Invitations with a response deadline still ahead.',
  'ordersAwaitingFulfillment':
      'At least one line has less accepted quantity than ordered.',
  'overdueShipments':
      'Preparing or in-transit shipments due before today (UTC).',
  'pendingReceivingLines':
      'Delivered shipment lines without a confirmed receipt.',
};

typedef DashboardLink = ({String title, String path});
typedef DashboardSummary = ({
  Map<String, int> counts,
  List<DashboardLink> preview,
});

class DashboardFailure extends ProjectFailure {
  const DashboardFailure({super.status, super.code});

  @override
  String get message => switch (status) {
    401 => 'Your session has ended. Sign in again.',
    403 => 'This dashboard is unavailable to your account.',
    _ when code == 'INVALID_RESPONSE' =>
      'The dashboard response could not be verified.',
    _ => 'The dashboard could not be loaded. Try again.',
  };
}

class DashboardApi {
  const DashboardApi(this._request);
  final AuthenticatedRequest _request;

  Future<DashboardSummary> read(
    DashboardRole role,
    RequestCancellation cancel,
  ) async {
    try {
      final response = await _request(
        '/dashboard?role=${role.code}',
        cancellation: cancel,
      );
      cancel.check();
      final data = object(response.data);
      final counts = object(data['counts']);
      final preview = data['preview'];
      if (data['role'] != role.code || preview is! List || preview.length > 5) {
        invalidProjectResponse();
      }
      final parsed = <String, int>{};
      for (final key in role.metrics.keys) {
        final count = counts[key];
        if (count is! int || count < 0) invalidProjectResponse();
        parsed[key] = count;
      }
      return (
        counts: Map<String, int>.unmodifiable(parsed),
        preview: List<DashboardLink>.unmodifiable(
          preview.map((row) {
            final entry = object(row);
            final title = text(entry['title']);
            if (title.trim().isEmpty) invalidProjectResponse();
            return (
              title: title,
              path: '${role.previewPath}${uuid(entry['id'])}',
            );
          }),
        ),
      );
    } on ResourceFailure catch (failure) {
      throw DashboardFailure(status: failure.status, code: failure.code);
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const DashboardFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }
}
