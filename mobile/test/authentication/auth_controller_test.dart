import 'dart:async';

import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fakes.dart';

void main() {
  test('restores from secure store; 503 and network retain credentials; 401 deletes them', () async {
    final api = FakeApi();
    final store = FakeStore()..value = fixtureSecret;
    final auth = AuthController(api, store);
    addTearDown(auth.dispose);
    await auth.restore();
    expect(auth.status, AuthStatus.authenticated);
    expect(auth.current?.roles.length, 2);
    for (final status in [503, 0]) {
      api.meError = AuthFailure('Synthetic unavailable.', status: status);
      await auth.restore();
      expect(auth.status, AuthStatus.unavailable);
      expect(auth.current, isNull);
      expect(store.value != null, isTrue);
      api.meError = null;
      await auth.restore();
      expect(auth.status, AuthStatus.authenticated);
    }
    api.meError = const AuthFailure('Expired.', status: 401);
    await auth.restore();
    expect(store.value, isNull);
    expect(auth.status, AuthStatus.anonymous);
  });
  test(
    'login persists before exposing user, duplicate submits are blocked',
    () async {
      final done = Completer<MobileLogin>();
      final api = FakeApi()..loginAction = () => done.future;
      final store = FakeStore();
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      final first = auth.login('fixture@example.test', 'fixture-only');
      expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
      expect(auth.current, isNull);
      done.complete(MobileLogin(fixtureSecret, fixtureSession()));
      expect(await first, isTrue);
      expect(api.logins, 1);
      expect(store.value != null, isTrue);
      expect(auth.status, AuthStatus.authenticated);
    },
  );
  test('storage write failure revokes the issued session and never falls back to memory-only login', () async {
    final api = FakeApi();
    final store = FakeStore()..failWrite = true;
    final auth = AuthController(api, store);
    addTearDown(auth.dispose);
    expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
    expect(api.logouts, 1);
    expect(auth.current, isNull);
    expect(store.value, isNull);
    expect(auth.message, contains('revoked'));
    api.logoutFails = true;
    expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
    expect(auth.remoteLogoutUnconfirmed, isTrue);
    expect(auth.current, isNull);
    store.failDelete = true;
    expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
    expect(auth.storageBlocked, isTrue);
    expect(auth.message, contains('could not be removed'));
  });
  test('offline logout clears local credential and explicitly reports remote uncertainty', () async {
    final api = FakeApi()..logoutFails = true;
    final store = FakeStore()..value = fixtureSecret;
    final auth = AuthController(api, store);
    addTearDown(auth.dispose);
    await auth.restore();
    await auth.logout();
    expect(store.value, isNull);
    expect(auth.current, isNull);
    expect(auth.remoteLogoutUnconfirmed, isTrue);
    expect(auth.message, contains('unconfirmed'));
    await auth.restore();
    expect(auth.status, AuthStatus.anonymous);
  });
  test(
    'failed credential deletion blocks sign-in until removal succeeds',
    () async {
      final api = FakeApi();
      final store = FakeStore()
        ..value = fixtureSecret
        ..failDelete = true;
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await auth.restore();
      await auth.logout();
      expect(auth.storageBlocked, isTrue);
      expect(auth.current, isNull);
      expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
      store.failDelete = false;
      await auth.logout();
      expect(auth.storageBlocked, isFalse);
      expect(store.value, isNull);
    },
  );
  test('rate limit, bad credentials and storage-read errors never expose private content', () async {
    final api = FakeApi()
      ..loginError = const AuthFailure(
        'Too many attempts.',
        status: 429,
        retryAfter: 30,
      );
    final store = FakeStore();
    final auth = AuthController(api, store);
    addTearDown(auth.dispose);
    expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
    expect(await auth.login('fixture@example.test', 'fixture-only'), isFalse);
    expect(api.logins, 1);
    store.failRead = true;
    await auth.restore();
    expect(auth.status, AuthStatus.unavailable);
    expect(auth.current, isNull);
  });
  test('disposal prevents a late login from publishing state and attempts credential revocation', () async {
    final done = Completer<MobileLogin>();
    final api = FakeApi()..loginAction = () => done.future;
    final store = FakeStore();
    final auth = AuthController(api, store);
    final login = auth.login('fixture@example.test', 'fixture-only');
    auth.dispose();
    done.complete(MobileLogin(fixtureSecret, fixtureSession()));
    expect(await login, isFalse);
    expect(store.value, isNull);
    expect(api.logouts, 1);
    expect(api.closed, isTrue);
  });
  test(
    'a second local logout cannot confirm an unreachable server session',
    () async {
      final api = FakeApi()..logoutFails = true;
      final store = FakeStore()..value = fixtureSecret;
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await auth.restore();
      await auth.logout();
      expect(auth.remoteLogoutUnconfirmed, isTrue);
      expect(store.value, isNull);
      api.logoutFails = false;
      await auth.logout();
      expect(api.logouts, 1);
      expect(auth.remoteLogoutUnconfirmed, isTrue);
      expect(auth.message, contains('unconfirmed'));
    },
  );
  test(
    '401 credential deletion finishes before a new sign-in can write storage',
    () async {
      final api = FakeApi();
      final store = _SlowDeleteStore()..value = fixtureSecret;
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await auth.restore();
      api.meError = const AuthFailure('Expired.', status: 401);
      final restoring = auth.restore();
      await store.started.future;
      final attempted = await auth.login(
        'fixture@example.test',
        'fixture-only',
      );
      store.release.complete();
      await restoring;
      expect(attempted, isFalse);
      expect(api.logins, 0);
      expect(auth.status, AuthStatus.anonymous);
      expect(auth.pending, isFalse);
      api.meError = null;
      expect(await auth.login('fixture@example.test', 'fixture-only'), isTrue);
      expect(store.value != null, isTrue);
    },
  );
}

class _SlowDeleteStore extends FakeStore {
  final started = Completer<void>();
  final release = Completer<void>();
  @override
  Future<void> delete() async {
    if (!started.isCompleted) {
      started.complete();
      await release.future;
    }
    await super.delete();
  }
}
