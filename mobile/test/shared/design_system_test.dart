import 'package:buildpro_mobile/app/workspace_destinations.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_theme.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_tokens.dart';
import 'package:buildpro_mobile/shared/widgets/bp_status.dart';
import 'package:buildpro_mobile/shared/widgets/bp_widgets.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

CurrentSession _session(
  List<String> roles, {
  String? org = '019a2f32-1234-7000-8000-000000000002',
}) => CurrentSession(
  id: '019a2f32-1234-7000-8000-000000000003',
  fullName: 'Synthetic Person',
  organizationId: org,
  roles: roles,
  absoluteExpiresAt: DateTime.utc(2030),
  idleExpiresAt: DateTime.utc(2030),
);

Set<String> _routes(CurrentSession session) {
  final destinations = workspaceDestinations(session);
  return {
    for (final destination in [...destinations.primary, ...destinations.more])
      destination.route,
  };
}

void main() {
  test('each business role gets practical primary tabs and never a destination it cannot open', () {
    final engineer = workspaceDestinations(_session(['SITE_ENGINEER']));
    expect(engineer.primary.map((d) => d.label), [
      'Dashboard',
      'Projects',
      'Deliveries',
      'Inbox',
    ]);
    final supplier = workspaceDestinations(_session(['SUPPLIER']));
    expect(supplier.primary.map((d) => d.label), [
      'Dashboard',
      'RFQs',
      'Orders',
      'Shipments',
    ]);
    expect(_routes(_session(['SUPPLIER'])), isNot(contains('/projects')));
    expect(
      _routes(_session(['SUPPLIER'])),
      isNot(contains('/purchase-orders')),
    );
    final officer = workspaceDestinations(_session(['PROCUREMENT_OFFICER']));
    expect(officer.primary.map((d) => d.label), [
      'Dashboard',
      'Projects',
      'Orders',
      'Catalog',
    ]);
    expect(_routes(_session(['PROCUREMENT_OFFICER'])), contains('/suppliers'));
    expect(_routes(_session(['MANAGER'])), isNot(contains('/suppliers')));
    expect(
      _routes(_session(['SITE_ENGINEER'])),
      isNot(contains('/purchase-orders')),
    );
    expect(primaryLabels(_session(['MANAGER'])), [
      'Dashboard',
      'Projects',
      'Orders',
      'Inbox',
    ]);
  });

  test('platform administrators get no business destinations on mobile', () {
    final routes = _routes(_session(['SYSTEM_ADMINISTRATOR'], org: null));
    expect(routes, {'/', '/notifications'});
  });

  test('status tones map persisted states consistently', () {
    expect(statusTone('APPROVED'), BpTone.success);
    expect(statusTone('PENDING_APPROVAL'), BpTone.warning);
    expect(statusTone('REJECTED'), BpTone.error);
    expect(statusTone('UNKNOWN_STATE'), BpTone.neutral);
  });

  Widget host(
    Widget child, {
    TextDirection direction = TextDirection.ltr,
    double scale = 1,
  }) => MaterialApp(
    theme: BuildProTheme.light(),
    home: Directionality(
      textDirection: direction,
      child: MediaQuery(
        data: MediaQueryData(
          size: const Size(320, 700),
          textScaler: TextScaler.linear(scale),
        ),
        child: Scaffold(
          body: SingleChildScrollView(
            padding: const EdgeInsets.all(12),
            child: child,
          ),
        ),
      ),
    ),
  );

  final kit = Column(
    children: [
      const BpHero(
        photo: 'assets/images/does-not-exist.webp',
        eyebrow: 'Field operations',
        title: 'Site Engineer dashboard with a long title',
      ),
      const BpMetricCard(
        label: 'Shipment lines awaiting receipt',
        value: '1,234',
        description: 'Delivered lines without a confirmed receipt.',
        tone: BpTone.warning,
      ),
      const BpTimeline(
        label: 'Task lifecycle',
        steps: ['Not started', 'In progress', 'Completed'],
        current: 1,
      ),
      BpQuickAction(
        icon: Icons.local_shipping_outlined,
        label: 'Deliveries awaiting receipt',
        onTap: () {},
      ),
      const BpStatusPill('Pending approval', tone: BpTone.warning),
      const BpStateCard.error(
        'The server could not be reached.',
        onRetry: null,
      ),
    ],
  );

  testWidgets(
    'kit renders right-to-left at large text on a narrow phone without overflow',
    (tester) async {
      await tester.pumpWidget(
        host(kit, direction: TextDirection.rtl, scale: 2),
      );
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      final eyebrow = tester.getTopRight(find.text('Field operations'));
      expect(
        eyebrow.dx,
        greaterThan(160),
        reason: 'RTL text starts at the inline-start (right) edge',
      );
      expect(
        find.bySemanticsLabel('Task lifecycle: In progress'),
        findsOneWidget,
      );
    },
  );

  testWidgets('a missing photograph falls back to the branded plate', (
    tester,
  ) async {
    await tester.pumpWidget(
      host(
        const SizedBox(
          width: 300,
          height: 160,
          child: BpPhoto('assets/images/does-not-exist.webp'),
        ),
      ),
    );
    await tester.pumpAndSettle();
    expect(find.byType(BpPlate), findsOneWidget);
    expect(find.text('Illustrative image'), findsNothing);
  });

  testWidgets('quick actions are real buttons with 48dp+ touch targets', (
    tester,
  ) async {
    var taps = 0;
    await tester.pumpWidget(
      host(
        BpQuickAction(
          icon: Icons.inventory_2_outlined,
          label: 'Material Catalog',
          onTap: () => taps++,
        ),
      ),
    );
    final button = find.ancestor(
      of: find.text('Material Catalog'),
      matching: find.byType(OutlinedButton),
    );
    expect(tester.getSize(button).height, greaterThanOrEqualTo(48));
    await tester.tap(button);
    expect(taps, 1);
  });
}

List<String> primaryLabels(CurrentSession session) =>
    workspaceDestinations(session).primary.map((d) => d.label).toList();
