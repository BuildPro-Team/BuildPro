import 'package:flutter/foundation.dart';

import '../../authentication/data/authenticated_transport.dart';
import '../data/project_models.dart';

/// A query owns one response and cancellation scope; old results never win.
class ProjectRead<T> extends ChangeNotifier {
  ProjectRead(this.load, {T? initial})
    : data = initial,
      loading = initial == null;
  final Future<T> Function(RequestCancellation) load;
  T? data;
  bool loading;
  ProjectFailure? error;
  RequestCancellation? _request;
  bool _disposed = false;
  Future<void> refresh() async {
    _request?.cancel();
    final request = RequestCancellation();
    _request = request;
    data = null;
    error = null;
    loading = true;
    notifyListeners();
    try {
      final result = await load(request);
      if (_disposed || request.isCancelled) return;
      data = result;
      loading = false;
      notifyListeners();
    } on RequestCancelled {
      /* Identity/route owners remove obsolete views. */
    } on ProjectFailure catch (failure) {
      if (!_disposed && !request.isCancelled) fail(failure);
    } catch (_) {
      if (!_disposed && !request.isCancelled) fail(const ProjectFailure());
    }
  }

  void replace(T value) {
    _request?.cancel();
    data = value;
    error = null;
    loading = false;
    notifyListeners();
  }

  void fail(ProjectFailure failure) {
    _request?.cancel();
    data = null;
    loading = false;
    error = failure;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _request?.cancel();
    super.dispose();
  }
}

class ProjectWrite extends ChangeNotifier {
  RequestCancellation? _request;
  bool _disposed = false;
  bool get pending => _request != null;
  ProjectFailure? error;
  void clear() {
    error = null;
    notifyListeners();
  }

  Future<T?> run<T>(Future<T> Function(RequestCancellation) action) async {
    if (pending || _disposed) return null;
    final request = RequestCancellation();
    _request = request;
    error = null;
    notifyListeners();
    try {
      final value = await action(request);
      if (_disposed || request.isCancelled) return null;
      return value;
    } on RequestCancelled {
      return null;
    } on ProjectFailure catch (failure) {
      if (!_disposed && !request.isCancelled) error = failure;
      return null;
    } catch (_) {
      if (!_disposed && !request.isCancelled) error = const ProjectFailure();
      return null;
    } finally {
      if (_request == request) _request = null;
      if (!_disposed) notifyListeners();
    }
  }

  @override
  void dispose() {
    _disposed = true;
    _request?.cancel();
    super.dispose();
  }
}
