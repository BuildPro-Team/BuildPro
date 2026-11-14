enum MaterialCatalogFailureKind {
  invalidRequest,
  unauthorized,
  forbidden,
  notFound,
  conflict,
  preconditionFailed,
  payloadTooLarge,
  unsupportedMediaType,
  validation,
  preconditionRequired,
  unavailable,
  timeout,
  cancelled,
  invalidResponse,
}

final class MaterialCatalogFailure implements Exception {
  const MaterialCatalogFailure({
    required this.kind,
    required this.code,
    this.status = 0,
    this.fieldErrors = const {},
    this.writeOutcomeMayBeUnknown = false,
  });

  final MaterialCatalogFailureKind kind;
  final String code;
  final int status;
  final Map<String, List<String>> fieldErrors;
  final bool writeOutcomeMayBeUnknown;

  @override
  String toString() => 'Material catalog request failed ($status, $code).';
}
