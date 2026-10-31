import 'package:flutter_test/flutter_test.dart';

import '../integration_test/support/native_fixture.dart';

void main() {
  const id = '01900000-0000-7000-8000-000000000001';
  final docker = {
    'kind': 'docker-step23',
    'api': 'https://10.0.2.2:8443',
    'database': 'buildpro_test_docker_abcdef123456',
    'project': 'buildpro-docker-abcdef123456',
    'run': '123-1',
    'manager': id,
    'buyer': id,
    'crossId': id,
    'crossBefore': 'Synthetic React shared 123',
    'crossAfter': 'Synthetic Flutter shared 123',
  };
  test('legacy fixture retains its exact database and HTTPS endpoint', () {
    expect(
      validNativeFixture({
        'database': 'buildpro_test_clients18',
        'api': 'https://10.0.2.2:55518',
      }),
      isTrue,
    );
    expect(
      validNativeFixture({
        'database': 'buildpro_test_clients18',
        'api': 'https://10.0.2.2:8443',
      }),
      isFalse,
    );
  });
  test(
    'explicit Docker fixture admits consistent identity and shared record',
    () => expect(validNativeFixture(docker), isTrue),
  );
  for (final key in docker.keys) {
    test('Docker fixture rejects missing or inconsistent $key', () {
      expect(validNativeFixture({...docker}..remove(key)), isFalse);
      expect(validNativeFixture({...docker, key: 'wrong'}), isFalse);
    });
  }
}
