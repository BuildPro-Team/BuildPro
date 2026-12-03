import '../../authentication/data/auth_models.dart';

final projectIdPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
  caseSensitive: false,
);
final _boundary = RegExp(
  r'^[\u0009-\u000D\u0020\u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]+|[\u0009-\u000D\u0020\u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]+$',
  unicode: true,
);
String trimProjectText(String text) => text.replaceAll(_boundary, '');
bool wellFormed(String text) {
  final units = text.codeUnits;
  for (var i = 0; i < units.length; i++) {
    final value = units[i];
    if (value >= 0xd800 && value <= 0xdbff) {
      if (++i >= units.length || units[i] < 0xdc00 || units[i] > 0xdfff) {
        return false;
      }
    } else if (value >= 0xdc00 && value <= 0xdfff) {
      return false;
    }
  }
  return true;
}

String? projectNameError(String? value) {
  final text = trimProjectText(value ?? '');
  if (!wellFormed(text) ||
      text.runes.any((n) => n <= 0x1f || n >= 0x7f && n <= 0x9f)) {
    return 'Use valid text without control characters.';
  }
  if (text.runes.isEmpty || text.runes.length > 200) {
    return 'Enter a Project name of 1–200 characters.';
  }
  return null;
}

String? projectSearchError(String? value) {
  final text = trimProjectText(value ?? '');
  return !wellFormed(text) || text.contains('\u0000') || text.runes.length > 200
      ? 'Use valid search text of up to 200 characters.'
      : null;
}

bool canReadProjects(CurrentSession session) =>
    session.organizationId != null &&
    session.roles.any(
      (role) => const [
        'MANAGER',
        'SITE_ENGINEER',
        'PROCUREMENT_OFFICER',
      ].contains(role),
    );
bool canManageProjects(CurrentSession session) =>
    canReadProjects(session) && session.roles.contains('MANAGER');
String buyerRoleLabel(String role) =>
    const {
      'MANAGER': 'Manager',
      'SITE_ENGINEER': 'Site Engineer',
      'PROCUREMENT_OFFICER': 'Procurement Officer',
    }[role] ??
    'Buyer role';
bool strongProjectTag(String? value, [String kind = 'p-v1']) =>
    value != null &&
    RegExp('^"${RegExp.escape(kind)}\\.[A-Za-z0-9_-]{43}"\$').hasMatch(value);

class ProjectFailure implements Exception {
  const ProjectFailure({
    this.status = 0,
    this.code = 'NETWORK',
    this.fields = const [],
  });
  final int status;
  final String code;
  final List<String> fields;
  bool get denied => status == 403 || status == 404;
  bool get conflict => const [409, 412, 428].contains(status);
  String get message {
    if (code == 'PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS') {
      return 'Complete all outstanding purchase order deliveries before completing this project.';
    }
    if (code == 'PROJECT_HAS_UNFINISHED_TASKS') {
      return 'Finish the remaining Tasks before completing this Project.';
    }
    if (code == 'PROJECT_MEMBER_ASSIGNED_TASK') {
      return 'Reassign this member’s unfinished Tasks before removing them.';
    }
    if (code == 'HTTPS_REQUIRED') {
      return 'Project access requires a trusted HTTPS API address.';
    }
    if (code == 'INVALID_RESPONSE') {
      return 'The server response could not be verified. Reload the latest data.';
    }
    return switch (status) {
      400 => 'The request could not be accepted. Check your input or reload.',
      401 => 'Your session has ended. Sign in again.',
      403 => 'You no longer have permission to view or manage this Project.',
      404 => 'This Project or member is unavailable or outside your access.',
      409 || 412 || 428 => 'This record changed. Reload the latest data and try again deliberately.',
      422 => 'Check the highlighted fields and try again.',
      503 => 'Project access is temporarily unavailable. Your saved sign-in has been kept.',
      _ => 'We could not confirm the result. Reload before another action; a submitted change may have completed.',
    };
  }

  @override
  String toString() => 'Project request failed ($status).';
}

Never invalidProjectResponse() =>
    throw const ProjectFailure(status: 503, code: 'INVALID_RESPONSE');
Map<String, dynamic> object(Object? value) =>
    value is Map<String, dynamic> ? value : invalidProjectResponse();
String text(Object? value) =>
    value is String ? value : invalidProjectResponse();
String uuid(Object? value) =>
    value is String && projectIdPattern.hasMatch(value)
    ? value.toLowerCase()
    : invalidProjectResponse();
DateTime utcDate(Object? value) {
  final date = value is String ? DateTime.tryParse(value) : null;
  if (date == null || !date.isUtc) invalidProjectResponse();
  return date;
}

