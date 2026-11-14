import 'dart:async';

import 'auth_models.dart';

/// Public resource types carry no credential. Only the auth owner binds a bearer.
class RequestCancellation {
  final _done = Completer<void>();
  final _listeners = <void Function()>{};
  Future<void> get whenCancelled => _done.future;
  bool get isCancelled => _done.isCompleted;
  void Function() listen(void Function() listener) {
    if (isCancelled) {
      listener();
      return () {};
    }
    _listeners.add(listener);
    return () => _listeners.remove(listener);
  }

  void cancel() {
    if (_done.isCompleted) return;
    _done.complete();
    for (final listener in _listeners.toList()) {
      listener();
    }
    _listeners.clear();
  }

  void check() {
    if (isCancelled) throw const RequestCancelled();
  }
}

class RequestCancelled implements Exception {
  const RequestCancelled();
  @override
  String toString() => 'Request cancelled.';
}

class ResourceResponse {
  const ResourceResponse(this.data, this.etag);
  final Object? data;
  final String? etag;
}

class ResourceFailure extends AuthFailure {
  const ResourceFailure({
    super.status,
    this.code = 'NETWORK',
    this.fields = const [],
  }) : super('The resource request could not be completed.');
  final String code;
  final List<String> fields;
}

abstract interface class AuthenticatedApi {
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  });
}

typedef AuthenticatedRequest = Future<ResourceResponse> Function(
  String path, {
  String method,
  Map<String, Object?>? body,
  String? ifMatch,
  RequestCancellation? cancellation,
});
