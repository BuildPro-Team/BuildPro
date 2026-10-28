import 'dart:async';

enum CatalogHttpMethod { get, post, patch }

final class CatalogTransportRequest {
  CatalogTransportRequest({
    required this.method,
    required String path,
    Map<String, String> query = const {},
    Map<String, Object?>? jsonBody,
    String? ifMatch,
  }) : path = _validatePath(path),
       query = Map.unmodifiable(query),
       jsonBody = jsonBody == null ? null : Map.unmodifiable(jsonBody),
       ifMatch = _validateIfMatch(ifMatch);

  final CatalogHttpMethod method;
  final String path;
  final Map<String, String> query;
  final Map<String, Object?>? jsonBody;
  final String? ifMatch;

  Uri resolve(Uri apiBase) => apiBase
      .resolve(path)
      .replace(queryParameters: query.isEmpty ? null : query);

  static String _validatePath(String value) {
    if (!value.startsWith('/api/v1/') ||
        value.startsWith('//') ||
        value.contains(r'\') ||
        value.contains('?') ||
        value.contains('#') ||
        value.contains('%') ||
        value.split('/').any((segment) => segment == '.' || segment == '..') ||
        Uri.tryParse(value)?.hasScheme == true) {
      throw ArgumentError.value(
        value,
        'path',
        'A relative /api/v1 path is required.',
      );
    }
    return value;
  }

  static String? _validateIfMatch(String? value) {
    if (value == null) return null;
    final valid = RegExp(r'^"(?:mc-v1|m-v1)\.[A-Za-z0-9_-]{43}"$')
        .hasMatch(value);
    if (!valid) {
      throw ArgumentError.value(
        value,
        'ifMatch',
        'A strong catalog ETag is required.',
      );
    }
    return value;
  }
}

final class CatalogTransportResponse {
  const CatalogTransportResponse({
    required this.statusCode,
    this.json,
    this.etag,
  });

  final int statusCode;
  final Object? json;
  final String? etag;
}

abstract interface class CatalogCancellation {
  bool get isCancelled;
  Future<void> get whenCancelled;
}

final class CatalogCancellationSignal implements CatalogCancellation {
  final Completer<void> _cancelled = Completer<void>();

  @override
  bool get isCancelled => _cancelled.isCompleted;

  @override
  Future<void> get whenCancelled => _cancelled.future;

  void cancel() {
    if (!_cancelled.isCompleted) _cancelled.complete();
  }
}

enum CatalogTransportErrorKind { timeout, unavailable }

final class CatalogTransportException implements Exception {
  const CatalogTransportException(this.kind);

  final CatalogTransportErrorKind kind;

  @override
  String toString() => 'Catalog transport failed (${kind.name}).';
}

final class CatalogRequestCancelled implements Exception {
  const CatalogRequestCancelled();

  @override
  String toString() => 'Catalog request cancelled.';
}

abstract interface class CatalogTransport {
  Future<CatalogTransportResponse> send(
    CatalogTransportRequest request, {
    required CatalogCancellation cancellation,
  });
}
