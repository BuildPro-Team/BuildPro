import 'dart:async';

import 'package:buildpro_mobile/features/material_management/application/material_catalog_controller.dart';
import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_api.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_etag.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_failure.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_models.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_patch.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_query.dart';
import 'package:flutter_test/flutter_test.dart';

const categoryId = '019a2f32-abcd-7000-8000-abcdefabcdef';
const materialId = '019a2f32-abcd-7000-8000-fedcbafedcba';

void main() {
  late ControlledCatalogApi api;
  late MaterialCatalogController controller;

  setUp(() {
    api = ControlledCatalogApi();
    controller = MaterialCatalogController(
      api: api,
      session: procurementSession(),
    );
  });
  tearDown(() => controller.dispose());

  test('initial state and SEC-08 capabilities are deterministic', () {
    expect(controller.categories.status, CatalogViewStatus.idle);
    expect(controller.canBrowse, isTrue);
    expect(controller.canManage, isTrue);
    for (final role in ['MANAGER', 'SITE_ENGINEER', 'SUPPLIER']) {
      controller.updateSession(authenticated(2, 'user', {role}));
      expect(controller.canBrowse, isTrue);
      expect(controller.canManage, isFalse);
    }
    controller.updateSession(
      authenticated(3, 'user', {'SYSTEM_ADMINISTRATOR'}),
    );
    expect(controller.canBrowse, isFalse);
    expect(controller.categories.status, CatalogViewStatus.permissionDenied);
    controller.updateSession(
      authenticated(4, 'user', {'SYSTEM_ADMINISTRATOR', 'PROCUREMENT_OFFICER'}),
    );
    expect(controller.canBrowse, isTrue);
    expect(controller.canManage, isTrue);
  });

  test('invalid searches never use the network and recover after correction', () async {
    await controller.loadMaterials(
      MaterialQuery(search: List.filled(201, 'x').join()),
    );
    expect(controller.materials.status, CatalogViewStatus.error);
    expect(controller.materials.failure?.fieldErrors['search'], isNotEmpty);
    expect(api.materialQueries, isEmpty);

    await controller.loadCategories(
      CategoryQuery(search: List.filled(101, 'x').join()),
    );
    expect(controller.categories.status, CatalogViewStatus.error);
    expect(controller.categories.failure?.fieldErrors['search'], isNotEmpty);
    expect(api.categoryQueries, isEmpty);

    await controller.loadCategoryOptions(CategoryQuery(search: '\u0000'));
    expect(controller.categoryOptions.status, CatalogViewStatus.error);
    expect(controller.categoryOptions.failure?.fieldErrors['search'], isNotEmpty);
    expect(api.categoryQueries, isEmpty);

    final m = api.queueMaterials();
    final materialLoad = controller.loadMaterials(
      MaterialQuery(search: List.filled(200, '😀').join()),
    );
    m.complete(page([material()]));
    await materialLoad;
    expect(controller.materials.status, CatalogViewStatus.ready);
    expect(api.materialQueries.single.search?.runes.length, 200);

    final c = api.queueCategories();
    final categoryLoad = controller.loadCategories(
      CategoryQuery(search: List.filled(100, 'c').join()),
    );
    c.complete(page([category()]));
    await categoryLoad;
    expect(controller.categories.status, CatalogViewStatus.ready);

    final o = api.queueCategories();
    final optionsLoad = controller.loadCategoryOptions(
      CategoryQuery(search: 'valid'),
    );
    o.complete(page([category()]));
    await optionsLoad;
    expect(controller.categoryOptions.status, CatalogViewStatus.ready);
  });

  test('invalid search cancels stale in-flight response', () async {
    final response = api.queueMaterials();
    final pending = controller.loadMaterials(MaterialQuery(search: 'old'));
    await controller.loadMaterials(
      MaterialQuery(search: List.filled(201, 'x').join()),
    );
    expect(api.materialCancellations.single.isCancelled, isTrue);
    expect(controller.materials.status, CatalogViewStatus.error);
    response.complete(page([material(name: 'Stale')]));
    await pending;
    expect(controller.materials.status, CatalogViewStatus.error);
    expect(controller.materials.value, isNull);
  });

  test(
    'category loading, empty result, failure and retry have explicit states',
    () async {
      final first = api.queueCategories();
      final pending = controller.loadCategories(CategoryQuery());
      expect(controller.categories.status, CatalogViewStatus.loading);
      first.complete(page(<MaterialCategoryDto>[]));
      await pending;
      expect(controller.categories.status, CatalogViewStatus.empty);

      final failed = api.queueCategories();
      final refresh = controller.retryCategories();
      expect(controller.categories.status, CatalogViewStatus.refreshing);
      failed.completeError(unavailable);
      await refresh;
      expect(controller.categories.status, CatalogViewStatus.error);

      final retried = api.queueCategories();
      final retry = controller.retryCategories();
      retried.complete(page([category()]));
      await retry;
      expect(controller.categories.status, CatalogViewStatus.ready);
      expect(controller.categories.value!.data.single.name, 'Concrete');
    },
  );

  test(
    'material search, filter and page replacement use latest request wins',
    () async {
      final first = api.queueMaterials();
      final a = controller.loadMaterials(MaterialQuery(search: 'A', page: 1));
      final second = api.queueMaterials();
      final b = controller.loadMaterials(
        MaterialQuery(search: 'B', materialCategoryId: categoryId, page: 2),
      );
      expect(api.materialQueries.last.search, 'B');
      expect(api.materialQueries.last.page, 2);
      first.complete(page([material(name: 'Old')]));
      await a;
      expect(controller.materials.status, CatalogViewStatus.loading);
      second.complete(page([material(name: 'Latest')]));
      await b;
      expect(controller.materials.value!.data.single.name, 'Latest');
      expect(api.materialCancellations.first.isCancelled, isTrue);
    },
  );

  test(
    'category and material detail requests have independent ownership',
    () async {
      final categoryResult = api.queueCategory();
      final materialResult = api.queueMaterial();
      final a = controller.loadCategory(categoryId);
      final b = controller.loadMaterial(materialId);
      categoryResult.complete(versionedCategory());
      materialResult.complete(versionedMaterial());
      await Future.wait([a, b]);
      expect(controller.selectedCategory.status, CatalogViewStatus.ready);
      expect(controller.selectedMaterial.status, CatalogViewStatus.ready);
    },
  );

  test(
    'logout invalidates GET and late response cannot restore private state',
    () async {
      final result = api.queueMaterials();
      final pending = controller.loadMaterials(MaterialQuery());
      controller.updateSession(
        CatalogSessionSnapshot(
          phase: CatalogSessionPhase.anonymous,
          generation: 2,
        ),
      );
      result.complete(page([material()]));
      await pending;
      expect(api.materialCancellations.single.isCancelled, isTrue);
      expect(controller.materials.value, isNull);
      expect(controller.materials.status, CatalogViewStatus.sessionExpired);
    },
  );

  test(
    'identity replacement suppresses old response and removes old data',
    () async {
      final result = api.queueCategories();
      final pending = controller.loadCategories(CategoryQuery());
      controller.updateSession(authenticated(2, 'other-user', {'MANAGER'}));
      result.complete(page([category()]));
      await pending;
      expect(controller.categories.value, isNull);
      expect(controller.canBrowse, isTrue);
    },
  );

  test(
    'role revocation closes editor and browse loss clears resources',
    () async {
      controller.openCreateCategory(const CategoryDraft('Draft'));
      expect(controller.editor.isOpen, isTrue);
      controller.updateSession(authenticated(2, 'user', {'MANAGER'}));
      expect(controller.editor.isOpen, isFalse);
      final loaded = api.queueCategories();
      final pending = controller.loadCategories(CategoryQuery());
      loaded.complete(page([category()]));
      await pending;
      controller.updateSession(
        authenticated(3, 'user', {'SYSTEM_ADMINISTRATOR'}),
      );
      expect(controller.categories.value, isNull);
      expect(controller.categories.status, CatalogViewStatus.permissionDenied);
    },
  );

  test(
    'pause and resume verification cancel work and hide catalog state',
    () async {
      final result = api.queueCategories();
      final pending = controller.loadCategories(CategoryQuery());
      controller.appPaused();
      expect(api.categoryCancellations.single.isCancelled, isTrue);
      controller.resumePendingVerification(2);
      result.complete(page([category()]));
      await pending;
      expect(controller.categories.status, CatalogViewStatus.permissionDenied);
      expect(controller.categories.value, isNull);
    },
  );

  test(
    '401 expires feature state but a newer session can load normally',
    () async {
      final expired = api.queueCategories();
      final first = controller.loadCategories(CategoryQuery());
      expired.completeError(unauthorized);
      await first;
      expect(controller.categories.status, CatalogViewStatus.sessionExpired);
      controller.updateSession(authenticated(2, 'user', {'MANAGER'}));
      final fresh = api.queueCategories();
      final second = controller.loadCategories(CategoryQuery());
      fresh.complete(page([category()]));
      await second;
      expect(controller.categories.status, CatalogViewStatus.ready);
    },
  );

  test(
    'client validation prevents a write and preserves sanitized field errors',
    () async {
      controller.openCreateMaterial(
        const MaterialDraft(
          materialCategoryId: categoryId,
          name: '',
          defaultUnit: 'kg',
          specification: null,
        ),
      );
      final result = await controller.createMaterial(
        controller.editor.draft! as MaterialDraft,
      );
      expect(result, isNull);
      expect(api.createMaterialCalls, 0);
      expect(controller.editor.fieldErrors, contains('name'));
      expect(controller.editor.draft, isA<MaterialDraft>());
    },
  );

  test('normalized no-op patch does not invoke the API', () async {
    final current = versionedMaterial();
    controller.openEditMaterial(current);
    final result = await controller.patchMaterial(
      current,
      const MaterialDraft(
        materialCategoryId: categoryId,
        name: '  Steel  ',
        defaultUnit: ' kg ',
        specification: '  ASTM  ',
      ),
    );
    expect(result, same(current));
    expect(api.patchMaterialCalls, 0);
    expect(controller.editor.status, CatalogViewStatus.idle);
  });

  test(
    '412 and 428 expose conflict without retry and retain safe draft',
    () async {
      for (final failure in [preconditionFailed, preconditionRequired]) {
        final result = api.queuePatchCategory();
        final current = versionedCategory();
        final draft = CategoryDraft('Renamed ${failure.status}');
        controller.openEditCategory(current);
        final pending = controller.patchCategory(current, draft);
        result.completeError(failure);
        expect(await pending, isNull);
        expect(controller.editor.status, CatalogViewStatus.conflict);
        expect(controller.editor.draft, same(draft));
      }
      expect(api.patchCategoryCalls, 2);
    },
  );

  test('409, 422 and 403 preserve safe drafts with distinct states', () async {
    final cases = <(MaterialCatalogFailure, CatalogViewStatus)>[
      (
        const MaterialCatalogFailure(
          kind: MaterialCatalogFailureKind.conflict,
          code: 'MATERIAL_CATEGORY_NAME_CONFLICT',
          status: 409,
        ),
        CatalogViewStatus.conflict,
      ),
      (
        const MaterialCatalogFailure(
          kind: MaterialCatalogFailureKind.validation,
          code: 'CATALOG_VALIDATION_FAILED',
          status: 422,
          fieldErrors: {
            'name': ['The supplied value is invalid.'],
          },
        ),
        CatalogViewStatus.error,
      ),
      (
        const MaterialCatalogFailure(
          kind: MaterialCatalogFailureKind.forbidden,
          code: 'ACCESS_DENIED',
          status: 403,
        ),
        CatalogViewStatus.permissionDenied,
      ),
    ];
    for (final (failure, status) in cases) {
      final result = api.queueCreateCategory();
      final draft = CategoryDraft('Category ${failure.status}');
      controller.openCreateCategory(draft);
      final pending = controller.createCategory(draft);
      result.completeError(failure);
      expect(await pending, isNull);
      expect(controller.editor.status, status);
      expect(controller.editor.draft, same(draft));
    }
    expect(api.createCategoryCalls, 3);
  });

  test(
    'successful write publishes matching detail and closes editor once',
    () async {
      final result = api.queueCreateCategory();
      const draft = CategoryDraft('Concrete');
      controller.openCreateCategory(draft);
      final pending = controller.createCategory(draft);
      result.complete(versionedCategory());
      expect(await pending, isNotNull);
      expect(api.createCategoryCalls, 1);
      expect(
        controller.selectedCategory.value!.value.materialCategoryId,
        categoryId,
      );
      expect(controller.editor.isOpen, isFalse);
    },
  );

  test(
    'write timeout reports ambiguous persistence and never retries',
    () async {
      final result = api.queueCreateCategory();
      const draft = CategoryDraft('Concrete');
      controller.openCreateCategory(draft);
      final pending = controller.createCategory(draft);
      result.completeError(ambiguousTimeout);
      expect(await pending, isNull);
      expect(api.createCategoryCalls, 1);
      expect(controller.editor.persistenceMayBeUnknown, isTrue);
      expect(controller.editor.draft, same(draft));
    },
  );

  test(
    'logout during write cancels ownership and ignores late success',
    () async {
      final result = api.queueCreateCategory();
      const draft = CategoryDraft('Concrete');
      controller.openCreateCategory(draft);
      final pending = controller.createCategory(draft);
      controller.updateSession(
        CatalogSessionSnapshot(
          phase: CatalogSessionPhase.anonymous,
          generation: 2,
        ),
      );
      result.complete(versionedCategory());
      expect(await pending, isNull);
      expect(api.writeCancellations.single.isCancelled, isTrue);
      expect(controller.selectedCategory.value, isNull);
    },
  );

  test('dispose cancels pending work without late notifications', () async {
    final result = api.queueMaterials();
    var notifications = 0;
    controller.addListener(() => notifications++);
    final pending = controller.loadMaterials(MaterialQuery());
    final beforeDispose = notifications;
    controller.dispose();
    result.complete(page([material()]));
    await pending;
    expect(api.materialCancellations.single.isCancelled, isTrue);
    expect(notifications, beforeDispose);
    controller = MaterialCatalogController(
      api: ControlledCatalogApi(),
      session: procurementSession(),
    );
  });
}

