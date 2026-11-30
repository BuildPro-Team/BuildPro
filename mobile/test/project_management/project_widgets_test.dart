import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';

import '../authentication/fakes.dart';
import 'fixtures.dart';
import 'project_fakes.dart';

Future<void> tap(WidgetTester tester, String text) async {
  final target = find
      .ancestor(
        of: find.text(text),
        matching: find.byWidgetPredicate(
          (widget) => widget is ButtonStyleButton,
        ),
      )
      .last;
  await tester.ensureVisible(target);
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<AuthController> start(
  WidgetTester tester,
  ProjectFakeApi api, {
  String path = '/projects',
  FakeStore? store,
}) async {
  final auth = AuthController(
    api,
    store ?? (FakeStore()..value = fixtureSecret),
  );
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(authController: auth, initialRoute: path),
  );
  await tester.pumpAndSettle();
  return auth;
}

void main() {
  for (final width in [320.0, 390.0]) {
    testWidgets(
      'complete Manager workflow at ${width.toInt()}px with native forms and confirmations',
      (tester) async {
        tester.view.physicalSize = Size(width, 850);
        tester.view.devicePixelRatio = 1;
        addTearDown(tester.view.resetPhysicalSize);
        addTearDown(tester.view.resetDevicePixelRatio);
        final api = ProjectFakeApi(empty: true);
        await start(tester, api);
        expect(find.textContaining('No Projects found'), findsOneWidget);
        await tap(tester, 'New Project');
        await tap(tester, 'Create Project');
        expect(
          find.text('Enter a Project name of 1–200 characters.'),
          findsOneWidget,
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Project name'),
          'Synthetic Mobile Project',
        );
        await tap(tester, 'Create Project');
        expect(find.text('Synthetic Mobile Project'), findsOneWidget);
        await tap(tester, 'Rename Project');
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Project name'),
          'Renamed Mobile Project',
        );
        await tap(tester, 'Save name');
        expect(find.text('Renamed Mobile Project'), findsOneWidget);
        await tap(tester, 'Add members');
        await tap(tester, 'Add Synthetic Engineer');
        expect(find.text('Remove Synthetic Engineer'), findsOneWidget);
        await tap(tester, 'Remove Synthetic Engineer');
        expect(find.text('Remove Project member?'), findsOneWidget);
        await tap(tester, 'Cancel');
        expect(
          api.members.any((row) => row['fullName'] == 'Synthetic Engineer'),
          isTrue,
        );
        await tap(tester, 'Remove Synthetic Engineer');
        await tap(tester, 'Remove member');
        expect(
          api.members.any((row) => row['fullName'] == 'Synthetic Engineer'),
          isFalse,
        );
        await tap(tester, 'Complete Project');
        await tap(tester, 'Confirm completion');
        expect(
          find.textContaining('business details are read-only'),
          findsOneWidget,
        );
        expect(find.text('Rename Project'), findsNothing);
        await tap(tester, 'Add Synthetic Engineer');
        expect(
          api.members.any((row) => row['fullName'] == 'Synthetic Engineer'),
          isTrue,
        );
        expect(tester.takeException(), isNull);
        await tap(tester, 'Sign out');
        expect(find.text('Sign in to BuildPro'), findsOneWidget);
        expect(find.text('Renamed Mobile Project'), findsNothing);
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        expect(find.text('Renamed Mobile Project'), findsNothing);
      },
    );
  }
  for (final role in ['SITE_ENGINEER', 'PROCUREMENT_OFFICER']) {
    testWidgets('$role gets read-only detail, no roster or mutations', (
      tester,
    ) async {
      final api = ProjectFakeApi(roles: [role]);
      await start(tester, api, path: '/projects/$projectId');
      expect(
        find.text('You have read-only access to this Project.'),
        findsOneWidget,
      );
      expect(find.text('Rename Project'), findsNothing);
      expect(find.text('Project members'), findsNothing);
      expect(api.calls.any((call) => call.path.contains('members')), isFalse);
    });
  }
  for (final role in ['SUPPLIER', 'SYSTEM_ADMINISTRATOR']) {
    testWidgets('$role deep link has no general directory or API dispatch', (
      tester,
    ) async {
      final api = ProjectFakeApi(roles: [role]);
      await start(tester, api, path: '/projects/$projectId');
      expect(find.text('Project access unavailable'), findsOneWidget);
      expect(api.calls, isEmpty);
    });
  }
  testWidgets(
    'stale rename preserves draft and requires refreshed deliberate intent',
    (tester) async {
      final api = ProjectFakeApi();
      await start(tester, api, path: '/projects/$projectId');
      await tap(tester, 'Rename Project');
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Project name'),
        'Retained draft',
      );
      api.projects.single['name'] = 'Concurrent name';
      api.projects.single['etag'] = api.revision('p-v1');
      api.nextFailure = const ResourceFailure(status: 412);
      api.failingMethod = 'PATCH';
      await tap(tester, 'Save name');
      expect(find.text('Concurrent name'), findsOneWidget);
      expect(
        find.widgetWithText(TextFormField, 'Retained draft'),
        findsOneWidget,
      );
      expect(api.calls.where((call) => call.method == 'PATCH').length, 1);
      await tap(tester, 'Save name');
      expect(find.text('Retained draft'), findsOneWidget);
      expect(
        api.calls.where((call) => call.method == 'PATCH').last.ifMatch,
        isNot(tag),
      );
    },
  );
  testWidgets('completion conflict explains how to fulfill open orders', (
    tester,
  ) async {
    final api = ProjectFakeApi();
    await start(tester, api, path: '/projects/$projectId');
    await tap(tester, 'Complete Project');
    api.nextFailure = const ResourceFailure(
      status: 409,
      code: 'PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS',
    );
    api.failingMethod = 'POST';
    await tap(tester, 'Confirm completion');
    expect(
      find.text(
        'Complete all outstanding purchase order deliveries before completing this project.',
      ),
      findsOneWidget,
    );
    expect(api.projects.single['status'], 'ACTIVE');
    expect(
      api.calls.where((call) => call.path.endsWith('/complete')),
      hasLength(1),
    );
    await tap(tester, 'Complete Project');
    await tap(tester, 'Confirm completion');
    expect(
      find.textContaining('business details are read-only'),
      findsOneWidget,
    );
  });
  testWidgets(
    'stale removed/re-added membership requires a new confirmation/token',
    (tester) async {
      final api = ProjectFakeApi();
      await start(tester, api, path: '/projects/$projectId');
      await tap(tester, 'Remove Synthetic Buyer');
      final fresh = api.revision('pm-v1');
      api.members.single['etag'] = fresh;
      api.nextFailure = const ResourceFailure(status: 412);
      api.failingMethod = 'DELETE';
      await tap(tester, 'Remove member');
      expect(find.text('Remove Project member?'), findsNothing);
      expect(api.members.length, 1);
      expect(api.calls.where((call) => call.method == 'DELETE').length, 1);
      await tap(tester, 'Remove Synthetic Buyer');
      await tap(tester, 'Remove member');
      expect(api.members, isEmpty);
      expect(
        api.calls.where((call) => call.method == 'DELETE').last.ifMatch,
        fresh,
      );
      expect(find.text('Complete Project'), findsOneWidget);
    },
  );
  for (final status in [403, 404, 503]) {
    testWidgets(
      'resource $status clears private detail without global logout',
      (tester) async {
        final api = ProjectFakeApi()
          ..nextFailure = ResourceFailure(status: status);
        final store = FakeStore()..value = fixtureSecret;
        final auth = await start(
          tester,
          api,
          path: '/projects/$projectId',
          store: store,
        );
        expect(find.text('Synthetic Project'), findsNothing);
        expect(find.text('Rename Project'), findsNothing);
        expect(find.text('Reload latest data'), findsOneWidget);
        expect(auth.status, AuthStatus.authenticated);
        expect(store.value != null, isTrue);
      },
    );
  }
  testWidgets(
    'multiple routes use one restoration, and logout/new identity resets the private stack',
    (tester) async {
      final api = ProjectFakeApi();
      final auth = await start(tester, api, path: '/');
      expect(api.reads, 1);
      await tap(tester, 'Projects');
      await tap(tester, 'Open Project');
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.text('New Project'), findsOneWidget);
      expect(api.reads, 1);
      await tap(tester, 'New Project');
      await tap(tester, 'Sign out');
      expect(find.text('Sign in to BuildPro'), findsOneWidget);
      api.session = projectSession(roles: ['SUPPLIER']);
      await auth.login('synthetic@example.test', 'synthetic-only');
      await tester.pumpAndSettle();
      expect(find.text('Your account'), findsOneWidget);
      expect(find.text('Synthetic Project'), findsNothing);
      expect(find.text('Projects'), findsNothing);
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.text('Synthetic Project'), findsNothing);
    },
  );
  testWidgets(
    'pause hides private routes; resume refreshes identity and removes Manager controls',
    (tester) async {
      final api = ProjectFakeApi();
      await start(tester, api, path: '/projects/$projectId');
      expect(find.text('Rename Project'), findsOneWidget);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
      await tester.pump();
      expect(find.text('Synthetic Project'), findsNothing);
      api.session = projectSession(roles: ['SITE_ENGINEER']);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();
      expect(
        find.text('You have read-only access to this Project.'),
        findsOneWidget,
      );
      expect(find.text('Rename Project'), findsNothing);
      expect(api.reads, 2);
    },
  );
  testWidgets(
    'held loading state and late 401 after logout cannot expose or invalidate another account',
    (tester) async {
      final api = ProjectFakeApi();
      final done = Completer<ResourceResponse>();
      api.held = () => done.future;
      final auth = AuthController(api, FakeStore()..value = fixtureSecret);
      addTearDown(auth.dispose);
      await tester.pumpWidget(
        BuildProApp(authController: auth, initialRoute: '/projects'),
      );
      await tester.pump();
      await tester.pump();
      expect(find.byType(CircularProgressIndicator), findsWidgets);
      await auth.logout();
      await tester.pumpAndSettle();
      api.session = projectSession(roles: ['SUPPLIER']);
      await auth.login('synthetic@example.test', 'synthetic-only');
      await tester.pumpAndSettle();
      done.completeError(const ResourceFailure(status: 401));
      await tester.pumpAndSettle();
      expect(find.text('Your account'), findsOneWidget);
      expect(auth.status, AuthStatus.authenticated);
      expect(find.text('Synthetic Project'), findsNothing);
    },
  );
  testWidgets(
    '320px large-text and keyboard layouts have no RenderFlex overflow',
    (tester) async {
      tester.view.physicalSize = const Size(320, 850);
      tester.view.devicePixelRatio = 1;
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      await start(tester, ProjectFakeApi(), path: '/projects/$projectId');
      expect(tester.takeException(), isNull);
      await tap(tester, 'Rename Project');
      await tester.showKeyboard(
        find.widgetWithText(TextFormField, 'Project name'),
      );
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'list search, status, sort and pagination are server driven without duplicate effects',
    (tester) async {
      final api = ProjectFakeApi(empty: true);
      for (var i = 0; i < 28; i++) {
        api.projects.add({
          ...projectJson(),
          'projectId':
              '019a2f32-1234-7000-8000-${(100 + i).toRadixString(16).padLeft(12, '0')}',
          'name': 'Project ${i.toString().padLeft(2, '0')}',
          'status': i.isEven ? 'ACTIVE' : 'COMPLETED',
          'etag': tag,
        });
      }
      await start(tester, api);
      await tap(tester, 'Next');
      expect(Uri.parse(api.calls.last.path).queryParameters['page'], '2');
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Search projects'),
        'Project 27',
      );
      await tap(tester, 'Search');
      expect(
        find.descendant(
          of: find.byType(Card),
          matching: find.text('Project 27'),
        ),
        findsOneWidget,
      );
      expect(find.text('Project 00'), findsNothing);
      expect(
        Uri.parse(api.calls.last.path).queryParameters['search'],
        'Project 27',
      );
      await tester.tap(find.text('All statuses').last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Completed').last);
      await tester.pumpAndSettle();
      expect(
        Uri.parse(api.calls.last.path).queryParameters['status'],
        'COMPLETED',
      );
      await tester.tap(find.text('A to Z').last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Z to A').last);
      await tester.pumpAndSettle();
      expect(
        Uri.parse(api.calls.last.path).queryParameters['direction'],
        'desc',
      );
      expect(api.calls.where((call) => call.method == 'GET').length, 5);
    },
  );
  testWidgets(
    'create 422 retains input and revocation removes private fields and controls',
    (tester) async {
      final api = ProjectFakeApi(empty: true);
      await start(tester, api);
      await tap(tester, 'New Project');
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Project name'),
        'Retained input',
      );
      api.nextFailure = const ResourceFailure(status: 422, fields: ['name']);
      api.failingMethod = 'POST';
      await tap(tester, 'Create Project');
      expect(
        find.widgetWithText(TextFormField, 'Retained input'),
        findsOneWidget,
      );
      expect(api.calls.where((call) => call.method == 'POST').length, 1);
      api.nextFailure = const ResourceFailure(status: 403);
      await tap(tester, 'Create Project');
      expect(find.byType(TextFormField), findsNothing);
      expect(find.textContaining('no longer have permission'), findsOneWidget);
    },
  );
  testWidgets(
    'anonymous Project deep link waits for login and then fetches scoped detail',
    (tester) async {
      final api = ProjectFakeApi();
      await start(
        tester,
        api,
        path: '/projects/$projectId',
        store: FakeStore(),
      );
      expect(find.text('Sign in to BuildPro'), findsOneWidget);
      expect(api.calls, isEmpty);
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Email address'),
        'synthetic@example.test',
      );
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Password'),
        'synthetic-only',
      );
      await tap(tester, 'Sign in');
      expect(find.text('Synthetic Project'), findsOneWidget);
      expect(api.reads, 0);
    },
  );
}
