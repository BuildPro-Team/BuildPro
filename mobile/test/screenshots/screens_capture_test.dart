// Opt-in host-rendered captures using synthetic fixtures. See mobile/README.md.
import 'dart:io';
import 'dart:ui' as ui;

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/core/l10n/app_language.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/core/l10n/strings_ar.dart';
import 'package:buildpro_mobile/core/network/health_service.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/dashboard/data/dashboard_api.dart';
import 'package:buildpro_mobile/features/status/presentation/status_screen.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_theme.dart';
import 'package:flutter/material.dart' show Checkbox, Icons, MaterialApp;
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../material_requests/material_request_fakes.dart';
import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';
import '../quotations/quotation_widgets_test.dart' as quotes;
import '../rfqs/rfq_widgets_test.dart' as rfqs;

final _outputPath = Platform.environment['BP_SCREENSHOT_DIR'];
late final Directory _output;
late final List<File> _roboto;
late final File _icons;
late final File _arabic;

File _existingFont(String path, String variable) {
  final font = File(path);
  if (!font.existsSync()) {
    throw StateError(
      '$variable is missing the font at ${font.path}. See mobile/README.md.',
    );
  }
  return font;
}

String _requireEnvironment(String variable) {
  final value = Platform.environment[variable];
  if (value == null || value.trim().isEmpty) {
    throw StateError(
      'Set $variable before capturing screens. See mobile/README.md.',
    );
  }
  return value;
}

void _prepareCapture() {
  final fonts = _requireEnvironment('BP_FONT_DIR');
  _roboto = [
    for (final weight in ['regular', 'medium', 'bold'])
      _existingFont('$fonts/roboto-$weight.ttf', 'BP_FONT_DIR'),
  ];
  _icons = _existingFont('$fonts/materialicons-regular.otf', 'BP_FONT_DIR');
  _arabic = _existingFont(
    _requireEnvironment('BP_ARABIC_FONT'),
    'BP_ARABIC_FONT',
  );
  _output = Directory(_requireEnvironment('BP_SCREENSHOT_DIR'))
    ..createSync(recursive: true);
  File('${_output.path}/latin-text-audit.txt').writeAsStringSync('');
}