CatalogSessionSnapshot procurementSession() =>
    authenticated(1, 'user', {'PROCUREMENT_OFFICER'});
CatalogSessionSnapshot authenticated(
  int generation,
  String id,
  Set<String> roles,
) => CatalogSessionSnapshot(
  phase: CatalogSessionPhase.authenticated,
  generation: generation,
  identityId: id,
  roles: roles,
);

final unauthorized = MaterialCatalogFailure(
  kind: MaterialCatalogFailureKind.unauthorized,
  code: 'AUTH_REQUIRED',
  status: 401,
);
final unavailable = MaterialCatalogFailure(
  kind: MaterialCatalogFailureKind.unavailable,
  code: 'CATALOG_UNAVAILABLE',
  status: 503,
);
final preconditionFailed = MaterialCatalogFailure(
  kind: MaterialCatalogFailureKind.preconditionFailed,
  code: 'CATALOG_PRECONDITION_FAILED',
  status: 412,
);
final preconditionRequired = MaterialCatalogFailure(
  kind: MaterialCatalogFailureKind.preconditionRequired,
  code: 'CATALOG_PRECONDITION_REQUIRED',
  status: 428,
);
final ambiguousTimeout = MaterialCatalogFailure(
  kind: MaterialCatalogFailureKind.timeout,
  code: 'CATALOG_TIMEOUT',
  writeOutcomeMayBeUnknown: true,
);

