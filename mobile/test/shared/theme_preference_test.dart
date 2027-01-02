import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/core/l10n/app_language.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_tokens.dart';
import 'package:buildpro_mobile/shared/theme/theme_preference.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/project_fakes.dart';

class _MemoryThemeStore implements ThemeStore {
  String? saved;
  @override
  Future<String?> read() async => saved;
  @override
  Future<void> write(String mode) async => saved = mode;
}

class _ArabicStore implements LanguageStore {
  @override
  Future<String?> read() async => 'ar';
  @override
  Future<void> write(String code) async {}
}

BuildContext _scaffold(WidgetTester tester) =>
    tester.element(find.byType(Scaffold).first);

Future<void> _choose(
  WidgetTester tester,
  String label, {
  String tooltip = 'Theme',
}) async {
  await tester.tap(find.byTooltip(tooltip));
  await tester.pumpAndSettle();
  await tester.tap(find.widgetWithText(CheckedPopupMenuItem<ThemeMode>, label));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets(
    'Light is the default and saved System follows platform changes in RTL',
    (tester) async {
      final store = _MemoryThemeStore();
      final auth = AuthController(FakeApi(), FakeStore());
      addTearDown(auth.dispose);
      tester.platformDispatcher.platformBrightnessTestValue = Brightness.dark;
      addTearDown(tester.platformDispatcher.clearPlatformBrightnessTestValue);

      Future<void> mount() async {
        await tester.pumpWidget(
          BuildProApp(
            authController: auth,
            languageStore: _ArabicStore(),
            themeStore: store,
          ),
        );
        await tester.pumpAndSettle();
      }

      await mount();
      expect(_scaffold(tester).bpColors, BpColors.light);
      await _choose(tester, 'داكن', tooltip: 'المظهر');
      expect(_scaffold(tester).bpColors, BpColors.dark);
      expect(store.saved, 'dark');
      await tester.pumpWidget(const SizedBox.shrink());
      await mount();
      expect(_scaffold(tester).bpColors, BpColors.dark);
      expect(Directionality.of(_scaffold(tester)), TextDirection.rtl);

      await _choose(tester, 'النظام', tooltip: 'المظهر');
      expect(store.saved, 'system');
      tester.platformDispatcher.platformBrightnessTestValue = Brightness.light;
      await tester.pumpAndSettle();
      expect(_scaffold(tester).bpColors, BpColors.light);
      tester.platformDispatcher.platformBrightnessTestValue = Brightness.dark;
      await tester.pumpAndSettle();
      expect(_scaffold(tester).bpColors, BpColors.dark);
    },
  );

  for (final role in [
    'MANAGER',
    'SITE_ENGINEER',
    'PROCUREMENT_OFFICER',
    'SUPPLIER',
    'SYSTEM_ADMINISTRATOR',
  ]) {
    testWidgets('$role can set the theme from the shared workspace', (
      tester,
    ) async {
      final api = ProjectFakeApi(roles: [role]);
      if (role == 'SYSTEM_ADMINISTRATOR') {
        final session = api.session;
        api.session = CurrentSession(
          id: session.id,
          fullName: session.fullName,
          organizationId: null,
          roles: session.roles,
          absoluteExpiresAt: session.absoluteExpiresAt,
          idleExpiresAt: session.idleExpiresAt,
        );
      }
      final auth = AuthController(api, FakeStore()..value = fixtureSecret);
      addTearDown(auth.dispose);
      await tester.pumpWidget(
        BuildProApp(authController: auth, themeStore: _MemoryThemeStore()),
      );
      await tester.pumpAndSettle();
      await _choose(tester, 'Dark');
      expect(_scaffold(tester).bpColors, BpColors.dark);
      expect(api.logins, 0);
    });
  }
}
