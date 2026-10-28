const projectId = '019a2f32-1234-7000-8000-000000000001';
const orgId = '019a2f32-1234-7000-8000-000000000002';
const userId = '019a2f32-1234-7000-8000-000000000003';
final tag = '"p-v1.${'A' * 43}"';
final memberTag = '"pm-v1.${'B' * 43}"';
Map<String, dynamic> projectJson() => {
  'projectId': projectId,
  'organizationId': orgId,
  'name': 'Synthetic Project',
  'status': 'ACTIVE',
  'createdAt': '2026-10-28T00:00:00Z',
};
Map<String, dynamic> memberJson() => {
  'projectId': projectId,
  'userId': userId,
  'fullName': 'Synthetic Person',
  'buyerRoles': ['SITE_ENGINEER'],
  'joinedAt': '2026-10-28T00:00:00Z',
  'etag': memberTag,
};
Map<String, dynamic> pageJson(List<Object?> rows) => {
  'data': rows,
  'page': {
    'number': 1,
    'size': 25,
    'totalItems': rows.length,
    'totalPages': rows.isEmpty ? 0 : 1,
  },
};
