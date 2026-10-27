import 'dart:convert';
import 'dart:math';

import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  testWidgets(
    'Android secure-store write, new adapter read and deletion in isolated test namespace',
    (tester) async {
      final bytes = List<int>.generate(32, (_) => Random.secure().nextInt(256));
      final synthetic = base64UrlEncode(bytes).replaceAll('=', '');
      final storage = FlutterSecureStorage(
        aOptions: AndroidOptions(
          resetOnError: false,
          storageNamespace:
              'buildpro_auth_test_${DateTime.now().microsecondsSinceEpoch}',
        ),
      );
      final first = DeviceCredentialStore(
        storage: storage,
        apiBaseUrl: 'https://storage-test.invalid',
      );
      try {
        debugPrint('E2E secure storage: write/read/delete');
        await first.write(synthetic);
        expect(
          await DeviceCredentialStore(
                storage: storage,
                apiBaseUrl: 'https://storage-test.invalid',
              ).read() ==
              synthetic,
          isTrue,
        );
        await first.delete();
        expect(await first.read() == null, isTrue);
      } finally {
        await first.delete();
      }
    },
    timeout: const Timeout(Duration(minutes: 2)),
  );
}
