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

import 'support/native_fixture.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  testWidgets(
    'Android real HTTPS login, OS credential storage, reopen, logout and revoked-token rejection',
    (tester) async {
      const base = String.fromEnvironment('BUILDPRO_E2E_API');
      const email = String.fromEnvironment('BUILDPRO_E2E_EMAIL');
      const password = String.fromEnvironment('BUILDPRO_E2E_PASSWORD');
      const ca = String.fromEnvironment('BUILDPRO_E2E_CA_BASE64');
      final fixture = nativeFixtureDefines();
      expect(validNativeFixture(fixture), isTrue);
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
      var firstDisposed = false;
      AuthController? reopened;
      String? issued;
      try {
        debugPrint('E2E authentication: anonymous startup');
        await tester.pumpWidget(BuildProApp(authController: first));
        await tester.pumpAndSettle(
          const Duration(milliseconds: 100),
          EnginePhase.sendSemanticsUpdate,
          const Duration(seconds: 30),
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Email address'),
          email,
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Password'),
          password,
        );
        debugPrint('E2E authentication: login');
        await tester.ensureVisible(find.text('Sign in'));
        await tester.tap(find.text('Sign in'));
        await waitFor(tester, () => !first.pending, 'login completion');
        expect(first.status == AuthStatus.authenticated, isTrue);
        if (fixture['kind'] == 'docker-step23') {
          expect(first.current!.id == fixture['manager'], isTrue);
          expect(first.current!.organizationId == fixture['buyer'], isTrue);
        }
        await tester.pumpAndSettle(
          const Duration(milliseconds: 100),
          EnginePhase.sendSemanticsUpdate,
          const Duration(seconds: 30),
        );
        expect(find.text('Welcome, Client Fixture User'), findsOneWidget);
        issued = await store().read();
        expect(issued != null, isTrue);
        await tester.pumpWidget(const SizedBox());
        first.dispose();
        firstDisposed = true;
        debugPrint('E2E authentication: reopen from OS storage');
        reopened = AuthController(api(), store());
        await tester.pumpWidget(BuildProApp(authController: reopened));
        await waitFor(
          tester,
          () => reopened!.status != AuthStatus.checking,
          'session restoration',
        );
        expect(reopened.status == AuthStatus.authenticated, isTrue);
        debugPrint('E2E authentication: logout');
        await tester.tap(find.text('Sign out'));
        await waitFor(tester, () => !reopened!.pending, 'logout completion');
        await tester.pumpAndSettle(
          const Duration(milliseconds: 100),
          EnginePhase.sendSemanticsUpdate,
          const Duration(seconds: 30),
        );
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        expect(await store().read() == null, isTrue);
        expect(reopened.remoteLogoutUnconfirmed, isFalse);
        debugPrint('E2E authentication: revoked-token rejection');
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
        if (!firstDisposed) {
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
    timeout: const Timeout(Duration(minutes: 3)),
  );
}

Future<void> waitFor(
  WidgetTester tester,
  bool Function() complete,
  String phase,
) async {
  for (var i = 0; i < 300; i++) {
    await tester.pump(const Duration(milliseconds: 100));
    if (complete()) return;
  }
  throw TestFailure(
    'Timed out during $phase. Credential diagnostics suppressed.',
  );
}
