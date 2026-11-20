import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:flutter_test/flutter_test.dart';

import 'supplier_catalog_acceptance.dart';

final class _HostStore implements CredentialStore {
  String? _secret;

  @override
  Future<String?> read() async => _secret;

  @override
  Future<void> write(String value) async => _secret = value;

  @override
  Future<void> delete() async => _secret = null;
}

void main() {
  test(
    'host Flutter verifies the Supplier contract over trusted HTTPS',
    () async {
      final file = Platform.environment['BUILDPRO_LIVE_FIXTURE_FILE'];
      final ca = Platform.environment['BUILDPRO_LIVE_CA_FILE'];
      if (file == null || ca == null) {
        fail('Set explicit disposable fixture and CA paths.');
      }
      expect((await File(file).stat()).mode & 0x3f, 0);
      final fixture =
          jsonDecode(await File(file).readAsString()) as Map<String, dynamic>;
      expect(fixture['disposableDatabase'], 'buildpro_test_clients18');
      final accounts = fixture['accounts'] as Map<String, dynamic>;
      final stores = <String, _HostStore>{};
      await verifySupplierCatalog(
        origin: 'https://127.0.0.1:55518',
        ca: await File(ca).readAsBytes(),
        accounts: {
          for (final role in supplierFixtureRoles)
            role: (
              email: accounts[role]['email'] as String,
              password: accounts[role]['password'] as String,
            ),
        },
        openStore: (namespace) => stores.putIfAbsent(namespace, _HostStore.new),
      );
    },
  );
}
