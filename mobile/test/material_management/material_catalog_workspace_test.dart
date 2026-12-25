import 'dart:async';

import 'package:buildpro_mobile/app/build_pro_app.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_management/application/material_catalog_controller.dart';
import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_api.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_etag.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_failure.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_models.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_patch.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_query.dart';
import 'package:buildpro_mobile/features/material_management/presentation/material_catalog_workspace.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../authentication/fakes.dart';
import '../project_management/fixtures.dart';
import '../project_management/project_fakes.dart';

const _categoryId = '019a2f32-abcd-7000-8000-abcdefabcdef';
const _secondCategoryId = '019a2f32-abcd-7000-8000-bbbbbbbbbbbb';
const _materialId = '019a2f32-abcd-7000-8000-fedcbafedcba';

void main() {
  late UiCatalogApi api;
  late MaterialCatalogController controller;

  setUp(() {
    api = UiCatalogApi();
    controller = MaterialCatalogController(
      api: api,
      session: _session({'PROCUREMENT_OFFICER'}),
    );
  });

  tearDown(() => controller.dispose());

  for (final fromMore in [false, true]) {
    testWidgets(
      'Catalog ${fromMore ? 'More' : 'primary tab'} guards drafts and pending saves',
      (tester) async {
        final api = _CatalogRouteApi();
        await _pumpCatalogRoute(tester, api);
        Finder nav(String label) => find.descendant(
          of: find.byType(NavigationBar),
          matching: find.text(label),
        );
        Future<void> leave() async {
          if (fromMore) {
            await tester.tap(nav('More'));
            await tester.pump();
            await tester.pump(const Duration(milliseconds: 400));
            await tester.tap(find.widgetWithText(ListTile, 'Account'));
          } else {
            await tester.tap(nav('Projects'));
          }
          await tester.pump();
          await tester.pump(const Duration(milliseconds: 400));
        }

        final name = find.byKey(const Key('catalog-editor-name'));
        final submit = find.byKey(const Key('catalog-editor-submit'));
        Future<void> openDraft(String value) async {
          await tester.tap(find.byKey(const Key('create-category')));
          await tester.pumpAndSettle();
          await tester.enterText(name, value);
          await tester.pumpAndSettle();
        }

        await tester.tap(find.text('Categories'));
        await tester.pumpAndSettle();
        await openDraft('Unsaved Category');
        await leave();
        expect(find.byType(AlertDialog), findsOneWidget);
        await tester.tap(find.widgetWithText(TextButton, 'Keep editing'));
        await tester.pumpAndSettle();
        expect(find.text('Unsaved Category'), findsOneWidget);

        final save = api.save = Completer<ResourceResponse>();
        await tester.ensureVisible(submit);
        await tester.tap(submit);
        await tester.pump();
        expect(api.categoryWrites, 1);
        await leave();
        expect(find.byType(AlertDialog), findsNothing);
        expect(find.text('Saving…'), findsOneWidget);
        save.complete(
          ResourceResponse({
            'materialCategoryId': _categoryId,
            'name': 'Unsaved Category',
          }, _versionedCategory().etag.value),
        );
        await tester.pumpAndSettle();

        await openDraft('Discard only after confirmation');
        await leave();
        expect(find.byType(AlertDialog), findsOneWidget);
        await tester.tap(find.byKey(const Key('catalog-editor-back-discard')));
        await tester.pumpAndSettle();
        expect(name, findsNothing);
        expect(api.categoryWrites, 1);
        expect(
          fromMore
              ? find.text('Your account')
              : find.widgetWithText(AppBar, 'Projects'),
          findsOneWidget,
        );
      },
    );
  }

  testWidgets(
    'renders read-only materials and categories without write actions',
    (tester) async {
      controller.updateSession(_session({'MANAGER'}));
      await _pumpWorkspace(tester, controller);

      expect(find.text('Steel'), findsOneWidget);
      expect(find.text('Metals • kg'), findsOneWidget);
      expect(find.textContaining('Create'), findsNothing);
      expect(find.textContaining('Edit'), findsNothing);

      await tester.tap(find.text('Categories'));
      await tester.pumpAndSettle();
      expect(find.text('Metals'), findsOneWidget);
      expect(find.byKey(const Key('categories-list')), findsOneWidget);
    },
  );

  testWidgets('invalid searches show errors and recover without API calls', (
    tester,
  ) async {
    await _pumpWorkspace(tester, controller);
    final beforeMaterials = api.materialQueries.length;
    await tester.enterText(
      find.byKey(const Key('material-search')),
      List.filled(201, 'm').join(),
    );
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    expect(api.materialQueries.length, beforeMaterials);
    expect(
      find.text('Must not exceed 200 Unicode scalar values.'),
      findsWidgets,
    );

    await tester.enterText(find.byKey(const Key('material-search')), 'steel');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.search, 'steel');

    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    final beforeCategories = api.categoryQueries.length;
    await tester.enterText(
      find.byKey(const Key('category-search')),
      List.filled(101, 'c').join(),
    );
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    expect(api.categoryQueries.length, beforeCategories);
    expect(
      find.text('Must not exceed 100 Unicode scalar values.'),
      findsWidgets,
    );

    await tester.enterText(find.byKey(const Key('category-search')), 'metals');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(api.categoryQueries.last.search, 'metals');
  });

  testWidgets(
    'picker and editor search validation avoids requests and recovers',
    (tester) async {
      await _pumpWorkspace(tester, controller);
      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pumpAndSettle();
      final beforePicker = api.categoryQueries.length;

      await tester.enterText(
        find.byKey(const Key('category-picker-search')),
        List.filled(101, 'c').join(),
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(api.categoryQueries.length, beforePicker);
      expect(
        find.text('Must not exceed 100 Unicode scalar values.'),
        findsWidgets,
      );

      await tester.enterText(
        find.byKey(const Key('category-picker-search')),
        'metals',
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.search, 'metals');

      await tester.tap(find.byTooltip('Close category picker'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('create-material')));
      await tester.pumpAndSettle();
      final beforeEditor = api.categoryQueries.length;

      await tester.enterText(
        find.byKey(const Key('catalog-editor-category-search')),
        List.filled(101, 'c').join(),
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(api.categoryQueries.length, beforeEditor);
      expect(
        find.text('Must not exceed 100 Unicode scalar values.'),
        findsWidgets,
      );

      await tester.enterText(
        find.byKey(const Key('catalog-editor-category-search')),
        'concrete',
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.search, 'concrete');
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets('search, clear, filter, sort and pagination use server queries', (
    tester,
  ) async {
    api.materialsHandler = (query, _) async =>
        _page([_material()], number: query.page, totalPages: 2, totalItems: 2);
    await _pumpWorkspace(tester, controller);

    final materialSearch = tester.widget<TextField>(
      find.byKey(const Key('material-search')),
    );
    expect(materialSearch.decoration?.hintText, 'Material name');

    await tester.enterText(find.byKey(const Key('material-search')), 'steel');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.search, 'steel');
    expect(api.materialQueries.last.page, 1);

    await tester.tap(find.byTooltip('Clear material search'));
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.search, isNull);

    await tester.tap(find.byKey(const Key('category-filter')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('category-option-$_categoryId')));
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.materialCategoryId, _categoryId);

    api.categoriesHandler = (_, _) async =>
        _page([_category(id: _secondCategoryId, name: 'Concrete')]);
    await controller.loadCategories(CategoryQuery(search: 'concrete'));
    await tester.pump();
    expect(tester.takeException(), isNull);
    expect(find.text('Metals'), findsOneWidget);

    await tester.tap(find.byTooltip('Sort descending'));
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.direction, CatalogSortDirection.desc);

    await tester.tap(find.byKey(const Key('materials-next')));
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.page, 2);
  });

  testWidgets(
    'category picker reaches later pages, selects, preserves and clears a filter',
    (tester) async {
      api.materialsHandler = (query, _) async => _page(
        [_material()],
        number: query.page,
        totalPages: 2,
        totalItems: 2,
      );
      api.categoriesHandler = (query, _) async {
        if (query.page == 1) {
          return _page(
            List.generate(
              25,
              (index) => _category(
                id: '019a2f32-abcd-7000-8000-${index.toString().padLeft(12, '0')}',
                name: 'Category $index',
              ),
            ),
            number: 1,
            totalPages: 2,
            totalItems: 26,
          );
        }
        return _page(
          [_category(id: _secondCategoryId, name: 'Later category')],
          number: 2,
          totalPages: 2,
          totalItems: 26,
        );
      };
      await _pumpWorkspace(tester, controller);

      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.page, 1);
      expect(
        find.byKey(
          const Key('category-option-019a2f32-abcd-7000-8000-000000000000'),
        ),
        findsOneWidget,
      );

      final nextPage = find.byKey(const Key('category-picker-next'));
      await tester.drag(
        find.byKey(const Key('category-picker-scroll-view')),
        const Offset(0, -120),
      );
      await tester.pumpAndSettle();
      await tester.tap(nextPage);
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.page, 2);
      await tester.tap(find.byKey(Key('category-option-$_secondCategoryId')));
      await tester.pumpAndSettle();

      expect(api.materialQueries.last.materialCategoryId, _secondCategoryId);
      expect(api.materialQueries.last.page, 1);
      expect(find.text('Later category'), findsOneWidget);

      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pump();
      expect(find.text('Later category'), findsOneWidget);
      await tester.tap(find.byTooltip('Close category picker'));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('materials-next')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('clear-category-filter')));
      await tester.pumpAndSettle();
      expect(api.materialQueries.last.materialCategoryId, isNull);
      expect(api.materialQueries.last.page, 1);
    },
  );

  testWidgets(
    'category picker search is server-driven and independent from Categories tab',
    (tester) async {
      await _pumpWorkspace(tester, controller);
      final browserValue = controller.categories.value;

      api.categoriesHandler = (query, _) async =>
          _page([_category(id: _secondCategoryId, name: 'Concrete')]);
      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const Key('category-picker-search')),
        'concrete',
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();

      expect(api.categoryQueries.last.search, 'concrete');
      expect(api.categoryQueries.last.page, 1);
      expect(identical(controller.categories.value, browserValue), isTrue);
      expect(find.text('Concrete'), findsOneWidget);
    },
  );

  testWidgets(
    'category picker distinguishes loading, empty, failure and retry',
    (tester) async {
      await _pumpWorkspace(tester, controller);
      final pending = Completer<CatalogPage<MaterialCategoryDto>>();
      api.categoriesHandler = (_, _) => pending.future;

      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pump();
      expect(find.byType(CircularProgressIndicator), findsOneWidget);
      pending.complete(_page(<MaterialCategoryDto>[]));
      await tester.pumpAndSettle();
      expect(find.text('No categories match this search.'), findsOneWidget);

      api.categoriesHandler = (_, _) async => throw _unavailable;
      await tester.enterText(
        find.byKey(const Key('category-picker-search')),
        'missing',
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(
        find.text('Category choices could not be loaded.'),
        findsOneWidget,
      );

      api.categoriesHandler = (_, _) async => _page([_category()]);
      await tester.tap(find.byKey(const Key('retry-category-picker')));
      await tester.pumpAndSettle();
      expect(find.byKey(Key('category-option-$_categoryId')), findsOneWidget);
    },
  );

  testWidgets(
    'stale category picker response is ignored and session loss clears choices',
    (tester) async {
      await _pumpWorkspace(tester, controller);
      final old = Completer<CatalogPage<MaterialCategoryDto>>();
      var calls = 0;
      api.categoriesHandler = (_, _) {
        calls++;
        return calls == 1
            ? old.future
            : Future.value(_page([_category(name: 'Fresh category')]));
      };
      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pump();
      final staleCancellation = api.categoryCancellations.last;
      await tester.enterText(
        find.byKey(const Key('category-picker-search')),
        'fresh',
      );
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(find.text('Fresh category'), findsOneWidget);

      old.complete(_page([_category(name: 'Old category')]));
      await tester.pumpAndSettle();
      expect(find.text('Old category'), findsNothing);
      expect(staleCancellation.isCancelled, isTrue);

      controller.updateSession(
        CatalogSessionSnapshot(
          phase: CatalogSessionPhase.anonymous,
          generation: 2,
        ),
      );
      await tester.pump();
      expect(find.byKey(const Key('category-picker')), findsNothing);
      expect(controller.categoryOptions.value, isNull);
    },
  );

  testWidgets(
    'identity replacement and role loss cancel pending category choices',
    (tester) async {
      await _pumpWorkspace(tester, controller);

      final identityPending = Completer<CatalogPage<MaterialCategoryDto>>();
      var identityCalls = 0;
      api.categoriesHandler = (_, _) {
        identityCalls++;
        return identityCalls == 1
            ? identityPending.future
            : Future.value(_page([_category(name: 'New identity category')]));
      };
      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pump();
      final identityCancellation = api.categoryCancellations.last;

      controller.updateSession(
        _session({'MANAGER'}, generation: 2, identity: 'replacement-user'),
      );
      await tester.pumpAndSettle();
      expect(identityCancellation.isCancelled, isTrue);
      expect(find.byKey(const Key('category-picker')), findsNothing);
      expect(controller.categoryOptions.value, isNull);

      identityPending.complete(
        _page([_category(name: 'Old identity category')]),
      );
      await tester.pumpAndSettle();
      expect(find.text('Old identity category'), findsNothing);

      final rolePending = Completer<CatalogPage<MaterialCategoryDto>>();
      api.categoriesHandler = (_, _) => rolePending.future;
      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pump();
      final roleCancellation = api.categoryCancellations.last;

      controller.updateSession(
        _session(
          {'SYSTEM_ADMINISTRATOR'},
          generation: 3,
          identity: 'replacement-user',
        ),
      );
      await tester.pump();
      expect(roleCancellation.isCancelled, isTrue);
      expect(find.byKey(const Key('category-picker')), findsNothing);
      expect(controller.categoryOptions.value, isNull);
      expect(find.text('Material Catalog unavailable'), findsOneWidget);

      rolePending.complete(_page([_category(name: 'Forbidden category')]));
      await tester.pumpAndSettle();
      expect(find.text('Forbidden category'), findsNothing);
    },
  );

  testWidgets('material detail supports retry and internal back navigation', (
    tester,
  ) async {
    var detailCalls = 0;
    api.materialHandler = (_, _) async {
      detailCalls++;
      if (detailCalls == 1) throw _unavailable;
      return _versionedMaterial();
    };
    await _pumpWorkspace(tester, controller);

    await tester.tap(find.byKey(const Key('material-$_materialId')));
    await tester.pumpAndSettle();
    expect(find.text('Could not load the Catalog'), findsOneWidget);
    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();
    expect(detailCalls, 2);
    expect(find.text('ASTM A36'), findsOneWidget);

    await tester.tap(find.byKey(const Key('catalog-detail-back')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('materials-list')), findsOneWidget);
    expect(controller.selectedMaterial.status, CatalogViewStatus.idle);
  });

  testWidgets('category detail can filter materials in that category', (
    tester,
  ) async {
    await _pumpWorkspace(tester, controller);
    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('category-$_categoryId')));
    await tester.pumpAndSettle();
    expect(find.text('Category details'), findsOneWidget);

    await tester.tap(find.byKey(const Key('category-materials-filter')));
    await tester.pumpAndSettle();
    expect(api.materialQueries.last.materialCategoryId, _categoryId);
    expect(find.byKey(const Key('materials-list')), findsOneWidget);
  });

  testWidgets(
    'category search, sort direction and pagination stay server-side',
    (tester) async {
      api.categoriesHandler = (query, _) async => _page(
        [_category()],
        number: query.page,
        totalPages: 2,
        totalItems: 2,
      );
      await _pumpWorkspace(tester, controller);
      await tester.tap(find.text('Categories'));
      await tester.pumpAndSettle();

      await tester.enterText(find.byKey(const Key('category-search')), 'metal');
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.search, 'metal');

      await tester.tap(find.byTooltip('Sort descending'));
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.direction, CatalogSortDirection.desc);

      await tester.tap(find.byKey(const Key('categories-next')));
      await tester.pumpAndSettle();
      expect(api.categoryQueries.last.page, 2);
    },
  );

  testWidgets('missing detail is sanitized and does not expose server data', (
    tester,
  ) async {
    api.materialHandler = (_, _) async => throw const MaterialCatalogFailure(
      kind: MaterialCatalogFailureKind.notFound,
      code: 'CATALOG_NOT_FOUND',
      status: 404,
    );
    await _pumpWorkspace(tester, controller);
    await tester.tap(find.byKey(const Key('material-$_materialId')));
    await tester.pumpAndSettle();

    expect(find.text('Resource not found'), findsOneWidget);
    expect(find.text('Try again'), findsNothing);
    expect(find.textContaining('CATALOG_NOT_FOUND'), findsNothing);
  });

  testWidgets('distinguishes empty and failure states and retries safely', (
    tester,
  ) async {
    api.materialsHandler = (_, _) async => _page(<MaterialDto>[]);
    await _pumpWorkspace(tester, controller);
    expect(find.text('No materials found'), findsOneWidget);

    api.materialsHandler = (_, _) async => throw _unavailable;
    await controller.loadMaterials(MaterialQuery(), refresh: true);
    await tester.pumpAndSettle();
    expect(find.text('Could not load the Catalog'), findsOneWidget);

    api.materialsHandler = (_, _) async => _page([_material()]);
    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();
    expect(find.text('Steel'), findsOneWidget);
  });

  testWidgets(
    'SEC-08 browse roles remain read-only and administrator is denied',
    (tester) async {
      for (final role in ['MANAGER', 'SITE_ENGINEER', 'SUPPLIER']) {
        controller.updateSession(_session({role}, generation: role.length));
        await _pumpWorkspace(tester, controller, autoLoad: false);
        expect(find.text('Material Catalog unavailable'), findsNothing);
        expect(find.textContaining('Create'), findsNothing);
        await tester.pumpWidget(const SizedBox.shrink());
      }

      controller.updateSession(
        _session({'SYSTEM_ADMINISTRATOR'}, generation: 30),
      );
      await _pumpWorkspace(tester, controller, autoLoad: false);
      expect(find.text('Material Catalog unavailable'), findsOneWidget);
      expect(find.byKey(const Key('materials-list')), findsNothing);
    },
  );

  testWidgets('logout, identity replacement and pause clear private content', (
    tester,
  ) async {
    await _pumpWorkspace(tester, controller);
    expect(find.text('Steel'), findsOneWidget);

    controller.updateSession(
      CatalogSessionSnapshot(
        phase: CatalogSessionPhase.anonymous,
        generation: 2,
      ),
    );
    await tester.pump();
    expect(find.text('Steel'), findsNothing);
    expect(find.text('Your session has ended'), findsOneWidget);

    controller.updateSession(
      _session({'MANAGER'}, generation: 3, identity: 'another-user'),
    );
    await tester.pumpAndSettle();
    expect(find.text('Steel'), findsOneWidget);

    controller.appPaused();
    await tester.pump();
    expect(find.text('Steel'), findsNothing);
  });

  testWidgets('stale response cannot replace a newer session result', (
    tester,
  ) async {
    final old = Completer<CatalogPage<MaterialDto>>();
    var calls = 0;
    api.materialsHandler = (_, cancellation) {
      calls++;
      if (calls == 1) return old.future;
      return Future.value(_page([_material(name: 'Fresh Steel')]));
    };
    await tester.pumpWidget(_host(controller));
    await tester.pump();

    controller.updateSession(
      _session({'MANAGER'}, generation: 2, identity: 'new-user'),
    );
    await tester.pumpAndSettle();
    expect(find.text('Fresh Steel'), findsOneWidget);

    old.complete(_page([_material(name: 'Old Steel')]));
    await tester.pumpAndSettle();
    expect(find.text('Old Steel'), findsNothing);
    expect(api.materialCancellations.first.isCancelled, isTrue);
  });

  testWidgets('Procurement Officer creates a category and material', (
    tester,
  ) async {
    await _pumpWorkspace(tester, controller);

    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('create-category')));
    await tester.pumpAndSettle();
    await tester.enterText(
      find.byKey(const Key('catalog-editor-name')),
      'Timber',
    );
    await tester.tap(find.byKey(const Key('catalog-editor-submit')));
    await tester.pumpAndSettle();
    expect(api.createdCategories.single.name, 'Timber');
    expect(find.byKey(const Key('catalog-editor-submit')), findsNothing);
    expect(find.text('Created category successfully.'), findsOneWidget);

    await tester.tap(find.text('Materials'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('create-material')));
    await tester.pumpAndSettle();
    await _chooseCategory(tester, 'Concrete');
    await tester.enterText(
      find.byKey(const Key('catalog-editor-name')),
      'Cement',
    );
    await tester.enterText(find.byKey(const Key('catalog-editor-unit')), 'bag');
    await tester.enterText(
      find.byKey(const Key('catalog-editor-specification')),
      'Portland',
    );
    await tester.tap(find.byKey(const Key('catalog-editor-submit')));
    await tester.pumpAndSettle();
    final created = api.createdMaterials.single;
    expect(created.materialCategoryId, _secondCategoryId);
    expect(created.name, 'Cement');
    expect(created.defaultUnit, 'bag');
    expect(created.specification, 'Portland');
  });

  testWidgets(
    'edits material with ETag ownership and explicit null specification',
    (tester) async {
      VersionedResource<MaterialDto>? suppliedCurrent;
      api.patchMaterialHandler = (_, current, patch, _) async {
        suppliedCurrent = current;
        return _versionedMaterial();
      };
      await _pumpWorkspace(tester, controller);
      await tester.tap(find.byKey(Key('material-$_materialId')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('edit-material')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const Key('catalog-editor-specification')),
        '',
      );
      await tester.tap(find.byKey(const Key('catalog-editor-submit')));
      await tester.pumpAndSettle();

      expect(suppliedCurrent?.etag.value, startsWith('"m-v1.'));
      expect(api.patchedMaterials.single.toJson(), {'specification': null});
    },
  );

  testWidgets('edits category and keeps duplicate conflict draft visible', (
    tester,
  ) async {
    await _pumpWorkspace(tester, controller);
    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(Key('category-$_categoryId')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('edit-category')));
    await tester.pumpAndSettle();
    await tester.enterText(
      find.byKey(const Key('catalog-editor-name')),
      'Structural metals',
    );
    api.patchCategoryHandler = (_, _, _, _) async =>
        throw const MaterialCatalogFailure(
          kind: MaterialCatalogFailureKind.conflict,
          code: 'MATERIAL_CATEGORY_NAME_CONFLICT',
          status: 409,
        );
    await tester.tap(find.byKey(const Key('catalog-editor-submit')));
    await tester.pumpAndSettle();
    expect(
      find.textContaining('conflicts with current Catalog data'),
      findsOneWidget,
    );
    expect(
      tester
          .widget<TextField>(find.byKey(const Key('catalog-editor-name')))
          .controller
          ?.text,
      'Structural metals',
    );
    expect(
      find.byKey(const Key('catalog-editor-refresh-current')),
      findsOneWidget,
    );
  });

  testWidgets(
    'client validation and 412 preserve fields without automatic retry',
    (tester) async {
      await _pumpWorkspace(tester, controller);
      await tester.tap(find.byKey(const Key('create-material')));
      await tester.pumpAndSettle();
      await _chooseCategory(tester, 'Metals');
      await tester.enterText(find.byKey(const Key('catalog-editor-name')), '');
      await tester.enterText(
        find.byKey(const Key('catalog-editor-unit')),
        'kg',
      );
      await tester.tap(find.byKey(const Key('catalog-editor-submit')));
      await tester.pump();
      expect(find.text('The supplied value is invalid.'), findsOneWidget);
      expect(api.createdMaterials, isEmpty);

      await tester.tap(find.byKey(const Key('catalog-editor-cancel')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('catalog-editor-confirm-discard')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(Key('material-$_materialId')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('edit-material')));
      await tester.pumpAndSettle();
      var attempts = 0;
      api.patchMaterialHandler = (_, _, _, _) async {
        attempts++;
        throw const MaterialCatalogFailure(
          kind: MaterialCatalogFailureKind.preconditionFailed,
          code: 'CATALOG_PRECONDITION_FAILED',
          status: 412,
        );
      };
      await tester.enterText(
        find.byKey(const Key('catalog-editor-name')),
        'Changed steel',
      );
      await tester.tap(find.byKey(const Key('catalog-editor-submit')));
      await tester.pumpAndSettle();
      expect(attempts, 1);
      expect(find.text('Changed steel'), findsOneWidget);
      await tester.tap(find.byKey(const Key('catalog-editor-refresh-current')));
      await tester.pumpAndSettle();
      expect(attempts, 1);
      expect(find.text('Changed steel'), findsOneWidget);
      expect(
        find.byKey(const Key('catalog-editor-refresh-current')),
        findsNothing,
      );
    },
  );

  testWidgets('role loss and identity replacement close private editor state', (
    tester,
  ) async {
    await _pumpWorkspace(tester, controller);
    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('create-category')));
    await tester.pumpAndSettle();
    await tester.enterText(
      find.byKey(const Key('catalog-editor-name')),
      'Private draft',
    );
    controller.updateSession(_session({'MANAGER'}, generation: 2));
    await tester.pumpAndSettle();
    expect(find.text('Private draft'), findsNothing);
    expect(find.byKey(const Key('create-category')), findsNothing);

    controller.updateSession(
      _session({'PROCUREMENT_OFFICER'}, generation: 3, identity: 'replacement'),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('create-category')));
    await tester.pumpAndSettle();
    expect(find.text('Private draft'), findsNothing);
  });

  testWidgets('unsaved Cancel requires explicit discard', (tester) async {
    await _pumpWorkspace(tester, controller);
    await tester.tap(find.text('Categories'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('create-category')));
    await tester.pumpAndSettle();
    await tester.enterText(
      find.byKey(const Key('catalog-editor-name')),
      'Unsaved category',
    );
    await tester.tap(find.byKey(const Key('catalog-editor-cancel')));
    await tester.pumpAndSettle();
    expect(find.text('Discard unsaved changes?'), findsOneWidget);
    await tester.tap(find.text('Keep editing'));
    await tester.pumpAndSettle();
    expect(find.text('Unsaved category'), findsOneWidget);
    await tester.tap(find.byKey(const Key('catalog-editor-cancel')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('catalog-editor-confirm-discard')));
    await tester.pumpAndSettle();
    expect(find.text('Unsaved category'), findsNothing);
  });

  testWidgets(
    'logout during submission cancels ownership and ignores late success',
    (tester) async {
      final held = Completer<VersionedResource<MaterialCategoryDto>>();
      api.createCategoryHandler = (_, _) => held.future;
      await _pumpWorkspace(tester, controller);
      await tester.tap(find.text('Categories'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('create-category')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const Key('catalog-editor-name')),
        'Late private category',
      );
      await tester.tap(find.byKey(const Key('catalog-editor-submit')));
      await tester.pump();
      expect(find.text('Saving…'), findsOneWidget);
      await tester.binding.handlePopRoute();
      await tester.pump();
      expect(find.text('Saving…'), findsOneWidget);
      expect(find.text('Discard unsaved changes?'), findsNothing);

      controller.updateSession(
        CatalogSessionSnapshot(
          phase: CatalogSessionPhase.anonymous,
          generation: 2,
        ),
      );
      await tester.pump();
      held.complete(_versionedCategory());
      await tester.pumpAndSettle();
      expect(find.text('Your session has ended'), findsOneWidget);
      expect(find.text('Late private category'), findsNothing);
      expect(controller.editor.isOpen, isFalse);
    },
  );

  testWidgets(
    'small viewport and large text remain scrollable without overflow',
    (tester) async {
      tester.view.physicalSize = const Size(320, 640);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      await tester.pumpWidget(
        MediaQuery(
          data: const MediaQueryData(textScaler: TextScaler.linear(1.6)),
          child: _host(controller),
        ),
      );
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.byKey(const Key('materials-list')), findsOneWidget);

      await tester.tap(find.byKey(const Key('category-filter')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.byKey(const Key('category-picker')), findsOneWidget);
      expect(find.byKey(const Key('category-picker-next')), findsOneWidget);
    },
  );

  testWidgets(
    'short Catalog route keeps controls scrollable with workspace navigation',
    (tester) async {
      tester.view.physicalSize = const Size(320, 352);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      await _pumpCatalogRoute(tester, _CatalogRouteApi());
      expect(tester.takeException(), isNull);
      expect(find.byType(NavigationBar), findsOneWidget);
      expect(find.byKey(const Key('materials-list')), findsOneWidget);

      await tester.ensureVisible(find.byKey(const Key('category-filter')));
      expect(tester.takeException(), isNull);
      await tester.tap(find.text('Categories'));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.byKey(const Key('categories-list')), findsOneWidget);
    },
  );
}

