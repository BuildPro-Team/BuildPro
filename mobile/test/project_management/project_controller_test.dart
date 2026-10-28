import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/project_management/application/project_controller.dart';
import 'package:buildpro_mobile/features/project_management/data/project_models.dart';

import '../authentication/fakes.dart';
import 'project_fakes.dart';

void main() {
  for (final fail in [false, true]) {
    test(
      'old ${fail ? '401' : 'success'} cannot cross logout/new login or delete the new credential',
      () async {
        final api = ProjectFakeApi();
        final store = FakeStore()..value = fixtureSecret;
        final auth = AuthController(api, store);
        addTearDown(auth.dispose);
        await auth.restore();
        final done = Completer<ResourceResponse>();
        api.held = () => done.future;
        final old = auth.request('/projects');
        final expectation = expectLater(old, throwsA(isA<RequestCancelled>()));
        await auth.logout();
        api.session = projectSession(id: 'new-identity');
        await auth.login('synthetic@example.test', 'synthetic-only');
        if (fail) {
          done.completeError(const ResourceFailure(status: 401));
        } else {
          done.complete(const ResourceResponse('old private value', null));
        }
        await expectation;
        expect(auth.current?.id, 'new-identity');
        expect(store.value != null, isTrue);
      },
    );
  }
  for (final status in [403, 404, 503, 0]) {
    test(
      'resource $status keeps current identity and stored credential',
      () async {
        final api = ProjectFakeApi()
          ..nextFailure = ResourceFailure(status: status);
        final store = FakeStore()..value = fixtureSecret;
        final auth = AuthController(api, store);
        addTearDown(auth.dispose);
        await auth.restore();
        await expectLater(
          auth.request('/projects'),
          throwsA(isA<ResourceFailure>()),
        );
        expect(auth.status, AuthStatus.authenticated);
        expect(store.value != null, isTrue);
      },
    );
  }
  test('current resource 401 deletes credentials, and failed deletion blocks private content/new login', () async {
    final api = ProjectFakeApi();
    final store = FakeStore()..value = fixtureSecret;
    final auth = AuthController(api, store);
    addTearDown(auth.dispose);
    await auth.restore();
    store.failDelete = true;
    api.nextFailure = const ResourceFailure(status: 401);
    await expectLater(
      auth.request('/projects'),
      throwsA(isA<ResourceFailure>()),
    );
    expect(auth.current, isNull);
    expect(auth.storageBlocked, isTrue);
    expect(
      await auth.login('synthetic@example.test', 'synthetic-only'),
      isFalse,
    );
    store.failDelete = false;
    await auth.logout();
    expect(store.value, isNull);
    expect(auth.storageBlocked, isFalse);
  });
  test('pause/restore/disposal invalidate resource generations and never publish late data', () async {
    final api = ProjectFakeApi();
    final auth = AuthController(api, FakeStore()..value = fixtureSecret);
    await auth.restore();
    final done = Completer<ResourceResponse>();
    api.held = () => done.future;
    final request = auth.request('/projects');
    final expected = expectLater(request, throwsA(isA<RequestCancelled>()));
    auth.suspend();
    await auth.restore();
    done.complete(const ResourceResponse('obsolete', null));
    await expected;
    auth.dispose();
  });
  test('restoration is single flight across callers', () async {
    final api = _SlowMe();
    final auth = AuthController(api, FakeStore()..value = fixtureSecret);
    addTearDown(auth.dispose);
    final first = auth.restore(), second = auth.restore();
    await Future<void>.delayed(Duration.zero);
    expect(api.reads, 1);
    api.done.complete(fixtureSession());
    await Future.wait([first, second]);
    expect(auth.status, AuthStatus.authenticated);
  });
  test(
    'obsolete read cannot overwrite newer query and failed writes never replay',
    () async {
      final old = Completer<String>(), fresh = Completer<String>();
      var calls = 0;
      final read = ProjectRead<String>(
        (_) => ++calls == 1 ? old.future : fresh.future,
      );
      addTearDown(read.dispose);
      final first = read.refresh(), second = read.refresh();
      fresh.complete('new');
      await second;
      old.complete('old');
      await first;
      expect(read.data, 'new');
      final write = ProjectWrite();
      addTearDown(write.dispose);
      var writes = 0;
      final hold = Completer<bool>();
      final attempt = write.run((_) {
        writes++;
        return hold.future;
      });
      expect(
        await write.run((_) async {
          writes++;
          return true;
        }),
        isNull,
      );
      hold.completeError(const ProjectFailure(status: 412));
      expect(await attempt, isNull);
      expect(writes, 1);
      expect(write.error?.status, 412);
    },
  );
  test(
    'an older restoration cannot suppress a new identity validation',
    () async {
      final api = _RacingMe();
      final auth = AuthController(api, FakeStore()..value = fixtureSecret);
      addTearDown(auth.dispose);
      final old = auth.restore();
      await Future<void>.delayed(Duration.zero);
      api.session = projectSession(id: 'new-identity');
      await auth.login('synthetic@example.test', 'synthetic-only');
      final fresh = auth.restore();
      await Future<void>.delayed(Duration.zero);
      final reads = api.reads;
      api.first.complete(fixtureSession());
      await Future.wait([old, fresh]);
      expect(reads, 2);
      expect(auth.current?.id, 'new-identity');
    },
  );
}

class _SlowMe extends FakeApi {
  final done = Completer<CurrentSession>();
  @override
  Future<CurrentSession> me(String secret) {
    reads++;
    return done.future;
  }
}

class _RacingMe extends ProjectFakeApi {
  final first = Completer<CurrentSession>();
  @override
  Future<CurrentSession> me(String secret) {
    reads++;
    return reads == 1 ? first.future : Future.value(session);
  }
}
