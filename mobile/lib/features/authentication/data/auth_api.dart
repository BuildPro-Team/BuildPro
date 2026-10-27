import 'dart:async';
import 'dart:convert';

import 'package:buildpro_mobile/core/config/api_config.dart';
import 'package:http/http.dart' as http;

import 'auth_models.dart';

abstract interface class AuthApi {
  Future<MobileLogin> login(String email, String password);
  Future<CurrentSession> me(String secret);
  Future<void> logout(String secret);
  void close();
}

class MobileAuthApi implements AuthApi {
  MobileAuthApi({http.Client? client, String baseUrl = ApiConfig.baseUrl})
    : _client = client ?? http.Client(),
      _base = Uri.parse(baseUrl);
  final http.Client _client;
  final Uri _base;
  static bool validSecret(String value) =>
      RegExp(r'^[A-Za-z0-9_-]{43}$').hasMatch(value);

  Future<Map<String, dynamic>> _request(
    String path, {
    String method = 'GET',
    String? secret,
    Map<String, String>? body,
  }) async {
    if (_base.scheme != 'https' ||
        _base.host.isEmpty ||
        _base.userInfo.isNotEmpty ||
        _base.hasQuery ||
        _base.hasFragment ||
        !['', '/'].contains(_base.path)) {
      throw const AuthFailure(
        'Sign-in requires a trusted HTTPS API address. Contact your administrator.',
      );
    }
    if (secret != null && !validSecret(secret)) {
      throw const AuthFailure(
        'Your session has ended. Please sign in again.',
        status: 401,
      );
    }
    final request = http.Request(method, _base.resolve('/api/v1$path'))
      ..followRedirects = false
      ..maxRedirects = 0;
    request.headers['Accept'] = 'application/json';
    if (secret != null) request.headers['Authorization'] = 'Bearer $secret';
    if (body != null) {
      request.headers['Content-Type'] = 'application/json';
      request.body = jsonEncode(body);
    }
    try {
      final response = await (() async => http.Response.fromStream(
        await _client.send(request),
      ))().timeout(const Duration(seconds: 12));
      if (response.statusCode >= 300) {
        var code = '';
        try {
          code =
              (jsonDecode(response.body) as Map<String, dynamic>)['code']
                  as String? ??
              '';
        } catch (_) {
          /* No server payload echo. */
        }
        final status = response.statusCode;
        final message = status == 401
            ? (code == 'AUTH_INVALID_CREDENTIALS'
                  ? 'The email or password is incorrect, or this account cannot sign in.'
                  : 'Your session has ended. Please sign in again.')
            : status == 403
            ? 'You do not have permission to perform this action.'
            : status == 429
            ? 'Too many sign-in attempts. Please wait before trying again.'
            : status == 503
            ? 'Sign-in is temporarily unavailable. Please try again later.'
            : status >= 400 && status < 500
            ? 'The request could not be accepted. Check your details and try again.'
            : 'BuildPro could not complete this request. Please try again.';
        final retry = int.tryParse(response.headers['retry-after'] ?? '');
        throw AuthFailure(
          message,
          status: status,
          retryAfter: retry?.clamp(1, 3600),
        );
      }
      if (response.statusCode == 204) return {};
      return jsonDecode(response.body) as Map<String, dynamic>;
    } on AuthFailure {
      rethrow;
    } catch (_) {
      throw const AuthFailure(
        'BuildPro could not be reached. Check your connection and try again.',
      );
    }
  }

  @override
  Future<MobileLogin> login(String email, String password) async {
    final body = await _request(
      '/auth/mobile/login',
      method: 'POST',
      body: {'email': email, 'password': password},
    );
    final secret = body['sessionToken'];
    if (body['tokenType'] != 'Bearer' ||
        secret is! String ||
        !validSecret(secret)) {
      throw const AuthFailure(
        'BuildPro returned an invalid session response.',
        status: 503,
      );
    }
    return MobileLogin(secret, CurrentSession.fromJson(body));
  }

  @override
  Future<CurrentSession> me(String secret) async =>
      CurrentSession.fromJson(await _request('/me', secret: secret));
  @override
  Future<void> logout(String secret) async {
    await _request('/auth/logout', method: 'POST', secret: secret);
  }

  @override
  void close() => _client.close();
}
