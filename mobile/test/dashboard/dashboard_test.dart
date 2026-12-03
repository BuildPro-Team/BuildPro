import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/dashboard/data/dashboard_api.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../project_management/project_fakes.dart';
import '../project_management/project_widgets_test.dart' show start, tap;

const _id = '019a2f32-1234-7000-8000-000000000950';

class _DashboardFake extends ProjectFakeApi {
  _DashboardFake({super.roles = const ['SITE_ENGINEER', 'MANAGER']});
  bool denied = true;

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    cancellation.check();
    if (path.startsWith('/dashboard?role=')) {
      expect(method, 'GET');
      final wire = path.split('=').last;
      final role = DashboardRole.values.singleWhere(
        (role) => role.code == wire,
      );
      if (denied && role == DashboardRole.engineer) {
        throw const ResourceFailure(status: 403);
      }
      return ResourceResponse({
        'role': role.code,
        'counts': {
          for (final key in role.metrics.keys)
            key: key == 'pendingApprovals' ? 3 : 0,
        },
        'preview': [],
      }, null);
    }
    return super.resource(
      secret,
      path,
      method: method,
      body: body,
      ifMatch: ifMatch,
      cancellation: cancellation,
    );
  }
}

void main() {
  testWidgets(
    'opens the dashboard and replaces the prior role data on denial',
    (tester) async {
      final api = _DashboardFake();
      await start(tester, api, path: '/');
      await tap(tester, 'Dashboard');
      expect(find.text('Manager dashboard'), findsOneWidget);
      expect(find.text('Pending approvals'), findsOneWidget);
      expect(find.text('3'), findsOneWidget);

      await tester.tap(find.widgetWithText(ChoiceChip, 'Site Engineer'));
      await tester.pumpAndSettle();
      expect(find.text('Site Engineer dashboard'), findsOneWidget);
      expect(find.text('Pending approvals'), findsNothing);
      expect(
        find.text('This dashboard is unavailable to your account.'),
        findsOneWidget,
      );
      api.denied = false;
      await tap(tester, 'Try again');
      expect(find.text('No activity in this view yet.'), findsOneWidget);
    },
  );

  testWidgets('dashboard fits a narrow Android viewport with large text', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(320, 850);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    await start(
      tester,
      _DashboardFake(roles: const ['SUPPLIER']),
      path: '/dashboard',
    );
    expect(find.text('Supplier dashboard').hitTestable(), findsOneWidget);
    final shipments = find.widgetWithText(TextButton, 'Shipments');
    await tester.scrollUntilVisible(shipments, 180);
    expect(shipments.hitTestable(), findsOneWidget);
    await tester.scrollUntilVisible(find.text('Open RFQ invitations'), 180);
    final first = tester.getTopLeft(find.text('Issued RFQ invitations'));
    final second = tester.getTopLeft(find.text('Open RFQ invitations'));
    expect(second.dx, first.dx);
    expect(second.dy, greaterThan(first.dy));
    expect(tester.takeException(), isNull);
  });

  test(
    'builds a Supplier-only link and rejects malformed role counts',
    () async {
      final cancellation = RequestCancellation();
      var valid = true;
      final api = DashboardApi((
        path, {
        method = 'GET',
        body,
        ifMatch,
        cancellation,
      }) async {
        expect(path, '/dashboard?role=SUPPLIER');
        expect(method, 'GET');
        expect(cancellation, isNotNull);
        return ResourceResponse({
          'role': 'SUPPLIER',
          'counts': {
            for (final key in DashboardRole.supplier.metrics.keys)
              key: valid ? 0 : -1,
          },
          'preview': [
            {'id': _id, 'title': 'Roof package'},
          ],
        }, null);
      });
      final result = await api.read(DashboardRole.supplier, cancellation);
      expect(result.preview.single.path, '/supplier/rfqs/$_id');
      valid = false;
      await expectLater(
        api.read(DashboardRole.supplier, cancellation),
        throwsA(isA<DashboardFailure>()),
      );
    },
  );
}