List<String> parseBuyerRoles(Object? value) {
  if (value is! List ||
      value.any(
        (role) => !const [
          'MANAGER',
          'SITE_ENGINEER',
          'PROCUREMENT_OFFICER',
        ].contains(role),
      )) {
    invalidProjectResponse();
  }
  return List<String>.unmodifiable(value);
}

class Project {
  const Project({
    required this.id,
    required this.organizationId,
    required this.name,
    required this.status,
    required this.createdAt,
  });
  final String id, organizationId, name, status;
  final DateTime createdAt;
  factory Project.fromJson(Object? json) {
    final value = object(json);
    final status = text(value['status']);
    if (!const ['ACTIVE', 'COMPLETED'].contains(status)) {
      invalidProjectResponse();
    }
    return Project(
      id: uuid(value['projectId']),
      organizationId: uuid(value['organizationId']),
      name: text(value['name']),
      status: status,
      createdAt: utcDate(value['createdAt']),
    );
  }
}

class VersionedProject {
  const VersionedProject(this.project, this.etag);
  final Project project;
  final String etag;
}

class ProjectMember {
  const ProjectMember({
    required this.projectId,
    required this.userId,
    required this.fullName,
    required this.buyerRoles,
    required this.joinedAt,
    required this.etag,
  });
  final String projectId, userId, fullName, etag;
  final List<String> buyerRoles;
  final DateTime joinedAt;
  factory ProjectMember.fromJson(Object? json, String projectId) {
    final value = object(json);
    final tag = text(value['etag']);
    if (value['projectId'] is! String ||
        (value['projectId'] as String).toLowerCase() !=
            projectId.toLowerCase() ||
        !strongProjectTag(tag, 'pm-v1')) {
      invalidProjectResponse();
    }
    return ProjectMember(
      projectId: uuid(value['projectId']),
      userId: uuid(value['userId']),
      fullName: text(value['fullName']),
      buyerRoles: parseBuyerRoles(value['buyerRoles']),
      joinedAt: utcDate(value['joinedAt']),
      etag: tag,
    );
  }
}

class EligibleProjectUser {
  const EligibleProjectUser(this.userId, this.fullName, this.roles);
  final String userId, fullName;
  final List<String> roles;
  factory EligibleProjectUser.fromJson(Object? json) {
    final value = object(json);
    return EligibleProjectUser(
      uuid(value['userId']),
      text(value['fullName']),
      parseBuyerRoles(value['buyerRoles']),
    );
  }
}

class ProjectPage<T> {
  const ProjectPage(
    this.data,
    this.number,
    this.size,
    this.totalItems,
    this.totalPages,
  );
  final List<T> data;
  final int number, size, totalItems, totalPages;
  factory ProjectPage.fromJson(Object? json, T Function(Object?) convert) {
    final value = object(json);
    final page = object(value['page']);
    final rows = value['data'];
    if (rows is! List ||
        [
          'number',
          'size',
          'totalItems',
          'totalPages',
        ].any((key) => page[key] is! int)) {
      invalidProjectResponse();
    }
    final number = page['number'] as int,
        size = page['size'] as int,
        total = page['totalItems'] as int,
        pages = page['totalPages'] as int;
    if (number < 1 ||
        size < 1 ||
        size > 100 ||
        total < 0 ||
        pages < 0 ||
        rows.length > size) {
      invalidProjectResponse();
    }
    return ProjectPage(
      List<T>.unmodifiable(rows.map(convert)),
      number,
      size,
      total,
      pages,
    );
  }
}

class ProjectQuery {
  const ProjectQuery({
    this.page = 1,
    this.pageSize = 25,
    this.search = '',
    this.status = '',
    this.direction = 'asc',
  });
  final int page, pageSize;
  final String search, status, direction;
  ProjectQuery copy({
    int? page,
    int? pageSize,
    String? search,
    String? status,
    String? direction,
  }) => ProjectQuery(
    page: page ?? this.page,
    pageSize: pageSize ?? this.pageSize,
    search: search ?? this.search,
    status: status ?? this.status,
    direction: direction ?? this.direction,
  );
  String encode({bool members = false}) {
    if (page < 1 ||
        pageSize < 1 ||
        pageSize > 100 ||
        page - 1 > 2147483647 ~/ pageSize ||
        projectSearchError(search) != null ||
        !const ['asc', 'desc'].contains(direction) ||
        !const ['', 'ACTIVE', 'COMPLETED'].contains(status)) {
      throw const ProjectFailure(status: 400, code: 'PROJECT_INVALID_REQUEST');
    }
    return Uri(
      queryParameters: {
        'page': '$page',
        'pageSize': '$pageSize',
        'sort': members ? 'fullName' : 'name',
        'direction': direction,
        if (search.isNotEmpty) 'search': trimProjectText(search),
        if (!members && status.isNotEmpty) 'status': status,
      },
    ).query;
  }
}
