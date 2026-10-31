// Test-only admission adapter. Docker ownership is proved by the host harness;
// native checks bind its HTTPS/identity/shared-record contract without TLS bypass.
Map<String, String> nativeFixtureDefines() => const {
  'api': String.fromEnvironment('BUILDPRO_E2E_API'),
  'database': String.fromEnvironment('BUILDPRO_E2E_DISPOSABLE'),
  'kind': String.fromEnvironment('BUILDPRO_E2E_KIND'),
  'project': String.fromEnvironment('BUILDPRO_E2E_DOCKER_PROJECT'),
  'run': String.fromEnvironment('BUILDPRO_E2E_RUN'),
  'manager': String.fromEnvironment('BUILDPRO_E2E_MANAGER_ID'),
  'buyer': String.fromEnvironment('BUILDPRO_E2E_BUYER_ID'),
  'crossId': String.fromEnvironment('BUILDPRO_E2E_CROSS_PROJECT_ID'),
  'crossBefore': String.fromEnvironment('BUILDPRO_E2E_CROSS_BEFORE'),
  'crossAfter': String.fromEnvironment('BUILDPRO_E2E_CROSS_AFTER'),
};

bool validNativeFixture(Map<String, String> values) {
  if (values['kind'] == null || values['kind'] == '') {
    return values['database'] == 'buildpro_test_clients18' &&
        values['api'] == 'https://10.0.2.2:55518';
  }
  final database = values['database'] ?? '';
  final match = RegExp(r'^buildpro_test_docker_([a-f0-9]{12})$')
      .firstMatch(database);
  final uuid = RegExp(
    r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
  );
  return values['kind'] == 'docker-step23' &&
      match != null &&
      values['project'] == 'buildpro-docker-${match.group(1)}' &&
      values['api'] == 'https://10.0.2.2:8443' &&
      RegExp(r'^[0-9]+-[0-9]+$').hasMatch(values['run'] ?? '') &&
      [
        'manager',
        'buyer',
        'crossId',
      ].every((key) => uuid.hasMatch(values[key] ?? '')) &&
      (values['crossBefore'] ?? '').startsWith('Synthetic React shared ') &&
      (values['crossAfter'] ?? '').startsWith('Synthetic Flutter shared ');
}
