import 'dart:async';

import '../../authentication/data/authenticated_transport.dart';
import 'catalog_transport.dart';

/// Bridges catalog requests to the authentication-owned bearer transport.
///
/// This adapter never observes or stores a credential. Session invalidation,
/// bearer attachment, request cancellation, and HTTP 401 handling remain owned
/// by [AuthenticatedRequest].
final class AuthenticatedCatalogTransport implements CatalogTransport {
  const AuthenticatedCatalogTransport(this._request);

  final AuthenticatedRequest _request;

  @override
  Future<CatalogTransportResponse> send(
    CatalogTransportRequest request, {
    required CatalogCancellation cancellation,
  }) async {
    if (cancellation.isCancelled) throw const CatalogRequestCancelled();
    final authCancellation = RequestCancellation();
    unawaited(
      cancellation.whenCancelled.then((_) => authCancellation.cancel()),
    );
    final path = Uri(
      path: request.path.substring('/api/v1'.length),
      queryParameters: request.query.isEmpty ? null : request.query,
    ).toString();
    try {
      final response = await _request(
        path,
        method: switch (request.method) {
          CatalogHttpMethod.get => 'GET',
          CatalogHttpMethod.post => 'POST',
          CatalogHttpMethod.patch => 'PATCH',
        },
        body: request.jsonBody,
        ifMatch: request.ifMatch,
        cancellation: authCancellation,
      );
      if (cancellation.isCancelled) throw const CatalogRequestCancelled();
      return CatalogTransportResponse(
        statusCode: request.method == CatalogHttpMethod.post ? 201 : 200,
        json: response.data,
        etag: response.etag,
      );
    } on RequestCancelled {
      throw const CatalogRequestCancelled();
    } on ResourceFailure catch (failure) {
      if (failure.status > 0) {
        return CatalogTransportResponse(
          statusCode: failure.status,
          json: {
            if (failure.code.isNotEmpty) 'code': failure.code,
            if (failure.fields.isNotEmpty)
              'errors': {for (final field in failure.fields) field: const []},
          },
        );
      }
      throw CatalogTransportException(
        failure.code == 'TIMEOUT'
            ? CatalogTransportErrorKind.timeout
            : CatalogTransportErrorKind.unavailable,
      );
    } finally {
      authCancellation.cancel();
    }
  }
}
