import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fakes.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  test('native adapter uses isolated Android encrypted storage and propagates failures', () async {
    debugDefaultTargetPlatformOverride = TargetPlatform.android;
    const channel = MethodChannel(
      'plugins.it_nomads.com/flutter_secure_storage',
    );
    final calls = <MethodCall>[];
    final values = <String, String>{};
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(channel, (call) async {
          calls.add(call);
          if (call.method == 'write') {
            values[(call.arguments as Map)['key'] as String] =
                (call.arguments as Map)['value'] as String;
          }
          if (call.method == 'delete') {
            values.remove((call.arguments as Map)['key']);
          }
          return call.method == 'read'
              ? values[(call.arguments as Map)['key']]
              : null;
        });
    addTearDown(() {
      debugDefaultTargetPlatformOverride = null;
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(channel, null);
    });
    final store = DeviceCredentialStore(apiBaseUrl: 'https://primary.example');
    await store.write(fixtureSecret);
    expect(
      await DeviceCredentialStore(apiBaseUrl: 'https://primary.example')
              .read() ==
          fixtureSecret,
      isTrue,
    );
    expect(
      await DeviceCredentialStore(apiBaseUrl: 'https://other.example').read(),
      isNull,
    );
    await store.delete();
    expect(await store.read(), isNull);
    final options = (calls.first.arguments as Map)['options'] as Map;
    expect(options['storageNamespace'], 'buildpro_authentication');
    expect(options['resetOnError'], 'false');
    expect(options['storageCipherAlgorithm'], 'AES_GCM_NoPadding');
    expect(
      options['keyCipherAlgorithm'],
      'RSA_ECB_OAEPwithSHA_256andMGF1Padding',
    );
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(
          channel,
          (_) async => throw PlatformException(code: 'synthetic'),
        );
    await expectLater(store.read(), throwsA(isA<PlatformException>()));
  });
}
