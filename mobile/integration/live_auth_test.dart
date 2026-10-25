import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';

class _TestStore implements CredentialStore {
  String? _value;
  @override
  Future<String?> read() async => _value;
  @override
  Future<void> write(String value) async {
    _value = value;
  }

  @override
  Future<void> delete() async {
    _value = null;
  }
}

void main() {
  test('real HTTPS Mobile bearer login, controller restoration, logout and revoked-token replay', () async {
    final path = Platform.environment['BUILDPRO_LIVE_FIXTURE_FILE'];
    final ca = Platform.environment['BUILDPRO_LIVE_CA_FILE'];
    if (path == null || ca == null) {
      fail('Explicit private disposable fixture and CA paths are required.');
    }
    final fixture =
        jsonDecode(await File(path).readAsString()) as Map<String, dynamic>;
    expect(fixture['disposableDatabase'], 'buildpro_test_clients18');
    MobileAuthApi api() => MobileAuthApi(
      baseUrl: 'https://localhost:55518',
      client: IOClient(
        HttpClient(
          context: SecurityContext(withTrustedRoots: false)
            ..setTrustedCertificates(ca),
        ),
      ),
    );
    final store = _TestStore();
    final firstApi = api();
    final first = AuthController(firstApi, store);
    addTearDown(first.dispose);
    expect(
      await first.login(
        fixture['email'] as String,
        fixture['password'] as String,
      ),
      isTrue,
    );
    expect(first.status, AuthStatus.authenticated);
    expect(first.current?.roles.length, 2);
    final credential = await store.read();
    expect(credential != null, isTrue);
    final restoredApi = api();
    final restored = AuthController(restoredApi, store);
    addTearDown(restored.dispose);
    await restored.restore();
    expect(restored.status, AuthStatus.authenticated);
    await restored.logout();
    expect(restored.remoteLogoutUnconfirmed, isFalse);
    expect(await store.read(), isNull);
    await expectLater(
      restoredApi.me(credential!),
      throwsA(
        isA<AuthFailure>().having((error) => error.status, 'status', 401),
      ),
    );
  });
}
