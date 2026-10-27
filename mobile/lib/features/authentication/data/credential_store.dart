import 'dart:convert';

import 'package:buildpro_mobile/core/config/api_config.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'auth_models.dart';

abstract interface class CredentialStore {
  Future<String?> read();
  Future<void> write(String secret);
  Future<void> delete();
}

class DeviceCredentialStore implements CredentialStore {
  DeviceCredentialStore({
    FlutterSecureStorage? storage,
    String apiBaseUrl = ApiConfig.baseUrl,
  }) : _storage =
           storage ??
           const FlutterSecureStorage(
             aOptions: AndroidOptions(
               resetOnError: false,
               storageNamespace: 'buildpro_authentication',
             ),
           ),
       key =
           'authentication_session.${base64UrlEncode(utf8.encode(Uri.parse(apiBaseUrl).origin))}';
  final FlutterSecureStorage _storage;
  final String key;
  void _androidOnly() {
    if (kIsWeb || defaultTargetPlatform != TargetPlatform.android) {
      throw const AuthFailure(
        'Secure sign-in is currently supported on Android only.',
      );
    }
  }

  @override
  Future<String?> read() {
    _androidOnly();
    return _storage.read(key: key);
  }

  @override
  Future<void> write(String secret) {
    _androidOnly();
    return _storage.write(key: key, value: secret);
  }

  @override
  Future<void> delete() {
    _androidOnly();
    return _storage.delete(key: key);
  }
}
