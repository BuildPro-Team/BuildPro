import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';

const fixtureSecret = 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa';
CurrentSession fixtureSession() => CurrentSession(
  id: 'fixture-user',
  fullName: 'Fixture User',
  organizationId: 'fixture-org',
  roles: const ['MANAGER', 'SITE_ENGINEER'],
  absoluteExpiresAt: DateTime.now().toUtc().add(const Duration(hours: 8)),
  idleExpiresAt: DateTime.now().toUtc().add(const Duration(minutes: 30)),
);

class FakeStore implements CredentialStore {
  String? value;
  bool failWrite = false;
  bool failRead = false;
  bool failDelete = false;
  @override
  Future<String?> read() async {
    if (failRead) throw StateError('synthetic storage failure');
    return value;
  }

  @override
  Future<void> write(String secret) async {
    if (failWrite) throw StateError('synthetic storage failure');
    value = secret;
  }

  @override
  Future<void> delete() async {
    if (failDelete) throw StateError('synthetic storage failure');
    value = null;
  }
}

class FakeApi implements AuthApi {
  CurrentSession session = fixtureSession();
  AuthFailure? loginError;
  AuthFailure? meError;
  bool logoutFails = false;
  int logins = 0;
  int logouts = 0;
  int reads = 0;
  bool closed = false;
  Future<MobileLogin> Function()? loginAction;
  @override
  Future<MobileLogin> login(String email, String password) async {
    logins++;
    if (loginError != null) throw loginError!;
    return loginAction == null
        ? MobileLogin(fixtureSecret, fixtureSession())
        : loginAction!();
  }

  @override
  Future<CurrentSession> me(String secret) async {
    reads++;
    if (meError != null) throw meError!;
    return session;
  }

  @override
  Future<void> logout(String secret) async {
    logouts++;
    if (logoutFails) {
      throw const AuthFailure('Synthetic unavailable.', status: 503);
    }
  }

  @override
  void close() {
    closed = true;
  }
}