Future<void> _pumpCatalogRoute(
  WidgetTester tester,
  _CatalogRouteApi api,
) async {
  final auth = AuthController(api, FakeStore()..value = fixtureSecret);
  addTearDown(auth.dispose);
  await tester.pumpWidget(
    BuildProApp(authController: auth, initialRoute: '/material-catalog'),
  );
  await tester.pumpAndSettle();
}

class _CatalogRouteApi extends ProjectFakeApi {
  _CatalogRouteApi() : super(roles: ['PROCUREMENT_OFFICER']);

  int categoryWrites = 0;
  Completer<ResourceResponse>? save;

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    switch (Uri.parse(path).path) {
      case '/material-categories' when method == 'POST':
        categoryWrites++;
        return save!.future;
      case '/material-categories':
        return ResourceResponse(
          pageJson([
            {'materialCategoryId': _categoryId, 'name': 'Metals'},
          ]),
          null,
        );
      case '/materials':
        return ResourceResponse(
          pageJson([
            {
              'materialId': _materialId,
              'materialCategoryId': _categoryId,
              'materialCategoryName': 'Metals',
              'name': 'Steel',
              'defaultUnit': 'kg',
              'specification': null,
            },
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

Future<void> _pumpWorkspace(
  WidgetTester tester,
  MaterialCatalogController controller, {
  bool autoLoad = true,
}) async {
  await tester.pumpWidget(_host(controller, autoLoad: autoLoad));
  if (autoLoad) {
    await tester.pumpAndSettle();
  } else {
    await tester.pump();
  }
}

Future<void> _chooseCategory(WidgetTester tester, String name) async {
  await tester.tap(find.byKey(const Key('catalog-editor-category')));
  await tester.pumpAndSettle();
  await tester.tap(find.text(name).last);
  await tester.pumpAndSettle();
}

Widget _host(MaterialCatalogController controller, {bool autoLoad = true}) =>
    MaterialApp(
      home: Scaffold(
        body: MaterialCatalogWorkspace(
          controller: controller,
          autoLoad: autoLoad,
        ),
      ),
    );

CatalogSessionSnapshot _session(
  Set<String> roles, {
  int generation = 1,
  String identity = 'user',
}) => CatalogSessionSnapshot(
  phase: CatalogSessionPhase.authenticated,
  generation: generation,
  identityId: identity,
  roles: roles,
);

MaterialCategoryDto _category({
  String id = _categoryId,
  String name = 'Metals',
}) => MaterialCategoryDto(materialCategoryId: id, name: name);

MaterialDto _material({String name = 'Steel'}) => MaterialDto(
  materialId: _materialId,
  materialCategoryId: _categoryId,
  materialCategoryName: 'Metals',
  name: name,
  defaultUnit: 'kg',
  specification: 'ASTM A36',
);

CatalogPage<T> _page<T>(
  List<T> data, {
  int number = 1,
  int totalPages = 1,
  int? totalItems,
}) => CatalogPage(
  data: data,
  page: PageMetadata(
    number: number,
    size: 25,
    totalItems: totalItems ?? data.length,
    totalPages: data.isEmpty ? 0 : totalPages,
  ),
);

VersionedResource<MaterialCategoryDto> _versionedCategory() =>
    VersionedResource(
      value: _category(),
      etag: StrongCatalogEtag.parse(
        '"mc-v1.${List.filled(43, 'A').join()}"',
        CatalogResourceKind.category,
      ),
    );

VersionedResource<MaterialDto> _versionedMaterial() => VersionedResource(
  value: _material(),
  etag: StrongCatalogEtag.parse(
    '"m-v1.${List.filled(43, 'B').join()}"',
    CatalogResourceKind.material,
  ),
);

const _unavailable = MaterialCatalogFailure(
  kind: MaterialCatalogFailureKind.unavailable,
  code: 'CATALOG_UNAVAILABLE',
  status: 503,
);

final class UiCatalogApi implements MaterialCatalogApi {
  UiCatalogApi() {
    categoriesHandler = (_, _) async => _page([
      _category(),
      _category(id: _secondCategoryId, name: 'Concrete'),
    ]);
    materialsHandler = (_, _) async => _page([_material()]);
    categoryHandler = (_, _) async => _versionedCategory();
    materialHandler = (_, _) async => _versionedMaterial();
    createCategoryHandler = (_, _) async => _versionedCategory();
    createMaterialHandler = (_, _) async => _versionedMaterial();
    patchCategoryHandler = (_, _, _, _) async => _versionedCategory();
    patchMaterialHandler = (_, _, _, _) async => _versionedMaterial();
  }

  late Future<CatalogPage<MaterialCategoryDto>> Function(
    CategoryQuery,
    CatalogCancellation,
  )
  categoriesHandler;
  late Future<CatalogPage<MaterialDto>> Function(
    MaterialQuery,
    CatalogCancellation,
  )
  materialsHandler;
  late Future<VersionedResource<MaterialCategoryDto>> Function(
    String,
    CatalogCancellation,
  )
  categoryHandler;
  late Future<VersionedResource<MaterialDto>> Function(
    String,
    CatalogCancellation,
  )
  materialHandler;
  late Future<VersionedResource<MaterialCategoryDto>> Function(
    CreateCategoryInput,
    CatalogCancellation,
  )
  createCategoryHandler;
  late Future<VersionedResource<MaterialDto>> Function(
    CreateMaterialInput,
    CatalogCancellation,
  )
  createMaterialHandler;
  late Future<VersionedResource<MaterialCategoryDto>> Function(
    String,
    VersionedResource<MaterialCategoryDto>,
    CategoryPatch,
    CatalogCancellation,
  )
  patchCategoryHandler;
  late Future<VersionedResource<MaterialDto>> Function(
    String,
    VersionedResource<MaterialDto>,
    MaterialPatch,
    CatalogCancellation,
  )
  patchMaterialHandler;

  final categoryQueries = <CategoryQuery>[];
  final materialQueries = <MaterialQuery>[];
  final categoryCancellations = <CatalogCancellation>[];
  final materialCancellations = <CatalogCancellation>[];
  final createdCategories = <CreateCategoryInput>[];
  final createdMaterials = <CreateMaterialInput>[];
  final patchedCategories = <CategoryPatch>[];
  final patchedMaterials = <MaterialPatch>[];

  @override
  Future<CatalogPage<MaterialCategoryDto>> getCategories(
    CategoryQuery query,
    CatalogCancellation cancellation,
  ) {
    categoryQueries.add(query);
    categoryCancellations.add(cancellation);
    return categoriesHandler(query, cancellation);
  }

  @override
  Future<CatalogPage<MaterialDto>> getMaterials(
    MaterialQuery query,
    CatalogCancellation cancellation,
  ) {
    materialQueries.add(query);
    materialCancellations.add(cancellation);
    return materialsHandler(query, cancellation);
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> getCategory(
    String id,
    CatalogCancellation cancellation,
  ) => categoryHandler(id, cancellation);

  @override
  Future<VersionedResource<MaterialDto>> getMaterial(
    String id,
    CatalogCancellation cancellation,
  ) => materialHandler(id, cancellation);

  @override
  Future<VersionedResource<MaterialCategoryDto>> createCategory(
    CreateCategoryInput input,
    CatalogCancellation cancellation,
  ) {
    createdCategories.add(input);
    return createCategoryHandler(input, cancellation);
  }

  @override
  Future<VersionedResource<MaterialDto>> createMaterial(
    CreateMaterialInput input,
    CatalogCancellation cancellation,
  ) {
    createdMaterials.add(input);
    return createMaterialHandler(input, cancellation);
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> patchCategory(
    String id,
    VersionedResource<MaterialCategoryDto> current,
    CategoryPatch patch,
    CatalogCancellation cancellation,
  ) {
    patchedCategories.add(patch);
    return patchCategoryHandler(id, current, patch, cancellation);
  }

  @override
  Future<VersionedResource<MaterialDto>> patchMaterial(
    String id,
    VersionedResource<MaterialDto> current,
    MaterialPatch patch,
    CatalogCancellation cancellation,
  ) {
    patchedMaterials.add(patch);
    return patchMaterialHandler(id, current, patch, cancellation);
  }
}
