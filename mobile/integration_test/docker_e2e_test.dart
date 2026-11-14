import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/project_management/data/project_api.dart';
import 'package:buildpro_mobile/features/project_management/data/project_models.dart';
import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';
import 'package:integration_test/integration_test.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets(
    'Android against actual Docker HTTPS: sign-in, Project write/read, OS storage, logout',
    (tester) async {
      const url = String.fromEnvironment('BUILDPRO_E2E_API');
      const email = String.fromEnvironment('BUILDPRO_E2E_EMAIL');
      const password = String.fromEnvironment('BUILDPRO_E2E_PASSWORD');
      const ca = String.fromEnvironment('BUILDPRO_E2E_CA_BASE64');
      const marker = String.fromEnvironment('BUILDPRO_E2E_DISPOSABLE');
      var phase = 'owned Docker test identity';
      final owners = <AuthController>[];
      String? issued;
      try {
        expect(marker, 'buildpro_test_docker_native');
        expect(url, 'https://localhost:8443');
        expect(email, 'docker-demo@buildpro.test');
        expect(password.length >= 32, isTrue);
        expect(ca.isNotEmpty, isTrue);
      } catch (_) {
        throw TestFailure('Invalid disposable Docker fixture metadata; test not started.');
      }

      MobileAuthApi transport() => MobileAuthApi(
        baseUrl: url,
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
              'buildpro_docker_native_${DateTime.now().microsecondsSinceEpoch}',
        ),
      );
      DeviceCredentialStore store() =>
          DeviceCredentialStore(storage: storage, apiBaseUrl: url);
      AuthController owner() {
        final auth = AuthController(transport(), store());
        owners.add(auth);
        return auth;
      }

      Future<void> waitFor(bool Function() ready) async {
        for (var attempt = 0; attempt < 300; attempt++) {
          await tester.pump(const Duration(milliseconds: 100));
          if (ready()) return;
        }
        throw TestFailure('Docker native phase deadline exceeded; sensitive diagnostics suppressed.');
      }

      Future<void> settle() async {
        await tester.pumpAndSettle(
          const Duration(milliseconds: 100),
          EnginePhase.sendSemanticsUpdate,
          const Duration(seconds: 30),
        );
      }

      try {
        final first = owner();
        phase = 'Docker HTTPS anonymous startup';
        await tester.pumpWidget(BuildProApp(authController: first));
        await waitFor(() => first.status != AuthStatus.checking);
        await settle();
        expect(find.text('Sign in to BuildPro'), findsOneWidget);

        phase = 'real Docker HTTPS login and OS keychain';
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
        await waitFor(() => !first.pending);
        await settle();
        expect(first.status, AuthStatus.authenticated);
        expect(find.text('Welcome, Docker Demo User'), findsOneWidget);
        expect(first.current?.roles, contains('MANAGER'));
        issued = await store().read();
        expect(issued, isNotNull);

        phase = 'Project create/list/detail through Docker PostgreSQL';
        final projects = ProjectApi(first.request);
        const name = 'Docker Android verified Project';
        final created = await projects.create(name, RequestCancellation());
        expect(created.project.name, name);
        expect(created.project.status, 'ACTIVE');
        expect(strongProjectTag(created.etag), isTrue);
        final listing = await projects.list(
          const ProjectQuery(search: name),
          RequestCancellation(),
        );
        expect(listing.data.any((project) => project.id == created.project.id), isTrue);
        final detail = await projects.detail(
          created.project.id,
          RequestCancellation(),
        );
        expect(detail.project.name, name);
        expect(detail.etag, created.etag);

        phase = 'restore Docker session from Android OS storage';
        await tester.pumpWidget(const SizedBox());
        owners.remove(first);
        first.dispose();
        final reopened = owner();
        await tester.pumpWidget(BuildProApp(authController: reopened));
        await waitFor(() => reopened.status != AuthStatus.checking);
        await settle();
        expect(reopened.status, AuthStatus.authenticated);
        expect(
          (await ProjectApi(reopened.request).detail(
            created.project.id,
            RequestCancellation(),
          )).project.name,
          name,
        );

        phase = 'Docker logout and revoked Bearer replay rejection';
        await tester.tap(find.text('Sign out'));
        await waitFor(() => !reopened.pending);
        await settle();
        expect(reopened.remoteLogoutUnconfirmed, isFalse);
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        expect(await store().read(), isNull);
        final replay = transport();
        try {
          await expectLater(
            replay.me(issued!),
            throwsA(isA<AuthFailure>().having((e) => e.status, 'status', 401)),
          );
        } finally {
          replay.close();
        }
        debugPrint('PASS: actual Flutter Android to disposable Docker HTTPS/PostgreSQL, Project write/read, OS storage/reopen, logout and revoked Bearer.');
      } catch (_) {
        throw TestFailure(
          'Native Docker integration failed during $phase; credential-bearing diagnostics suppressed.',
        );
      } finally {
        await tester.pumpWidget(const SizedBox());
        for (final controller in owners) {
          controller.dispose();
        }
        if (issued != null) {
          final cleanup = transport();
          try {
            await cleanup.logout(issued);
          } catch (_) {
            // The session may already have been revoked by the assertion.
          } finally {
            cleanup.close();
          }
        }
        await store().delete();
      }
    },
    timeout: const Timeout(Duration(minutes: 5)),
  );
}