MaterialCategoryDto category() =>
    const MaterialCategoryDto(materialCategoryId: categoryId, name: 'Concrete');
MaterialDto material({String name = 'Steel'}) => MaterialDto(
  materialId: materialId,
  materialCategoryId: categoryId,
  materialCategoryName: 'Metals',
  name: name,
  defaultUnit: 'kg',
  specification: 'ASTM',
);
CatalogPage<T> page<T>(List<T> rows) => CatalogPage(
  data: rows,
  page: PageMetadata(
    number: 1,
    size: 25,
    totalItems: rows.length,
    totalPages: rows.isEmpty ? 0 : 1,
  ),
);
VersionedResource<MaterialCategoryDto> versionedCategory() => VersionedResource(
  value: category(),
  etag: StrongCatalogEtag.parse(
    '"mc-v1.${List.filled(43, 'A').join()}"',
    CatalogResourceKind.category,
  ),
);
VersionedResource<MaterialDto> versionedMaterial() => VersionedResource(
  value: material(),
  etag: StrongCatalogEtag.parse(
    '"m-v1.${List.filled(43, 'B').join()}"',
    CatalogResourceKind.material,
  ),
);

final class ControlledCatalogApi implements MaterialCatalogApi {
  final _categories = <Completer<CatalogPage<MaterialCategoryDto>>>[];
  final _materials = <Completer<CatalogPage<MaterialDto>>>[];
  final _category = <Completer<VersionedResource<MaterialCategoryDto>>>[];
  final _material = <Completer<VersionedResource<MaterialDto>>>[];
  final _createCategory = <Completer<VersionedResource<MaterialCategoryDto>>>[];
  final _patchCategory = <Completer<VersionedResource<MaterialCategoryDto>>>[];
  final List<CategoryQuery> categoryQueries = [];
  final List<MaterialQuery> materialQueries = [];
  final List<CatalogCancellation> categoryCancellations = [],
      materialCancellations = [],
      writeCancellations = [];
  int createCategoryCalls = 0,
      patchCategoryCalls = 0,
      createMaterialCalls = 0,
      patchMaterialCalls = 0;

