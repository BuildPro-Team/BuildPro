import 'dart:convert';

import 'package:buildpro_mobile/core/config/api_config.dart';
import 'package:buildpro_mobile/core/errors/app_exception.dart';
import 'package:http/http.dart' as http;

abstract interface class HealthService {
  Future<ApiHealth> fetchHealth();

  void close();
}

class BuildProApiClient implements HealthService {
  BuildProApiClient({http.Client? client}) : _client = client ?? http.Client();

  final http.Client _client;

  @override
  Future<ApiHealth> fetchHealth() async {
    try {
      final response = await _client
          .get(
            ApiConfig.endpoint('/api/v1/health'),
            headers: const {'Accept': 'application/json'},
          )
          .timeout(const Duration(seconds: 6));

      if (response.statusCode != 200) {
        throw AppException(
          'The BuildPro API returned HTTP ${response.statusCode}.',
        );
      }

      final body = jsonDecode(response.body) as Map<String, dynamic>;
      return ApiHealth(
        status: body['status'] as String? ?? 'unknown',
        service: body['service'] as String? ?? 'BuildPro.Api',
        apiVersion: body['apiVersion'] as String? ?? 'v1',
      );
    } on AppException {
      rethrow;
    } catch (_) {
      throw const AppException('The BuildPro API is not reachable.');
    }
  }

  @override
  void close() => _client.close();
}

class ApiHealth {
  const ApiHealth({
    required this.status,
    required this.service,
    required this.apiVersion,
  });

  final String status;
  final String service;
  final String apiVersion;
}
