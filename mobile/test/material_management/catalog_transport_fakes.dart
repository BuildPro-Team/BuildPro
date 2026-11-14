import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';

final class FakeCatalogTransport implements CatalogTransport {
  final List<CatalogTransportRequest> requests = [];
  final List<Object> outcomes = [];

  @override
  Future<CatalogTransportResponse> send(
    CatalogTransportRequest request, {
    required CatalogCancellation cancellation,
  }) async {
    requests.add(request);
    if (cancellation.isCancelled) throw const CatalogRequestCancelled();
    if (outcomes.isEmpty) throw StateError('No fake transport outcome.');
    final outcome = outcomes.removeAt(0);
    if (outcome is Exception) throw outcome;
    return outcome as CatalogTransportResponse;
  }
}
