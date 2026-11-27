import 'package:flutter/foundation.dart';

import '../../authentication/data/authenticated_transport.dart';
import '../../material_management/data/catalog_transport.dart';
import '../data/supplier_input.dart';

final class SupplierTask<T> extends ChangeNotifier {
  RequestCancellation? _current;
  bool pending = false;
  T? data;
  Object? error;

  Future<void> run(
    Future<T> Function(RequestCancellation) action, {
    bool replacePending = true,
    void Function(T)? onSuccess,
    Future<void> Function(Object, RequestCancellation)? onFailure,
  }) async {
    if (pending && !replacePending) return;
    _current?.cancel();
    final cancel = RequestCancellation();
    _current = cancel;
    pending = true;
    data = null;
    error = null;
    notifyListeners();
    try {
      final value = await action(cancel);
      cancel.check();
      data = value;
      onSuccess?.call(value);
    } on RequestCancelled {
      // An obsolete operation has no UI result.
    } catch (failure) {
      if (!cancel.isCancelled) {
        error = failure;
        await onFailure?.call(failure, cancel);
      }
    } finally {
      if (identical(_current, cancel) && !cancel.isCancelled) {
        pending = false;
        notifyListeners();
      }
    }
  }

  @override
  void dispose() {
    _current?.cancel();
    _current = null;
    super.dispose();
  }
}

Future<T> runCatalogLookup<T>(
  RequestCancellation cancellation,
  Future<T> Function(CatalogCancellation) action,
) async {
  final local = CatalogCancellationSignal();
  final unwatch = cancellation.listen(local.cancel);
  try {
    cancellation.check();
    final result = await action(local);
    cancellation.check();
    return result;
  } on CatalogRequestCancelled {
    throw const RequestCancelled();
  } finally {
    unwatch();
    local.cancel();
  }
}

bool supplierNeedsRefresh(Object failure) =>
    failure is ResourceFailure &&
    (failure.status == 0 ||
        failure.status >= 500 ||
        failure.status == 412 ||
        failure.status == 428 ||
        const {
          'SUPPLIER_VERSION_CONFLICT',
          'SUPPLIER_PROFILE_EXISTS',
          'SUPPLIER_INACTIVE',
        }.contains(failure.code));

String supplierFailureText(Object error) {
  if (error is SupplierInputError) return error.message;
  if (error is ResourceFailure) {
    return switch (error.code) {
      'SUPPLIER_PROFILE_EXISTS' =>
        'A profile already exists for your organization.',
      'SUPPLIER_MATERIAL_EXISTS' => 'This material already has a listing.',
      'SUPPLIER_SKU_EXISTS' => 'That supplier SKU is already in use.',
      'SUPPLIER_INACTIVE' =>
        'The supplier profile must be active to change listings.',
      'SUPPLIER_VERSION_CONFLICT' =>
        'This record changed. Review current values before saving again.',
      'SUPPLIER_PRECONDITION_REQUIRED' =>
        'Reload this record to obtain its current revision.',
      'INVALID_RESPONSE' =>
        'The supplier service returned an invalid response.',
      _ => switch (error.status) {
        401 => 'Sign in again to continue.',
        403 =>
          'Your account cannot access this supplier workspace or operation.',
        404 => 'This supplier resource is no longer available.',
        422 => 'Check the highlighted supplier values.',
        400 ||
        409 ||
        412 ||
        413 ||
        415 ||
        428 => 'The supplier request could not be accepted.',
        _ => 'The supplier service is temporarily unavailable. Try again.',
      },
    };
  }
  return 'This information could not be loaded. Try again.';
}

String? supplierFieldError(Object? error, String field) {
  if (error is SupplierInputError && error.field == field) return error.message;
  if (error is ResourceFailure && error.fields.contains(field)) {
    return 'The supplied value is invalid.';
  }
  return null;
}