  Completer<CatalogPage<MaterialCategoryDto>> queueCategories() {
    final value = Completer<CatalogPage<MaterialCategoryDto>>();
    _categories.add(value);
    return value;
  }

  Completer<CatalogPage<MaterialDto>> queueMaterials() {
    final value = Completer<CatalogPage<MaterialDto>>();
    _materials.add(value);
    return value;
  }

  Completer<VersionedResource<MaterialCategoryDto>> queueCategory() {
    final value = Completer<VersionedResource<MaterialCategoryDto>>();
    _category.add(value);
    return value;
  }

  Completer<VersionedResource<MaterialDto>> queueMaterial() {
    final value = Completer<VersionedResource<MaterialDto>>();
    _material.add(value);
    return value;
  }

  Completer<VersionedResource<MaterialCategoryDto>> queueCreateCategory() {
    final value = Completer<VersionedResource<MaterialCategoryDto>>();
    _createCategory.add(value);
    return value;
  }

  Completer<VersionedResource<MaterialCategoryDto>> queuePatchCategory() {
    final value = Completer<VersionedResource<MaterialCategoryDto>>();
    _patchCategory.add(value);
    return value;
  }

  @override
  Future<CatalogPage<MaterialCategoryDto>> getCategories(
    CategoryQuery query,
    CatalogCancellation cancellation,
  ) {
    categoryQueries.add(query);
    categoryCancellations.add(cancellation);
    return _categories.removeAt(0).future;
  }

