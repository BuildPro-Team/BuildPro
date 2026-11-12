import 'dart:async';

import 'package:flutter/foundation.dart';

import '../data/auth_api.dart';
import '../data/auth_models.dart';
import '../data/authenticated_transport.dart';
import '../data/credential_store.dart';

enum AuthStatus { checking, anonymous, authenticated, unavailable }

class AuthController extends ChangeNotifier {
  AuthController(this._api, this._store);
  final AuthApi _api;
  final CredentialStore _store;
  AuthStatus status = AuthStatus.checking;
  CurrentSession? current;
  String? message;
  bool pending = false;
  bool remoteLogoutUnconfirmed = false;
  bool storageBlocked = false;
  DateTime? retryAt;
  String? _secret;
  int _epoch = 0;
  bool _disposed = false;
  RequestCancellation _resources = RequestCancellation();
  Future<void>? _restoring;
  int? _restoringEpoch;
  int get generation => _epoch;
  void _invalidateResources() {
    _resources.cancel();
    _resources = RequestCancellation();
  }

  Future<ResourceResponse> request(
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    RequestCancellation? cancellation,
  }) async {
    if (_disposed ||
        status != AuthStatus.authenticated ||
        pending ||
        _secret == null) {
      throw const RequestCancelled();
    }
    final epoch = _epoch;
    final scope = _resources;
    final local = RequestCancellation();
    // Each observation ends when this request completes; captured scopes hold no secret.
    final endScope = scope.listen(local.cancel);
    final endLocal = cancellation?.listen(local.cancel);
    if (scope.isCancelled || (cancellation?.isCancelled ?? false)) {
      local.cancel();
    }
    try {
      final api = _api;
      if (api is! AuthenticatedApi) {
        throw const ResourceFailure(status: 503, code: 'UNAVAILABLE');
      }
      final response = await (api as AuthenticatedApi).resource(
        _secret!,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: local,
      );
      if (!_current(epoch) || local.isCancelled) throw const RequestCancelled();
      return response;
    } on ResourceFailure catch (failure) {
      if (!_current(epoch) || local.isCancelled) throw const RequestCancelled();
      if (failure.status == 401) {
        ++_epoch;
        _invalidateResources();
        pending = true;
        current = null;
        status = AuthStatus.anonymous;
        message = 'Your session has ended. Please sign in again.';
        _notify();
        await _clear();
        pending = false;
        _notify();
      }
      rethrow;
    } finally {
      endScope();
      endLocal?.call();
      local.cancel();
    }
  }

  void suspend() {
    if (status == AuthStatus.authenticated && !pending) {
      ++_epoch;
      _invalidateResources();
    }
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  bool _current(int epoch) => !_disposed && epoch == _epoch;
  Future<bool> _clear() async {
    _secret = null;
    current = null;
    try {
      await _store.delete();
      storageBlocked = false;
      return true;
    } catch (_) {
      storageBlocked = true;
      message = 'Saved sign-in could not be removed. Keep this device secure and retry sign-out.';
      return false;
    }
  }

  Future<void> restore() {
    if (_restoring != null && _restoringEpoch == _epoch) return _restoring!;
    final operation = _restore();
    final epoch = _epoch;
    late final Future<void> managed;
    managed = operation.whenComplete(() {
      if (identical(_restoring, managed)) {
        _restoring = null;
        _restoringEpoch = null;
      }
    });
    _restoringEpoch = epoch;
    _restoring = managed;
    return managed;
  }

  Future<void> _restore() async {
    if (pending || remoteLogoutUnconfirmed || storageBlocked) return;
    _invalidateResources();
    final epoch = ++_epoch;
    status = AuthStatus.checking;
    current = null;
    message = null;
    _notify();
    try {
      final secret = _secret ?? await _store.read();
      if (!_current(epoch)) return;
      if (secret == null) {
        status = AuthStatus.anonymous;
        _notify();
        return;
      }
      _secret = secret;
      final session = await _api.me(secret);
      if (!_current(epoch)) return;
      current = session;
      status = AuthStatus.authenticated;
    } on AuthFailure catch (failure) {
      if (!_current(epoch)) return;
      message = failure.message;
      if (failure.status == 401) {
        // Do not let a new login write a credential while this deletion is pending.
        pending = true;
        _notify();
        await _clear();
        if (!_current(epoch)) return;
        pending = false;
        status = AuthStatus.anonymous;
      } else {
        status = AuthStatus.unavailable;
      }
    } catch (_) {
      if (!_current(epoch)) return;
      status = AuthStatus.unavailable;
      message = 'Secure sign-in storage is unavailable. Unlock your device and try again.';
    }
    if (_current(epoch)) _notify();
  }

  Future<bool> login(String email, String password) async {
    if (pending ||
        storageBlocked ||
        (retryAt?.isAfter(DateTime.now()) ?? false)) {
      return false;
    }
    _invalidateResources();
    final epoch = ++_epoch;
    pending = true;
    if (status == AuthStatus.authenticated) {
      status = AuthStatus.checking;
      current = null;
    }
    message = null;
    _notify();
    try {
      final issued = await _api.login(email, password);
      if (!_current(epoch)) {
        try {
          await _api.logout(issued.secret);
        } catch (_) {}
        return false;
      }
      try {
        await _store.write(issued.secret);
      } catch (_) {
        var revoked = false;
        try {
          await _api.logout(issued.secret);
          revoked = true;
        } catch (_) {}
        final cleared = await _clear();
        remoteLogoutUnconfirmed = !revoked;
        status = AuthStatus.anonymous;
        message = !cleared
            ? 'Saved sign-in could not be removed. Keep this device secure and retry sign-out.'
            : revoked
            ? 'Sign-in could not be saved securely. The new session was revoked. Please try again.'
            : 'Sign-in could not be saved securely. Server revocation is unconfirmed; the session may remain active until it expires.';
        return false;
      }
      if (!_current(epoch)) {
        await _clear();
        try {
          await _api.logout(issued.secret);
        } catch (_) {}
        return false;
      }
      _secret = issued.secret;
      current = issued.current;
      status = AuthStatus.authenticated;
      remoteLogoutUnconfirmed = false;
      message = null;
      retryAt = null;
      return true;
    } on AuthFailure catch (failure) {
      if (_current(epoch)) {
        message = failure.message;
        status = AuthStatus.anonymous;
        if (failure.retryAfter != null) {
          retryAt = DateTime.now().add(Duration(seconds: failure.retryAfter!));
        }
      }
      return false;
    } catch (_) {
      if (_current(epoch)) {
        message = 'Secure sign-in is unavailable. Please try again.';
        status = AuthStatus.anonymous;
      }
      return false;
    } finally {
      if (_current(epoch)) {
        pending = false;
        _notify();
      }
    }
  }

  Future<void> logout() async {
    if (pending) return;
    _invalidateResources();
    final epoch = ++_epoch;
    pending = true;
    current = null;
    status = AuthStatus.anonymous;
    message = null;
    _notify();
    var secret = _secret;
    try {
      secret ??= await _store.read();
    } catch (_) {
      storageBlocked = true;
    }
    // An absent local credential is not evidence that a previous remote
    // revocation succeeded. Preserve uncertainty until there is new evidence.
    var revoked = secret == null && !storageBlocked && !remoteLogoutUnconfirmed;
    if (secret != null) {
      try {
        await _api.logout(secret);
        revoked = true;
      } catch (_) {
        revoked = false;
      }
    }
    await _clear();
    if (!_current(epoch)) return;
    remoteLogoutUnconfirmed = !revoked;
    if (remoteLogoutUnconfirmed && !storageBlocked) message = 'Signed out on this device. Server sign-out is unconfirmed; the session may remain active until it expires.';
    pending = false;
    _notify();
  }

  @override
  void dispose() {
    _disposed = true;
    _invalidateResources();
    ++_epoch;
    _api.close();
    super.dispose();
  }
}
