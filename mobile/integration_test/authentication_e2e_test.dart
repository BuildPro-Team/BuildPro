import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';
import 'package:integration_test/integration_test.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  testWidgets(
    'Android real HTTPS login, OS credential storage, reopen, logout and revoked-token rejection',
    (tester) async {
      const base = String.fromEnvironment('BUILDPRO_E2E_API');
      const email = String.fromEnvironment('BUILDPRO_E2E_EMAIL');
      const password = String.fromEnvironment('BUILDPRO_E2E_PASSWORD');
      const ca = String.fromEnvironment('BUILDPRO_E2E_CA_BASE64');
      expect(
        const String.fromEnvironment('BUILDPRO_E2E_DISPOSABLE'),
        'buildpro_test_clients18',
      );
      expect(Uri.parse(base).host, '10.0.2.2');
      expect(Uri.parse(base).scheme, 'https');
      expect(email.endsWith('@buildpro.test'), isTrue);
      MobileAuthApi api() => MobileAuthApi(
        baseUrl: base,
        client: IOClient(
          HttpClient(
            context: SecurityContext(withTrustedRoots: false)
              ..setTrustedCertificatesBytes(base64Decode(ca)),
          ),
        ),
      );
      final storage = FlutterSecureStorage(
        aOptions: AndroidOptions(
          resetOnError: false,
          storageNamespace:
              'buildpro_e2e_${DateTime.now().microsecondsSinceEpoch}',
        ),
      );
      DeviceCredentialStore store() =>
          DeviceCredentialStore(storage: storage, apiBaseUrl: base);
      final first = AuthController(api(), store());
      AuthController? reopened;
      String? issued;
      try {
        await tester.pumpWidget(BuildProApp(authController: first));
        await tester.pumpAndSettle();
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Email address'),
          email,
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Password'),
          password,
        );
        await tester.ensureVisible(find.text('Sign in'));
        await tester.tap(find.text('Sign in'));
        await tester.pumpAndSettle(const Duration(milliseconds: 100));
        for (
          var i = 0;
          i < 100 && first.status != AuthStatus.authenticated;
          i++
        ) {
          await tester.pump(const Duration(milliseconds: 100));
        }
        expect(first.status == AuthStatus.authenticated, isTrue);
        await tester.pumpAndSettle();
        expect(find.text('Welcome, Client Fixture User'), findsOneWidget);
        issued = await store().read();
        expect(issued != null, isTrue);
        await tester.pumpWidget(const SizedBox());
        first.dispose();
        reopened = AuthController(api(), store());
        await tester.pumpWidget(BuildProApp(authController: reopened));
        for (
          var i = 0;
          i < 100 && reopened.status != AuthStatus.authenticated;
          i++
        ) {
          await tester.pump(const Duration(milliseconds: 100));
        }
        expect(reopened.status == AuthStatus.authenticated, isTrue);
        await tester.tap(find.text('Sign out'));
        for (var i = 0; i < 100 && reopened.pending; i++) {
          await tester.pump(const Duration(milliseconds: 100));
        }
        await tester.pumpAndSettle();
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        expect(await store().read() == null, isTrue);
        expect(reopened.remoteLogoutUnconfirmed, isFalse);
        final replay = api();
        try {
          await expectLater(
            replay.me(issued!),
            throwsA(isA<AuthFailure>().having((e) => e.status, 'status', 401)),
          );
        } finally {
          replay.close();
        }
      } finally {
        await tester.pumpWidget(const SizedBox());
        reopened?.dispose();
        if (reopened == null) {
          first.dispose();
        }
        if (issued != null) {
          final cleanup = api();
          try {
            await cleanup.logout(issued);
          } catch (_) {
          } finally {
            cleanup.close();
          }
        }
        await store().delete();
      }
    },
  );
}