  @override
  Future<CatalogPage<MaterialDto>> getMaterials(
    MaterialQuery query,
    CatalogCancellation cancellation,
  ) {
    materialQueries.add(query);
    materialCancellations.add(cancellation);
    return _materials.removeAt(0).future;
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> getCategory(
    String id,
    CatalogCancellation cancellation,
  ) => _category.removeAt(0).future;
  @override
  Future<VersionedResource<MaterialDto>> getMaterial(
    String id,
    CatalogCancellation cancellation,
  ) => _material.removeAt(0).future;
  @override
  Future<VersionedResource<MaterialCategoryDto>> createCategory(
    CreateCategoryInput input,
    CatalogCancellation cancellation,
  ) {
    createCategoryCalls++;
    writeCancellations.add(cancellation);
    return _createCategory.removeAt(0).future;
  }

  @override
  Future<VersionedResource<MaterialCategoryDto>> patchCategory(
    String id,
    VersionedResource<MaterialCategoryDto> current,
    CategoryPatch patch,
    CatalogCancellation cancellation,
  ) {
    patchCategoryCalls++;
    writeCancellations.add(cancellation);
    return _patchCategory.removeAt(0).future;
  }

  @override
  Future<VersionedResource<MaterialDto>> createMaterial(
    CreateMaterialInput input,
    CatalogCancellation cancellation,
  ) {
    createMaterialCalls++;
    throw StateError('Unexpected material create.');
  }

  @override
  Future<VersionedResource<MaterialDto>> patchMaterial(
    String id,
    VersionedResource<MaterialDto> current,
    MaterialPatch patch,
    CatalogCancellation cancellation,
  ) {
    patchMaterialCalls++;
    throw StateError('Unexpected material patch.');
  }
}
