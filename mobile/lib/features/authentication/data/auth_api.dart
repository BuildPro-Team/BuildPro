import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:buildpro_mobile/core/config/api_config.dart';
import 'package:http/http.dart' as http;

import 'auth_models.dart';
import 'authenticated_transport.dart';

final _imagePath = RegExp(
  r'^/images/(projects|materials|supplier-products|organizations|avatars)/[a-fA-F0-9-]{36}(?:/materials/[a-fA-F0-9-]{36})?$',
);
const _maxImageBytes = 5 * 1024 * 1024;

abstract interface class AuthApi {
  Future<MobileLogin> login(String email, String password);
  Future<CurrentSession> me(String secret);
  Future<void> logout(String secret);
  void close();
}

class MobileAuthApi implements AuthApi, AuthenticatedApi {
  MobileAuthApi({
    http.Client? client,
    String baseUrl = ApiConfig.baseUrl,
    Duration resourceTimeout = const Duration(seconds: 12),
  }) : _client = client ?? http.Client(),
       _base = Uri.parse(baseUrl),
       _resourceTimeout = Duration(
         milliseconds: resourceTimeout.inMilliseconds.clamp(1, 12000),
       );
  final http.Client _client;
  final Uri _base;
  final Duration _resourceTimeout;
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
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    cancellation.check();
    if (_base.scheme != 'https' ||
        _base.host.isEmpty ||
        _base.userInfo.isNotEmpty ||
        _base.hasQuery ||
        _base.hasFragment ||
        !['', '/'].contains(_base.path)) {
      throw const ResourceFailure(code: 'HTTPS_REQUIRED');
    }
    if (!validSecret(secret)) {
      throw const ResourceFailure(status: 401, code: 'AUTH_REQUIRED');
    }
    if (!path.startsWith('/') ||
        path.startsWith('//') ||
        path.contains('\\') ||
        path.contains('#')) {
      throw const ResourceFailure(status: 400, code: 'INVALID_REQUEST');
    }
    final imageRoute = _imagePath.hasMatch(path);
    final imageRead = imageRoute && method == 'GET';
    final imageUpload = imageRoute && method == 'PUT';
    final imageBytes = body?['imageBytes'];
    final imageType = body?['imageType'];
    const imageTypes = ['image/jpeg', 'image/png'];
    if (imageUpload &&
        (imageBytes is! Uint8List ||
            imageBytes.isEmpty ||
            imageBytes.length > _maxImageBytes ||
            !imageTypes.contains(imageType))) {
      throw const ResourceFailure(status: 400, code: 'INVALID_IMAGE');
    }
    final abort = Completer<void>();
    void stop() {
      if (!abort.isCompleted) abort.complete();
    }

    // Stop observing this request after completion; no listener accumulates on a session.
    final unwatch = cancellation.listen(stop);
    final timer = Timer(_resourceTimeout, stop);
    final request =
        http.AbortableRequest(
            method,
            _base.resolve('/api/v1$path'),
            abortTrigger: abort.future,
          )
          ..followRedirects = false
          ..maxRedirects = 0;
    request.headers.addAll({
      'Accept': imageRead ? 'image/jpeg, image/png' : 'application/json',
      'Authorization': 'Bearer $secret',
      'Cache-Control': 'no-store',
    });
    if (ifMatch != null) request.headers['If-Match'] = ifMatch;
    if (imageUpload) {
      request.headers['Content-Type'] = imageType as String;
      request.bodyBytes = imageBytes as Uint8List;
    } else if (body != null) {
      request.headers['Content-Type'] = 'application/json';
      request.body = jsonEncode(body);
    }
    try {
      final streamed = await _client.send(request).timeout(_resourceTimeout);
      if (imageRead && streamed.statusCode == 200) {
        if (!imageTypes.contains(streamed.headers['content-type']) ||
            (streamed.contentLength ?? 0) > _maxImageBytes) {
          throw const ResourceFailure(code: 'INVALID_IMAGE');
        }
        final bytes = BytesBuilder(copy: false);
        await for (final chunk in streamed.stream.timeout(_resourceTimeout)) {
          cancellation.check();
          if (bytes.length + chunk.length > _maxImageBytes) {
            throw const ResourceFailure(code: 'INVALID_IMAGE');
          }
          bytes.add(chunk);
        }
        return ResourceResponse(bytes.takeBytes(), streamed.headers['etag']);
      }
      final response = await http.Response.fromStream(streamed)
          .timeout(_resourceTimeout);
      cancellation.check();
      if (response.statusCode < 200 || response.statusCode >= 300) {
        var code = '';
        var fields = <String>[];
        try {
          final error = jsonDecode(response.body);
          if (error is Map<String, dynamic>) {
            if (error['code'] is String) code = error['code'] as String;
            final errors = error['errors'];
            if (errors is Map) {
              fields = [
                'name',
                'userId',
                'expectedProjectRevision',
                'materialCategoryId',
                'defaultUnit',
                'specification',
                'requiredDate',
                'taskId',
                'materialId',
                'requestedQuantity',
                'comments',
                'companyName',
                'supplierProductCode',
                'availabilityStatus',
                'productDescription',
              ].where(errors.containsKey).toList();
            }
          }
        } catch (_) {
          /* Untrusted payloads never enter diagnostics or UI. */
        }
        throw ResourceFailure(
          status: response.statusCode,
          code: code,
          fields: fields,
        );
      }
      return ResourceResponse(
        response.statusCode == 204 ? null : jsonDecode(response.body),
        response.headers['etag'],
      );
    } on ResourceFailure {
      rethrow;
    } on RequestCancelled {
      rethrow;
    } catch (_) {
      cancellation.check();
      throw ResourceFailure(
        code: abort.isCompleted ? 'TIMEOUT' : 'INVALID_OR_UNAVAILABLE',
      );
    } finally {
      unwatch();
      timer.cancel();
      stop();
    }
  }

  @override
  void close() => _client.close();
}
