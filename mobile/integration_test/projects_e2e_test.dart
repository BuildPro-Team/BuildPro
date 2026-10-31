import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/io_client.dart';
import 'package:integration_test/integration_test.dart';
import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/project_management/data/project_api.dart';
import 'package:buildpro_mobile/features/project_management/data/project_models.dart';

import 'support/native_fixture.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  testWidgets(
    'Android Projects: nine real HTTPS APIs, scoped roles, ETags, OS storage/reopen and revoked bearer',
    (tester) async {
      const base = String.fromEnvironment('BUILDPRO_E2E_API');
      const password = String.fromEnvironment('BUILDPRO_E2E_PASSWORD');
      const emails = {
        'manager': String.fromEnvironment('BUILDPRO_E2E_EMAIL'),
        'engineer': String.fromEnvironment('BUILDPRO_E2E_ENGINEER_EMAIL'),
        'procurement': String.fromEnvironment('BUILDPRO_E2E_PROCUREMENT_EMAIL'),
        'supplier': String.fromEnvironment('BUILDPRO_E2E_SUPPLIER_EMAIL'),
        'administrator': String.fromEnvironment(
          'BUILDPRO_E2E_ADMINISTRATOR_EMAIL',
        ),
        'foreign': String.fromEnvironment('BUILDPRO_E2E_FOREIGN_EMAIL'),
      };
      var phase = 'isolated fixture validation';
      final controllers = <AuthController>[];
      String? issued;
      final storage = FlutterSecureStorage(
        aOptions: AndroidOptions(
          resetOnError: false,
          storageNamespace:
              'buildpro_projects_${DateTime.now().microsecondsSinceEpoch}',
        ),
      );
      DeviceCredentialStore store() =>
          DeviceCredentialStore(storage: storage, apiBaseUrl: base);
      MobileAuthApi transport() => MobileAuthApi(
        baseUrl: base,
        client: IOClient(
          HttpClient(
            context: SecurityContext(withTrustedRoots: false)
              ..setTrustedCertificatesBytes(
                base64Decode(
                  const String.fromEnvironment('BUILDPRO_E2E_CA_BASE64'),
                ),
              ),
          ),
        ),
      );
      AuthController owner() {
        final value = AuthController(transport(), store());
        controllers.add(value);
        return value;
      }

      var auth = owner();
      Future<void> waitFor(bool Function() done) async {
        for (var i = 0; i < 600; i++) {
          await tester.pump(const Duration(milliseconds: 100));
          if (done()) return;
        }
        throw TestFailure(
          'Native Project phase deadline exceeded. Credential diagnostics suppressed.',
        );
      }

      Future<void> settle() async {
        await tester.pumpAndSettle(
          const Duration(milliseconds: 100),
          EnginePhase.sendSemanticsUpdate,
          const Duration(seconds: 30),
        );
      }

      Future<void> tap(String label) async {
        final target = find
            .ancestor(
              of: find.text(label),
              matching: find.byWidgetPredicate(
                (widget) => widget is ButtonStyleButton,
              ),
            )
            .last;
        await tester.ensureVisible(target);
        await tester.tap(target);
        await settle();
      }

      Future<void> login(String role) async {
        phase = '$role login';
        debugPrint('E2E Projects: $phase');
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Email address'),
          emails[role]!,
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Password'),
          password,
        );
        await tester.ensureVisible(find.text('Sign in'));
        await tester.tap(find.text('Sign in'));
        await waitFor(() => !auth.pending);
        await settle();
        expect(auth.status == AuthStatus.authenticated, isTrue);
      }

      Future<void> logout() async {
        await tester.tap(find.text('Sign out'));
        await waitFor(() => !auth.pending);
        await settle();
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        expect(auth.remoteLogoutUnconfirmed, isFalse);
        expect(await store().read() == null, isTrue);
      }

      Future<void> openAddress(String path) async {
        final navigator = Navigator.of(
          tester.element(find.text('Your account')),
        );
        unawaited(navigator.pushNamed(path));
        await settle();
      }

      try {
        final fixture = nativeFixtureDefines();
        expect(validNativeFixture(fixture), isTrue);
        expect(
          Uri.parse(base).scheme == 'https' &&
              Uri.parse(base).host == '10.0.2.2',
          isTrue,
        );
        expect(
          emails.values.every((value) => value.endsWith('@buildpro.test')),
          isTrue,
        );
        await tester.pumpWidget(BuildProApp(authController: auth));
        await waitFor(() => auth.status != AuthStatus.checking);
        await settle();
        await login('manager');
        if (fixture['kind'] == 'docker-step23') {
          phase = 'React-created Project read and authorized Flutter update through Docker';
          debugPrint('E2E Projects: $phase');
          expect(auth.current!.id == fixture['manager'], isTrue);
          expect(auth.current!.organizationId == fixture['buyer'], isTrue);
          final sharedApi = ProjectApi(auth.request);
          final shared = await sharedApi.detail(
            fixture['crossId']!,
            RequestCancellation(),
          );
          expect(shared.project.id == fixture['crossId'], isTrue);
          expect(shared.project.name == fixture['crossBefore'], isTrue);
          final updated = await sharedApi.rename(
            shared.project.id,
            fixture['crossAfter']!,
            shared.etag,
            RequestCancellation(),
          );
          expect(updated.project.id == shared.project.id, isTrue);
          expect(updated.project.name == fixture['crossAfter'], isTrue);
          expect(updated.etag != shared.etag, isTrue);
          debugPrint(
            'PASS: native read React-created Project and persisted authorized update through Docker.',
          );
        }
        await tap('Projects');
        phase = 'create ACTIVE Project';
        debugPrint('E2E Projects: $phase');
        await tap('New Project');
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Project name'),
          'Synthetic native Project',
        );
        await tap('Create Project');
        await waitFor(() => find.text('Active').evaluate().isNotEmpty);
        await settle();
        expect(find.text('Active'), findsOneWidget);
        final api = ProjectApi(auth.request);
        final projects = await api.list(
          const ProjectQuery(search: 'Synthetic native Project'),
          RequestCancellation(),
        );
        final id = projects.data.single.id;
        final address = '/projects/$id';
        final initial = await api.detail(id, RequestCancellation());
        expect(strongProjectTag(initial.etag), isTrue);
        phase = 'rename with real Project ETag';
        debugPrint('E2E Projects: $phase');
        await tap('Rename Project');
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Project name'),
          'Persisted native Project',
        );
        await tap('Save name');
        await waitFor(
          () => find.text('Project name saved.').evaluate().isNotEmpty,
        );
        await settle();
        expect(
          (await api.detail(id, RequestCancellation())).etag != initial.etag,
          isTrue,
        );
        phase = 'private completion dialog across Android lifecycle';
        debugPrint('E2E Projects: $phase');
        await tap('Complete Project');
        expect(find.byType(AlertDialog), findsOneWidget);
        tester.binding.handleAppLifecycleStateChanged(
          AppLifecycleState.inactive,
        );
        await tester.pump();
        expect(find.byType(AlertDialog, skipOffstage: false), findsNothing);
        expect(
          find.textContaining('Persisted native Project', skipOffstage: false),
          findsNothing,
        );
        tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
        // Live native bindings cannot pump a frame while paused.
        expect(find.byType(AlertDialog, skipOffstage: false), findsNothing);
        tester.binding.handleAppLifecycleStateChanged(
          AppLifecycleState.resumed,
        );
        await waitFor(() => auth.status != AuthStatus.checking);
        await settle();
        await openAddress(address);
        await waitFor(
          () => find.text('Complete Project').evaluate().isNotEmpty,
        );
        await settle();
        expect(find.byType(AlertDialog), findsNothing);
        expect(
          (await api.detail(id, RequestCancellation())).project.status,
          'ACTIVE',
        );
        phase = 'authorized eligible selector and E/P grants';
        debugPrint('E2E Projects: $phase');
        await tap('Add members');
        await waitFor(
          () =>
              find.text('Add Synthetic Project Engineer').evaluate().isNotEmpty,
        );
        await settle();
        for (final name in [
          'Synthetic Project Engineer',
          'Synthetic Project Procurement',
        ]) {
          await tap('Add $name');
          await waitFor(() => find.text('Remove $name').evaluate().isNotEmpty);
          await settle();
        }
        expect(find.text('Synthetic Foreign Manager'), findsNothing);
        expect(find.text('Synthetic Project Supplier'), findsNothing);
        phase = 'private member dialog across real logout';
        debugPrint('E2E Projects: $phase');
        await tap('Remove Synthetic Project Engineer');
        expect(find.byType(AlertDialog), findsOneWidget);
        unawaited(auth.logout());
        await waitFor(() => !auth.pending);
        await settle();
        expect(find.byType(AlertDialog, skipOffstage: false), findsNothing);
        expect(
          find.textContaining(
            'Synthetic Project Engineer',
            skipOffstage: false,
          ),
          findsNothing,
        );
        expect(
          find.textContaining('Persisted native Project', skipOffstage: false),
          findsNothing,
        );
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        expect(auth.remoteLogoutUnconfirmed, isFalse);
        expect(await store().read() == null, isTrue);
        for (final role in ['engineer', 'procurement']) {
          await login(role);
          phase = '$role read-only assigned visibility';
          await tap('Projects');
          await waitFor(() => find.text('Open Project').evaluate().isNotEmpty);
          await tap('Open Project');
          await waitFor(
            () => find
                .text('You have read-only access to this Project.')
                .evaluate()
                .isNotEmpty,
          );
          await settle();
          expect(find.text('Rename Project'), findsNothing);
          expect(find.text('Project members'), findsNothing);
          await logout();
        }
        for (final role in ['supplier', 'administrator', 'foreign']) {
          await login(role);
          phase = '$role resource denial';
          debugPrint('E2E Projects: $phase');
          if (role != 'foreign') expect(find.text('Projects'), findsNothing);
          await openAddress(address);
          if (role == 'foreign') {
            await waitFor(
              () => find
                  .textContaining('unavailable or outside your access')
                  .evaluate()
                  .isNotEmpty,
            );
          }
          expect(find.text('Persisted native Project'), findsNothing);
          var denied = false;
          try {
            await auth.request(address);
          } on ResourceFailure catch (error) {
            denied = [403, 404].contains(error.status);
          }
          expect(denied, isTrue);
          expect(auth.status == AuthStatus.authenticated, isTrue);
          await logout();
        }
        await login('manager');
        await openAddress(address);
        await waitFor(
          () => find
              .text('Remove Synthetic Project Engineer')
              .evaluate()
              .isNotEmpty,
        );
        await settle();
        phase = 'remove specific member grant';
        debugPrint('E2E Projects: $phase');
        final member =
            (await ProjectApi(auth.request).members(
              id,
              const ProjectQuery(),
              RequestCancellation(),
            )).data.firstWhere(
              (member) => member.fullName == 'Synthetic Project Engineer',
            );
        expect(strongProjectTag(member.etag, 'pm-v1'), isTrue);
        await tap('Remove Synthetic Project Engineer');
        await tap('Remove member');
        await waitFor(
          () =>
              find.text('Remove Synthetic Project Engineer').evaluate().isEmpty,
        );
        await settle();
        await logout();
        await login('engineer');
        phase = 'removed Engineer loses list and detail';
        await tap('Projects');
        await waitFor(
          () => find.textContaining('No Projects found').evaluate().isNotEmpty,
        );
        await settle();
        expect(find.text('Persisted native Project'), findsNothing);
        final denied = await _denied(
          ProjectApi(auth.request).detail(id, RequestCancellation()),
        );
        expect(denied, isTrue);
        await logout();
        await login('manager');
        await openAddress(address);
        await waitFor(
          () => find.text('Complete Project').evaluate().isNotEmpty,
        );
        await settle();
        phase = 'complete and maintain membership on COMPLETED';
        debugPrint('E2E Projects: $phase');
        await tap('Complete Project');
        await tap('Confirm completion');
        await waitFor(
          () => find
              .textContaining('business details are read-only')
              .evaluate()
              .isNotEmpty,
        );
        await settle();
        expect(find.text('Rename Project'), findsNothing);
        final completed = await ProjectApi(auth.request)
            .detail(id, RequestCancellation());
        expect(completed.project.status == 'COMPLETED', isTrue);
        var immutable = false;
        try {
          await auth.request(
            address,
            method: 'PATCH',
            body: {'name': 'Forbidden update'},
            ifMatch: completed.etag,
          );
        } on ResourceFailure catch (error) {
          immutable = error.status == 409;
        }
        expect(immutable, isTrue);
        await tap('Add members');
        await waitFor(
          () =>
              find.text('Add Synthetic Project Engineer').evaluate().isNotEmpty,
        );
        await settle();
        await tap('Add Synthetic Project Engineer');
        await waitFor(
          () => find
              .text('Remove Synthetic Project Engineer')
              .evaluate()
              .isNotEmpty,
        );
        await settle();
        await tap('Remove Synthetic Project Engineer');
        await tap('Remove member');
        await waitFor(
          () =>
              find.text('Remove Synthetic Project Engineer').evaluate().isEmpty,
        );
        await settle();
        phase = 'reopen from Android protected storage';
        debugPrint('E2E Projects: $phase');
        issued = await store().read();
        expect(issued != null, isTrue);
        await tester.pumpWidget(const SizedBox());
        auth.dispose();
        controllers.remove(auth);
        auth = owner();
        await tester.pumpWidget(
          BuildProApp(authController: auth, initialRoute: address),
        );
        await waitFor(() => auth.status != AuthStatus.checking);
        await waitFor(
          () => find.text('Persisted native Project').evaluate().isNotEmpty,
        );
        await settle();
        expect(
          find.textContaining('business details are read-only'),
          findsOneWidget,
        );
        phase = 'logout clears private navigation and revoked bearer fails';
        debugPrint('E2E Projects: $phase');
        await logout();
        debugPrint(
          'E2E Projects: logged out; checking exhausted private stack',
        );
        expect(find.text('Persisted native Project'), findsNothing);
        // Android Back at the login root dismisses the Activity. Ask the real
        // Navigator whether it can pop without terminating this native test.
        final loggedOutNavigator = Navigator.of(
          tester.element(find.text('Sign in to BuildPro')),
        );
        expect(loggedOutNavigator.canPop(), isFalse);
        expect(await loggedOutNavigator.maybePop(), isFalse);
        await settle();
        expect(find.text('Persisted native Project'), findsNothing);
        debugPrint(
          'E2E Projects: private stack cleared; rejecting revoked bearer',
        );
        final replay = transport();
        try {
          var rejected = false;
          try {
            await replay.me(issued!);
          } on AuthFailure catch (error) {
            rejected = error.status == 401;
          }
          expect(rejected, isTrue);
        } finally {
          replay.close();
        }
        debugPrint(
          'PASS: native Android Project workflows, real HTTPS/PostgreSQL, nine APIs, scoped roles, ETags, protected storage/reopen and revoked bearer.',
        );
      } catch (_) {
        throw TestFailure(
          'Native Project verification failed during $phase. Credential-bearing diagnostics suppressed.',
        );
      } finally {
        await tester.pumpWidget(const SizedBox());
        for (final value in controllers) {
          value.dispose();
        }
        if (issued != null) {
          final cleanup = transport();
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
    timeout: const Timeout(Duration(minutes: 8)),
  );
}

Future<bool> _denied(Future<Object?> action) async {
  try {
    await action;
    return false;
  } on ProjectFailure catch (error) {
    return error.denied;
  }
}
