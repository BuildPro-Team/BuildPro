import 'dart:async';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/core/l10n/app_language.dart';
import 'package:buildpro_mobile/core/l10n/strings_ar.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';

class _MemoryLanguageStore implements LanguageStore {
  _MemoryLanguageStore([this.value]);
  String? value;
  final writes = <String>[];
  @override
  Future<String?> read() async => value;
  @override
  Future<void> write(String code) async {
    writes.add(code);
    value = code;
  }
}

class _DelayedLanguageStore implements LanguageStore {
  final restored = Completer<String?>();
  final writes = <(String, Completer<void>)>[];
  String? saved;

  @override
  Future<String?> read() => restored.future;

  @override
  Future<void> write(String code) async {
    final accepted = Completer<void>();
    writes.add((code, accepted));
    await accepted.future;
    saved = code;
  }
}

Future<_MemoryLanguageStore> _start(
  WidgetTester tester, {
  String? language,
  String path = '/',
  List<String> roles = const ['SITE_ENGINEER'],
  bool signedIn = true,
}) async {
  final store = _MemoryLanguageStore(language);
  final auth = AuthController(
    ProjectFakeApi(roles: roles),
    signedIn ? (FakeStore()..value = fixtureSecret) : FakeStore(),
  );
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(authController: auth, initialRoute: path, languageStore: store),
  );
  await tester.pumpAndSettle();
  return store;
}

TextDirection _direction(WidgetTester tester) =>
    Directionality.of(tester.element(find.byType(Scaffold).first));

void main() {
  test('Arabic strings keep every placeholder of their English key', () {
    final placeholder = RegExp(r'\{(\w+)\}');
    for (final entry in arabicStrings.entries) {
      final english = placeholder
          .allMatches(entry.key)
          .map((m) => m[1])
          .toSet();
      final arabic = placeholder
          .allMatches(entry.value)
          .map((m) => m[1])
          .toSet();
      expect(arabic, english, reason: entry.key);
    }
  });

  testWidgets('delayed language restore cannot replace a newer selection', (
    tester,
  ) async {
    final store = _DelayedLanguageStore();
    final controller = LanguageController(store);
    addTearDown(controller.dispose);
    final read = controller.restore();
    controller.select(const Locale('ar'));
    await tester.pump();
    store.restored.complete('en');
    await read;
    expect(controller.locale, const Locale('ar'));
    expect(store.writes.single.$1, 'ar');
    store.writes.single.$2.complete();
    await tester.pump();
    expect(store.saved, 'ar');
  });

  testWidgets('rapid language changes persist in selection order', (
    tester,
  ) async {
    final store = _DelayedLanguageStore();
    final controller = LanguageController(store);
    addTearDown(controller.dispose);
    controller
      ..select(const Locale('ar'))
      ..select(const Locale('en'))
      ..select(const Locale('ar'));
    for (final (index, code) in ['ar', 'en', 'ar'].indexed) {
      await tester.pump();
      expect(store.writes, hasLength(index + 1));
      expect(store.writes[index].$1, code);
      store.writes[index].$2.complete();
      await tester.pump();
      expect(store.saved, code);
    }
    expect(controller.locale, const Locale('ar'));
  });

  testWidgets(
    'a saved Arabic preference starts the real app right-to-left in Arabic',
    (tester) async {
      await _start(tester, language: 'ar');
      expect(_direction(tester), TextDirection.rtl);
      expect(
        find.text('حسابك'),
        findsOneWidget,
        reason: 'Your account eyebrow',
      );
      expect(
        find.text('مرحبًا، Synthetic Buyer'),
        findsOneWidget,
        reason: 'user names stay untranslated',
      );
      expect(find.text('Your account'), findsNothing);
      expect(
        Localizations.localeOf(tester.element(find.byType(Scaffold).first)),
        const Locale('ar'),
      );
    },
  );

  testWidgets(
    'the language selector switches to English and persists the choice',
    (tester) async {
      final store = await _start(tester, language: 'ar');
      await tester.tap(find.byTooltip('English'));
      await tester.pumpAndSettle();
      expect(_direction(tester), TextDirection.ltr);
      expect(find.text('Your account'), findsOneWidget);
      expect(store.writes, ['en']);
      await tester.tap(find.byTooltip('العربية'));
      await tester.pumpAndSettle();
      expect(_direction(tester), TextDirection.rtl);
      expect(store.writes, ['en', 'ar']);
    },
  );

  testWidgets(
    'Arabic Projects and its role tabs fit a narrow phone at large text',
    (tester) async {
      tester.view.physicalSize = const Size(320, 760);
      tester.view.devicePixelRatio = 1;
      tester.platformDispatcher.textScaleFactorTestValue = 1.6;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      await _start(tester, language: 'ar', path: '/projects');
      expect(tester.takeException(), isNull);
      expect(_direction(tester), TextDirection.rtl);
      expect(
        find.text('المشاريع'),
        findsWidgets,
        reason: 'Projects title and tab',
      );
      final bar = tester.getRect(find.byType(NavigationBar));
      final first = tester.getCenter(
        find.descendant(
          of: find.byType(NavigationBar),
          matching: find.byIcon(Icons.space_dashboard_outlined),
        ),
      );
      expect(
        first.dx,
        greaterThan(bar.center.dx),
        reason: 'the first tab sits at the right edge in RTL',
      );
    },
  );

  for (final (role, tab, title) in [
    ('MANAGER', 'Projects', 'Projects'),
    ('SITE_ENGINEER', 'Projects', 'Projects'),
    ('PROCUREMENT_OFFICER', 'Projects', 'Projects'),
    ('SUPPLIER', 'RFQs', 'RFQ invitations'),
  ]) {
    testWidgets('$role opens a primary destination and More Account', (
      tester,
    ) async {
      await _start(tester, path: '/dashboard', roles: [role]);
      Finder nav(String label) => find.descendant(
        of: find.byType(NavigationBar),
        matching: find.text(label),
      );
      await tester.tap(nav(tab));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(AppBar, title), findsOneWidget);
      await tester.tap(nav('More'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(ListTile, 'Account'));
      await tester.pumpAndSettle();
      expect(find.text('Your account'), findsOneWidget);
      expect(find.byType(BottomSheet), findsNothing);
    });
  }

  for (final role in ['SITE_ENGINEER', 'SUPPLIER']) {
    testWidgets('$role warm Project link uses private route and Back', (
      tester,
    ) async {
      await _start(tester, path: '/dashboard', roles: [role]);
      expect(
        await tester.binding.handlePushRoute('/projects/$projectId'),
        isTrue,
      );
      await tester.pumpAndSettle();
      expect(
        find.widgetWithText(
          AppBar,
          role == 'SUPPLIER' ? 'Project access unavailable' : 'Project details',
        ),
        findsOneWidget,
      );
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.widgetWithText(AppBar, 'Dashboard'), findsOneWidget);
    });
  }

  testWidgets('sign-in is translated and right-to-left when Arabic is chosen', (
    tester,
  ) async {
    await _start(tester, language: 'ar', signedIn: false);
    expect(_direction(tester), TextDirection.rtl);
    expect(find.text('Sign in to BuildPro'), findsNothing);
    expect(find.byTooltip('English'), findsOneWidget);
  });
}