class _ScreenFake extends ProjectFakeApi {
  _ScreenFake(List<String> roles) : super(roles: roles);
  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    if (path.startsWith('/dashboard?role=')) {
      final role = DashboardRole.values.singleWhere(
        (role) => role.code == path.split('=').last,
      );
      var seed = 2;
      return ResourceResponse({
        'role': role.code,
        'counts': {
          for (final key in role.metrics.keys) key: (seed = seed * 3 % 17),
        },
        'preview': [
          {
            'id': '019a2f32-1234-7000-8000-000000000101',
            'title': 'Synthetic preview record A',
          },
        ],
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

class _Language implements LanguageStore {
  _Language(this.code);
  final String code;
  @override
  Future<String?> read() async => code;
  @override
  Future<void> write(String code) async {}
}

const _catMaterial = '019a2f32-1234-7000-8000-000000000901';
const _catCategory = '019a2f32-1234-7000-8000-000000000902';
const _listingId = '019a2f32-1234-7000-8000-000000000903';
final _materialRow = {
  'materialId': _catMaterial,
  'materialCategoryId': _catCategory,
  'materialCategoryName': 'Synthetic metals',
  'name': 'Synthetic steel bar',
  'defaultUnit': 'kg',
  'specification': 'Grade 60, 12 mm',
};
final _categoryRow = {
  'materialCategoryId': _catCategory,
  'name': 'Synthetic metals',
};
Map<String, Object?> _rows(List<Map<String, Object?>> data) => {
  'data': data,
  'page': {'number': 1, 'size': 20, 'totalItems': data.length, 'totalPages': 1},
};

/// Synthetic catalog, task and Supplier Catalog responses for Phase 3 captures.
class _FormFake extends _ScreenFake {
  _FormFake(List<String> roles) : super(roles) {
    if (roles.contains('SUPPLIER')) {
      final base = fixtureSession();
      session = CurrentSession(
        id: base.id,
        fullName: base.fullName,
        organizationId: base.organizationId,
        roles: roles,
        absoluteExpiresAt: base.absoluteExpiresAt,
        idleExpiresAt: base.idleExpiresAt,
      );
    }
  }

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    final route = Uri.parse(path).path;
    if (route == '/projects/$projectId/tasks') {
      return ResourceResponse({..._rows([]), 'canCreate': true}, null);
    }
    if (route == '/materials') {
      return ResourceResponse(_rows([_materialRow]), null);
    }
    if (route == '/materials/$_catMaterial') {
      return ResourceResponse(_materialRow, '"m-v1.${'A' * 43}"');
    }
    if (route == '/material-categories') {
      return ResourceResponse(_rows([_categoryRow]), null);
    }
    if (route == '/material-categories/$_catCategory') {
      return ResourceResponse(_categoryRow, '"mc-v1.${'A' * 43}"');
    }
    if (route == '/suppliers/me') {
      return ResourceResponse({
        'supplierId': projectId,
        'companyName': 'Synthetic Supply Co.',
        'status': 'ACTIVE',
      }, '"sc-v1.${'A' * 43}"');
    }
    if (route == '/suppliers/me/materials') {
      return ResourceResponse(
        _rows([
          {
            ..._materialRow,
            'supplierMaterialId': _listingId,
            'supplierProductCode': 'SYN-001',
            'availabilityStatus': 'AVAILABLE',
            'productDescription': 'Synthetic listing description',
          },
        ]),
        null,
      );
    }
    if (route == '/suppliers') {
      return ResourceResponse(
        _rows([
          {'supplierId': projectId, 'companyName': 'Synthetic Supply Co.'},
        ]),
        null,
      );
    }
    if (route == '/suppliers/$projectId') {
      return const ResourceResponse({
        'supplierId': projectId,
        'companyName': 'Synthetic Supply Co.',
      }, null);
    }
    if (route == '/suppliers/$projectId/materials') {
      return ResourceResponse(
        _rows([
          {..._materialRow, 'availabilityStatus': 'AVAILABLE'},
        ]),
        null,
      );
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

class _Health implements HealthService {
  @override
  Future<ApiHealth> fetchHealth() async => const ApiHealth(
    status: 'healthy',
    service: 'BuildPro.Api',
    apiVersion: 'v1',
  );
  @override
  void close() {}
}

String _t(String language, String english) =>
    language == 'ar' ? (arabicStrings[english] ?? english) : english;

Future<void> _press(WidgetTester tester, Finder target) async {
  await tester.ensureVisible(target.first);
  await tester.pumpAndSettle();
  await tester.tap(target.first);
  await tester.pumpAndSettle();
}

Future<void> _family(String name, List<File> fonts) async {
  final loader = FontLoader(name);
  for (final font in fonts) {
    loader.addFont(Future.value(ByteData.sublistView(font.readAsBytesSync())));
  }
  await loader.load();
}

Future<void> _loadFonts(bool arabic) async {
  final text = arabic ? [_arabic] : _roboto;
  await _family('MaterialIcons', [_icons]);
  for (final family in ['Roboto', 'FlutterTest', 'Ahem']) {
    await _family(family, text);
  }
}

Future<void> _capture(
  WidgetTester tester,
  String name, {
  Type root = BuildProApp,
}) async {
  await tester.pumpAndSettle();
  final image = await captureImage(find.byType(root).evaluate().single);
  try {
    final bytes = await tester.runAsync(
      () => image.toByteData(format: ui.ImageByteFormat.png),
    );
    File('${_output.path}/$name.png').writeAsBytesSync(
      bytes!.buffer.asUint8List(bytes.offsetInBytes, bytes.lengthInBytes),
    );
  } finally {
    image.dispose();
  }
  if (name.endsWith('-ar')) _auditArabic(tester, name);
}

/// Records visible text that has no Arabic letters, for the localization review.
void _auditArabic(WidgetTester tester, String name) {
  final arabic = RegExp('[\u0600-\u06FF]');
  final latin = RegExp('[A-Za-z]{3,}');
  final seen = <String>{};
  for (final element in find.byType(RichText).evaluate()) {
    final text = (element.widget as RichText).text.toPlainText().trim();
    if (latin.hasMatch(text) && !arabic.hasMatch(text)) seen.add(text);
  }
  File('${_output.path}/latin-text-audit.txt').writeAsStringSync(
    seen.map((text) => '$name\t${text.replaceAll('\n', ' / ')}\n').join(),
    mode: FileMode.append,
  );
}

Future<void> _open(
  WidgetTester tester,
  ProjectFakeApi api, {
  required String language,
  String path = '/',
  bool signedIn = true,
  Size size = const Size(390, 844),
}) async {
  await tester.pumpWidget(const SizedBox());
  tester.view.physicalSize = size * 3;
  tester.view.devicePixelRatio = 3;
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);
  final auth = AuthController(
    api,
    signedIn ? (FakeStore()..value = fixtureSecret) : FakeStore(),
  );
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(
      authController: auth,
      initialRoute: path,
      languageStore: _Language(language),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  final skip = _outputPath == null;
  if (!skip) setUpAll(_prepareCapture);
  const roles = {
    'manager': 'MANAGER',
    'site-engineer': 'SITE_ENGINEER',
    'procurement': 'PROCUREMENT_OFFICER',
    'supplier': 'SUPPLIER',
  };

  for (final language in ['en', 'ar']) {
    group(language, () {
      setUp(() async {
        if (!skip) await _loadFonts(language == 'ar');
      });

      testWidgets('sign-in', skip: skip, (tester) async {
        await _open(
          tester,
          _ScreenFake(const ['MANAGER']),
          language: language,
          signedIn: false,
        );
        await _capture(tester, 'shared-sign-in-$language');
      });

      for (final entry in roles.entries) {
        testWidgets('${entry.key} entry screens', skip: skip, (tester) async {
          await _open(tester, _ScreenFake([entry.value]), language: language);
          await _capture(tester, '${entry.key}-account-$language');
          await _open(
            tester,
            _ScreenFake([entry.value]),
            language: language,
            path: '/dashboard',
          );
          await _capture(tester, '${entry.key}-dashboard-$language');
        });
      }

      testWidgets('project workflow screens', skip: skip, (tester) async {
        await _open(
          tester,
          _ScreenFake(const ['MANAGER']),
          language: language,
          path: '/projects',
        );
        await _capture(tester, 'manager-projects-$language');
        await _open(
          tester,
          _ScreenFake(const ['MANAGER']),
          language: language,
          path: '/projects/$projectId',
        );
        await _capture(tester, 'manager-project-detail-$language');
      });

      testWidgets('material request workflow screens', skip: skip, (
        tester,
      ) async {
        await _open(
          tester,
          MaterialRequestFakeApi(),
          language: language,
          path: '/projects/$projectId/material-requests',
        );
        await _capture(tester, 'site-engineer-material-requests-$language');
      });

      testWidgets('RFQ and quotation workflow screens', skip: skip, (
        tester,
      ) async {
        await _open(
          tester,
          rfqs.RfqFakeApi(supplier: false),
          language: language,
          path: '/rfqs/${rfqs.rfqId}',
        );
        await _capture(tester, 'procurement-rfq-detail-$language');
        await _open(
          tester,
          rfqs.RfqFakeApi(supplier: true),
          language: language,
          path: '/supplier/rfqs',
        );
        await _capture(tester, 'supplier-rfq-invitations-$language');
        await _open(
          tester,
          quotes.QuotationFakeApi(supplier: true),
          language: language,
          path: quotes.workspacePath,
        );
        await _capture(tester, 'supplier-quotation-$language');
      });

      testWidgets('phase 3 form and editor screens', skip: skip, (
        tester,
      ) async {
        String t(String english) => _t(language, english);
        await _open(
          tester,
          _FormFake(const ['MANAGER']),
          language: language,
          path: '/projects/new',
        );
        await _capture(tester, 'manager-project-create-$language');
        await _open(
          tester,
          _FormFake(const ['MANAGER']),
          language: language,
          path: '/projects/$projectId/tasks',
        );
        await _press(tester, find.text(t('New Task')));
        await _capture(tester, 'manager-task-editor-$language');
        await _open(
          tester,
          _FormFake(const ['PROCUREMENT_OFFICER']),
          language: language,
          path: '/material-catalog',
        );
        await _press(tester, find.text('Synthetic steel bar'));
        await _capture(tester, 'procurement-material-detail-$language');
        await _press(tester, find.text(t('Edit material')));
        await _capture(tester, 'procurement-material-editor-$language');
        await _open(
          tester,
          _FormFake(const ['PROCUREMENT_OFFICER']),
          language: language,
          path: '/material-catalog',
        );
        await _press(tester, find.text(t('Categories')));
        await _capture(tester, 'procurement-categories-$language');
        await _open(
          tester,
          _FormFake(const ['SUPPLIER']),
          language: language,
          path: '/supplier-catalog',
        );
        await _capture(tester, 'supplier-profile-$language');
        await _press(tester, find.text(t('Add listing')));
        await _capture(tester, 'supplier-listing-editor-$language');
        await _open(
          tester,
          _FormFake(const ['PROCUREMENT_OFFICER']),
          language: language,
          path: '/suppliers/$projectId',
        );
        await _press(tester, find.byIcon(Icons.tune));
        await _capture(tester, 'procurement-supplier-filters-$language');
        await _open(
          tester,
          rfqs.RfqFakeApi(supplier: false),
          language: language,
          path: '/rfqs/${rfqs.rfqId}',
        );
        await _press(tester, find.text(t('Edit draft')));
        await _capture(tester, 'procurement-rfq-builder-$language');
        await _open(
          tester,
          quotes.QuotationFakeApi(supplier: true),
          language: language,
          path: quotes.workspacePath,
        );
        await _press(tester, find.text(t('Create draft quotation')));
        await _press(tester, find.byType(Checkbox));
        await _capture(tester, 'supplier-quotation-form-$language');
        await tester.pumpWidget(const SizedBox());
        await tester.pumpWidget(
          MaterialApp(
            theme: BuildProTheme.light(),
            locale: Locale(language),
            supportedLocales: const [Locale('en'), Locale('ar')],
            localizationsDelegates: const [
              GlobalMaterialLocalizations.delegate,
              GlobalWidgetsLocalizations.delegate,
              GlobalCupertinoLocalizations.delegate,
            ],
            home: StatusScreen(healthService: _Health()),
          ),
        );
        await tester.pumpAndSettle();
        await _capture(tester, 'shared-status-$language', root: MaterialApp);
      });

      testWidgets('communication and catalog screens', skip: skip, (
        tester,
      ) async {
        await _open(
          tester,
          _ScreenFake(const ['SITE_ENGINEER']),
          language: language,
          path: '/notifications',
        );
        await _capture(tester, 'shared-notifications-$language');
        await _open(
          tester,
          _ScreenFake(const ['PROCUREMENT_OFFICER']),
          language: language,
          path: '/material-catalog',
        );
        await _capture(tester, 'procurement-catalog-$language');
      });
    });
  }

  testWidgets('tablet and large text', skip: skip, (tester) async {
    await _loadFonts(false);
    await _open(
      tester,
      _ScreenFake(const ['MANAGER']),
      language: 'en',
      path: '/dashboard',
      size: const Size(800, 1180),
    );
    await _capture(tester, 'manager-dashboard-tablet-en');
    tester.platformDispatcher.textScaleFactorTestValue = 1.6;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await _open(
      tester,
      _ScreenFake(const ['SITE_ENGINEER']),
      language: 'en',
      path: '/projects',
      size: const Size(360, 780),
    );
    await _capture(tester, 'site-engineer-projects-large-text-en');
  });
}
