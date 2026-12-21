import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import '../integration/supplier_catalog_acceptance.dart';

void main() {
  debugPrint('ANDROID_SUPPLIER_STARTUP: ENTRYPOINT_REACHED');
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  debugPrint('ANDROID_SUPPLIER_STARTUP: BINDING_INITIALIZED');

  testWidgets('Android Supplier Catalog over trusted HTTPS with Keystore', (
    tester,
  ) async {
    debugPrint('ANDROID_SUPPLIER_STARTUP: FIRST_TEST_STARTED');
    expect(
      Platform.isAndroid,
      isTrue,
      reason: 'An Android target is required.',
    );
    const origin = String.fromEnvironment('BUILDPRO_E2E_API');
    expect(origin == 'https://10.0.2.2:55518', isTrue);
    expect(
      const String.fromEnvironment('BUILDPRO_E2E_DISPOSABLE') ==
          'buildpro_test_clients18',
      isTrue,
    );
    const ca = String.fromEnvironment('BUILDPRO_E2E_CA_BASE64');
    expect(
      ca.isNotEmpty,
      isTrue,
      reason: 'The disposable fixture CA is required.',
    );
    final namespace =
        'buildpro_supplier_e2e_${DateTime.now().microsecondsSinceEpoch}';
    await tester.runAsync(
      () => verifySupplierCatalog(
        origin: origin,
        ca: base64Decode(ca),
        accounts: const {
          'supplier': (
            email: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_SUPPLIER_EMAIL',
            ),
            password: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_SUPPLIER_PASSWORD',
            ),
          ),
          'supplierTwo': (
            email: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_SUPPLIERTWO_EMAIL',
            ),
            password: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_SUPPLIERTWO_PASSWORD',
            ),
          ),
          'procurementOfficer': (
            email: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_PROCUREMENTOFFICER_EMAIL',
            ),
            password: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_PROCUREMENTOFFICER_PASSWORD',
            ),
          ),
          'manager': (
            email: String.fromEnvironment('BUILDPRO_E2E_CATALOG_MANAGER_EMAIL'),
            password: String.fromEnvironment(
              'BUILDPRO_E2E_CATALOG_MANAGER_PASSWORD',
            ),
          ),
        },
        openStore: (role) => DeviceCredentialStore(
          apiBaseUrl: origin,
          storage: FlutterSecureStorage(
            aOptions: AndroidOptions(
              resetOnError: false,
              storageNamespace: '${namespace}_$role',
            ),
          ),
        ),
      ),
    );
  }, timeout: const Timeout(Duration(minutes: 10)));
  debugPrint('ANDROID_SUPPLIER_STARTUP: TEST_REGISTERED');
}
