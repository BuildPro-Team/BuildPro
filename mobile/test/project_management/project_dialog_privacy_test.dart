import 'dart:async';

import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fixtures.dart';
import 'project_fakes.dart';
import 'project_widgets_test.dart' show start, tap;

const actions = [
  (open: 'Complete Project', confirm: 'Confirm completion', method: 'POST'),
  (open: 'Remove Synthetic Buyer', confirm: 'Remove member', method: 'DELETE'),
];

void expectPrivateDialogCleared() {
  // Include offstage widgets: old private routes must be disposed, not hidden.
  expect(find.byType(AlertDialog, skipOffstage: false), findsNothing);
  expect(
    find.textContaining('Synthetic Project', skipOffstage: false),
    findsNothing,
  );
  expect(
    find.textContaining('Remove Synthetic Buyer', skipOffstage: false),
    findsNothing,
  );
}

void main() {
  for (final action in actions) {
    for (final boundary in [
      'logout',
      'current resource 401',
      'expired session',
      'inactive',
      'paused',
      'identity replacement',
      'Manager revocation',
      'route disposal',
    ]) {
      testWidgets(
        '${action.open} clears across $boundary without a stale write',
        (tester) async {
          final api = ProjectFakeApi();
          if (boundary == 'expired session') {
            final session = api.session;
            api.session = CurrentSession(
              id: session.id,
              fullName: session.fullName,
              organizationId: session.organizationId,
              roles: session.roles,
              absoluteExpiresAt: session.absoluteExpiresAt,
              idleExpiresAt: DateTime.now().toUtc().add(
                const Duration(seconds: 3),
              ),
            );
          }
          final auth = await start(tester, api, path: '/projects/$projectId');
          addTearDown(
            () => tester.binding.handleAppLifecycleStateChanged(
              AppLifecycleState.resumed,
            ),
          );
          await tap(tester, action.open);
          expect(find.byType(AlertDialog), findsOneWidget);
          final oldNavigator = Navigator.of(
            tester.element(find.byType(AlertDialog)),
          );
          final writes = api.calls.where((call) => call.method != 'GET').length;
          switch (boundary) {
            case 'logout':
              await auth.logout();
            case 'current resource 401':
              api.nextFailure = const ResourceFailure(status: 401);
              await expectLater(
                auth.request('/projects/$projectId'),
                throwsA(isA<ResourceFailure>()),
              );
            case 'expired session':
              api.meError = const AuthFailure('Session expired.', status: 401);
              await tester.pump(const Duration(seconds: 3));
            case 'inactive':
            case 'paused':
              tester.binding.handleAppLifecycleStateChanged(
                AppLifecycleState.inactive,
              );
              await tester.pump();
              expectPrivateDialogCleared();
              if (boundary == 'paused') {
                tester.binding.handleAppLifecycleStateChanged(
                  AppLifecycleState.paused,
                );
              }
            case 'identity replacement':
              api.session = projectSession(
                roles: ['SUPPLIER'],
                id: '019a2f32-1234-7000-8000-000000000099',
              );
              await auth.login('synthetic@example.test', 'synthetic-only');
            case 'Manager revocation':
              api.session = projectSession(roles: ['SUPPLIER']);
              await auth.restore();
            case 'route disposal':
              oldNavigator.pushNamedAndRemoveUntil('/', (_) => false);
              await tester.pumpAndSettle();
          }
          await tester.pump();
          expectPrivateDialogCleared();
          expect(
            api.calls.where((call) => call.method != 'GET').length,
            writes,
          );
          // Back on the surviving root cannot recover an old modal or execute it.
          await tester.binding.handlePopRoute();
          await tester.pump();
          expectPrivateDialogCleared();
          if (boundary == 'inactive' || boundary == 'paused') {
            api.session = projectSession(roles: ['SUPPLIER']);
            tester.binding.handleAppLifecycleStateChanged(
              AppLifecycleState.resumed,
            );
            await tester.pumpAndSettle();
            expect(api.reads, 2);
            expect(auth.status, AuthStatus.authenticated);
            expectPrivateDialogCleared();
          }
          expect(
            api.calls.where((call) => call.method != 'GET').length,
            writes,
          );
          expect(tester.takeException(), isNull);
        },
      );
    }

    testWidgets(
      '${action.open} Cancel, Android Back and focus are owned by the private Navigator',
      (tester) async {
        final api = ProjectFakeApi();
        await start(tester, api, path: '/projects/$projectId');
        await tap(tester, action.open);
        final cancel = find.widgetWithText(TextButton, 'Cancel');
        final cancelFocus = Focus.of(tester.element(find.text('Cancel')));
        expect(cancelFocus.hasFocus, isTrue);
        await tester.sendKeyEvent(LogicalKeyboardKey.tab);
        expect(
          Focus.of(tester.element(find.text(action.confirm))).hasFocus,
          isTrue,
        );
        await tester.sendKeyEvent(LogicalKeyboardKey.tab);
        expect(cancelFocus.hasFocus, isTrue);
        await tester.tap(cancel);
        await tester.pumpAndSettle();
        expect(find.byType(AlertDialog), findsNothing);
        expect(find.text('Synthetic Project'), findsOneWidget);
        await tap(tester, action.open);
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        expect(find.byType(AlertDialog), findsNothing);
        expect(find.text('Synthetic Project'), findsOneWidget);
        expect(api.calls.every((call) => call.method == 'GET'), isTrue);
      },
    );

    testWidgets(
      '${action.open} confirms once and disables duplicate submission while loading',
      (tester) async {
        final api = ProjectFakeApi();
        await start(tester, api, path: '/projects/$projectId');
        await tap(tester, action.open);
        final held = Completer<ResourceResponse>();
        api.held = () => held.future;
        await tester.tap(find.text(action.confirm));
        await tester.pumpAndSettle();
        expect(find.byType(AlertDialog), findsNothing);
        expect(
          api.calls.where((call) => call.method == action.method).length,
          1,
        );
        if (action.method == 'POST') {
          expect(
            tester
                .widget<FilledButton>(
                  find.widgetWithText(FilledButton, 'Complete Project'),
                )
                .onPressed,
            isNull,
          );
        } else {
          expect(
            tester
                .widget<OutlinedButton>(
                  find.widgetWithText(OutlinedButton, action.open),
                )
                .onPressed,
            isNull,
          );
        }
        held.completeError(const ResourceFailure(status: 503));
        await tester.pumpAndSettle();
        expect(
          api.calls.where((call) => call.method == action.method).length,
          1,
        );
        expect(tester.takeException(), isNull);
      },
    );

    testWidgets(
      '${action.open} delayed confirmation cannot write into a discarded identity',
      (tester) async {
        final api = ProjectFakeApi();
        final auth = await start(tester, api, path: '/projects/$projectId');
        await tap(tester, action.open);
        // Pop with true, but invalidate the identity before the awaiting handler resumes.
        Navigator.of(tester.element(find.byType(AlertDialog))).pop(true);
        final logout = auth.logout();
        await tester.pumpAndSettle();
        await logout;
        expectPrivateDialogCleared();
        expect(api.calls.every((call) => call.method == 'GET'), isTrue);
        expect(tester.takeException(), isNull);
      },
    );
  }
}
