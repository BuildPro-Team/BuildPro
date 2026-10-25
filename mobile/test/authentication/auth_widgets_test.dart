import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fakes.dart';

void main() {
  testWidgets(
    'compact login validates, submits, displays roles, and protects back navigation after logout',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final api = FakeApi();
      final store = FakeStore();
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await tester.pumpWidget(BuildProApp(authController: auth));
      await tester.pumpAndSettle();
      expect(find.text('Sign in to BuildPro'), findsOneWidget);
      expect(find.text('Welcome, Fixture User'), findsNothing);
      await tester.ensureVisible(find.text('Sign in'));
      await tester.tap(find.text('Sign in'));
      await tester.pumpAndSettle();
      expect(api.logins, 0);
      expect(
        find.text('Enter a valid email address (up to 254 characters).'),
        findsOneWidget,
      );
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Email address'),
        'fixture@example.test',
      );
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Password'),
        'fixture-only',
      );
      await tester.ensureVisible(find.text('Sign in'));
      await tester.tap(find.text('Sign in'));
      await tester.pumpAndSettle();
      expect(find.text('Welcome, Fixture User'), findsOneWidget);
      expect(find.text('Manager'), findsOneWidget);
      expect(find.text('Site Engineer'), findsOneWidget);
      await tester.tap(find.text('Sign out'));
      await tester.pumpAndSettle();
      expect(find.text('Sign in to BuildPro'), findsOneWidget);
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.text('Welcome, Fixture User'), findsNothing);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'restore outage hides account but retains credential and offers retry',
    (tester) async {
      final api = FakeApi()
        ..meError = const AuthFailure('Temporarily unavailable.', status: 503);
      final store = FakeStore()..value = fixtureSecret;
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await tester.pumpWidget(BuildProApp(authController: auth));
      await tester.pumpAndSettle();
      expect(find.text('We couldn’t confirm your session'), findsOneWidget);
      expect(store.value != null, isTrue);
      api.meError = null;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Welcome, Fixture User'), findsOneWidget);
    },
  );
  testWidgets(
    'offline logout surfaces uncertainty without restoring private content',
    (tester) async {
      final api = FakeApi()..logoutFails = true;
      final store = FakeStore()..value = fixtureSecret;
      final auth = AuthController(api, store);
      addTearDown(auth.dispose);
      await tester.pumpWidget(BuildProApp(authController: auth));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Sign out'));
      await tester.pumpAndSettle();
      expect(
        find.textContaining('Server sign-out is unconfirmed'),
        findsOneWidget,
      );
      expect(store.value, isNull);
      expect(find.text('Welcome, Fixture User'), findsNothing);
    },
  );
  testWidgets(
    'large text on a compact screen keeps long names and roles readable without overflow',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final base = fixtureSession();
      final api = FakeApi()
        ..session = CurrentSession(
          id: base.id,
          fullName: 'Long account name ' * 12,
          organizationId: null,
          roles: const ['SYSTEM_ADMINISTRATOR'],
          absoluteExpiresAt: base.absoluteExpiresAt,
          idleExpiresAt: base.idleExpiresAt,
        );
      final auth = AuthController(api, FakeStore()..value = fixtureSecret);
      addTearDown(auth.dispose);
      await tester.pumpWidget(
        MediaQuery(
          data: const MediaQueryData(textScaler: TextScaler.linear(2)),
          child: BuildProApp(authController: auth),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Platform account'), findsOneWidget);
      expect(
        MediaQuery.textScalerOf(tester.element(find.text('Platform account')))
            .scale(10),
        20,
      );
      expect(tester.takeException(), isNull);
    },
  );
}
