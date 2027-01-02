import 'package:flutter/foundation.dart';

import '../data/catalog_transport.dart';
import '../data/material_catalog_api.dart';
import '../data/material_catalog_failure.dart';
import '../data/material_catalog_models.dart';
import '../data/material_catalog_patch.dart';
import '../data/material_catalog_query.dart';
import 'material_catalog_validation.dart';

enum CatalogSessionPhase {
  anonymous,
  authenticated,
  expired,
  resumeVerification,
}

final class CatalogSessionSnapshot {
  CatalogSessionSnapshot({
    required this.phase,
    required this.generation,
    this.identityId,
    Set<String> roles = const {},
  }) : roles = Set.unmodifiable(roles) {
    if (phase == CatalogSessionPhase.authenticated &&
        (identityId == null || identityId!.isEmpty)) {
      throw ArgumentError('An authenticated identity is required.');
    }
  }
  final CatalogSessionPhase phase;
  final int generation;
  final String? identityId;
  final Set<String> roles;
  bool get canBrowse =>
      phase == CatalogSessionPhase.authenticated &&
      roles.any(_browseRoles.contains);
  bool get canManage =>
      phase == CatalogSessionPhase.authenticated &&
      roles.contains('PROCUREMENT_OFFICER');
  static const _browseRoles = {
    'MANAGER',
    'SITE_ENGINEER',
    'PROCUREMENT_OFFICER',
    'SUPPLIER',
  };
}

enum CatalogViewStatus {
  idle,
  loading,
  ready,
  empty,
  refreshing,
  submitting,
  error,
  permissionDenied,
  sessionExpired,
  conflict,
}

final class CatalogViewState<T> {
  const CatalogViewState({
    this.status = CatalogViewStatus.idle,
    this.value,
    this.failure,
  });
  final CatalogViewStatus status;
  final T? value;
  final MaterialCatalogFailure? failure;
  CatalogViewState<T> loading({required bool refresh}) => CatalogViewState(
    status: refresh && value != null
        ? CatalogViewStatus.refreshing
        : CatalogViewStatus.loading,
    value: refresh ? value : null,
  );
}

enum CatalogEditorKind {
  createCategory,
  editCategory,
  createMaterial,
  editMaterial,
}

final class CatalogEditorState {
  const CatalogEditorState({
    this.kind,
    this.status = CatalogViewStatus.idle,
    this.draft,
    this.failure,
    this.fieldErrors = const {},
    this.persistenceMayBeUnknown = false,
  });
  final CatalogEditorKind? kind;
  final CatalogViewStatus status;
  final Object? draft;
  final MaterialCatalogFailure? failure;
  final Map<String, List<String>> fieldErrors;
  final bool persistenceMayBeUnknown;
  bool get isOpen => kind != null;
}

final class CategoryDraft {
  const CategoryDraft(this.name);
  final String name;
}

final class MaterialDraft {
  const MaterialDraft({
    required this.materialCategoryId,
    required this.name,
    required this.defaultUnit,
    required this.specification,
  });
  final String materialCategoryId;
  final String name;
  final String defaultUnit;
  final String? specification;
}

final class MaterialCatalogController extends ChangeNotifier {
  MaterialCatalogController({required this._api, required this._session}) {
    _applyUnavailableSession();
  }
  final MaterialCatalogApi _api;
  CatalogSessionSnapshot _session;
  bool _disposed = false;
  int _lifecycle = 0,
      _categoryListEpoch = 0,
      _materialListEpoch = 0,
      _categoryDetailEpoch = 0,
      _materialDetailEpoch = 0,
      _categoryOptionsEpoch = 0,
      _writeEpoch = 0;
  CatalogCancellationSignal? _categoryListCancel,
      _materialListCancel,
      _categoryDetailCancel,
      _materialDetailCancel,
      _categoryOptionsCancel,
      _writeCancel;
  CategoryQuery _categoryQuery = CategoryQuery();
  MaterialQuery _materialQuery = MaterialQuery();
  CatalogViewState<CatalogPage<MaterialCategoryDto>> categories =
      const CatalogViewState();
  CatalogViewState<CatalogPage<MaterialDto>> materials =
      const CatalogViewState();
  CatalogViewState<CatalogPage<MaterialCategoryDto>> categoryOptions =
      const CatalogViewState();
  CatalogViewState<VersionedResource<MaterialCategoryDto>> selectedCategory =
      const CatalogViewState();
  CatalogViewState<VersionedResource<MaterialDto>> selectedMaterial =
      const CatalogViewState();
  CatalogEditorState editor = const CatalogEditorState();
  CatalogSessionSnapshot get session => _session;
  bool get canBrowse => _session.canBrowse;
  bool get canManage => _session.canManage;

  void updateSession(CatalogSessionSnapshot next) {
    final changed =
        next.generation != _session.generation ||
        next.identityId != _session.identityId ||
        next.phase != _session.phase ||
        !setEquals(next.roles, _session.roles);
    if (!changed) return;
    final oldIdentity = _session.identityId, couldManage = _session.canManage;
    _session = next;
    _invalidateAll();
    if (oldIdentity != next.identityId || !next.canBrowse) _clearPrivateState();
    if (couldManage && !next.canManage) editor = const CatalogEditorState();
    _applyUnavailableSession();
    _notify();
  }

  void appPaused() {
    _invalidateAll();
    _clearPrivateState();
    categories = const CatalogViewState(
      status: CatalogViewStatus.permissionDenied,
    );
    materials = const CatalogViewState(
      status: CatalogViewStatus.permissionDenied,
    );
    _notify();
  }

  void resumePendingVerification(int generation) => updateSession(
    CatalogSessionSnapshot(
      phase: CatalogSessionPhase.resumeVerification,
      generation: generation,
    ),
  );
  void workspaceLost() {
    _invalidateAll();
    _clearPrivateState();
    _notify();
  }

  void clearSelectedCategory() {
    _categoryDetailCancel?.cancel();
    _categoryDetailCancel = null;
    ++_categoryDetailEpoch;
    selectedCategory = const CatalogViewState();
    _notify();
  }

  void clearSelectedMaterial() {
    _materialDetailCancel?.cancel();
    _materialDetailCancel = null;
    ++_materialDetailEpoch;
    selectedMaterial = const CatalogViewState();
    _notify();
  }

  Future<void> loadCategories(
    CategoryQuery query, {
    bool refresh = false,
  }) async {
    if (!_prepareBrowse(categoryFlow: true)) return;
    final owner = _replace(_categoryListCancel, ++_categoryListEpoch);
    _categoryListCancel = owner.signal;
    _categoryQuery = query;
    try {
      final normalized = CategoryQuery(
        search: MaterialCatalogValidation.categorySearch(query.search),
        page: query.page,
        pageSize: query.pageSize,
        sort: query.sort,
        direction: query.direction,
      );
      _categoryQuery = normalized;
      categories = categories.loading(refresh: refresh);
      _notify();
      final value = await _api.getCategories(normalized, owner.signal);
      if (!_owns(owner, _categoryListCancel, _categoryListEpoch)) return;
      categories = CatalogViewState(
        status: value.data.isEmpty
            ? CatalogViewStatus.empty
            : CatalogViewStatus.ready,
        value: value,
      );
      _notify();
    } on CatalogValidationException catch (error) {
      if (!_owns(owner, _categoryListCancel, _categoryListEpoch)) return;
      categories = _failureState(
        _searchValidationFailure(error),
        categories.value,
      );
      _notify();
    } on MaterialCatalogFailure catch (failure) {
      if (!_owns(owner, _categoryListCancel, _categoryListEpoch) ||
          _cancelled(failure)) {
        return;
      }
      categories = _failureState(failure, categories.value);
      _authoritativeFailure(failure);
      _notify();
    }
  }

  Future<void> retryCategories() =>
      loadCategories(_categoryQuery, refresh: true);

  Future<void> loadCategoryOptions(CategoryQuery query) async {
    if (!_prepareBrowse()) return;
    final owner = _replace(_categoryOptionsCancel, ++_categoryOptionsEpoch);
    _categoryOptionsCancel = owner.signal;
    try {
      final normalized = CategoryQuery(
        search: MaterialCatalogValidation.categorySearch(query.search),
        page: query.page,
        pageSize: query.pageSize,
        sort: query.sort,
        direction: query.direction,
      );
      categoryOptions = const CatalogViewState(
        status: CatalogViewStatus.loading,
      );
      _notify();
      final value = await _api.getCategories(normalized, owner.signal);
      if (!_owns(owner, _categoryOptionsCancel, _categoryOptionsEpoch)) return;
      categoryOptions = CatalogViewState(
        status: value.data.isEmpty
            ? CatalogViewStatus.empty
            : CatalogViewStatus.ready,
        value: value,
      );
      _notify();
    } on CatalogValidationException catch (error) {
      if (!_owns(owner, _categoryOptionsCancel, _categoryOptionsEpoch)) return;
      categoryOptions = _failureState(
        _searchValidationFailure(error),
        categoryOptions.value,
      );
      _notify();
    } on MaterialCatalogFailure catch (failure) {
      if (!_owns(owner, _categoryOptionsCancel, _categoryOptionsEpoch) ||
          _cancelled(failure)) {
        return;
      }
      categoryOptions = _failureState(failure, null);
      _authoritativeFailure(failure);
      _notify();
    }
  }

  void clearCategoryOptions() {
    _categoryOptionsCancel?.cancel();
    _categoryOptionsCancel = null;
    ++_categoryOptionsEpoch;
    categoryOptions = const CatalogViewState();
    _notify();
  }

  Future<void> loadMaterials(
    MaterialQuery query, {
    bool refresh = false,
  }) async {
    if (!_prepareBrowse(categoryFlow: false)) return;
    final owner = _replace(_materialListCancel, ++_materialListEpoch);
    _materialListCancel = owner.signal;
    _materialQuery = query;
    try {
      final normalized = MaterialQuery(
        search: MaterialCatalogValidation.materialSearch(query.search),
        materialCategoryId: query.materialCategoryId,
        page: query.page,
        pageSize: query.pageSize,
        sort: query.sort,
        direction: query.direction,
      );
      _materialQuery = normalized;
      materials = materials.loading(refresh: refresh);
      _notify();
      final value = await _api.getMaterials(normalized, owner.signal);
      if (!_owns(owner, _materialListCancel, _materialListEpoch)) return;
      materials = CatalogViewState(
        status: value.data.isEmpty
            ? CatalogViewStatus.empty
            : CatalogViewStatus.ready,
        value: value,
      );
      _notify();
    } on CatalogValidationException catch (error) {
      if (!_owns(owner, _materialListCancel, _materialListEpoch)) return;
      materials = _failureState(
        _searchValidationFailure(error),
        materials.value,
      );
      _notify();
    } on MaterialCatalogFailure catch (failure) {
      if (!_owns(owner, _materialListCancel, _materialListEpoch) ||
          _cancelled(failure)) {
        return;
      }
      materials = _failureState(failure, materials.value);
      _authoritativeFailure(failure);
      _notify();
    }
  }

  Future<void> retryMaterials() => loadMaterials(_materialQuery, refresh: true);

  Future<void> loadCategory(String id) async {
    if (!_prepareBrowse()) return;
    final owner = _replace(_categoryDetailCancel, ++_categoryDetailEpoch);
    _categoryDetailCancel = owner.signal;
    selectedCategory = const CatalogViewState(
      status: CatalogViewStatus.loading,
    );
    _notify();
    try {
      final value = await _api.getCategory(id, owner.signal);
      if (!_owns(owner, _categoryDetailCancel, _categoryDetailEpoch)) return;
      selectedCategory = CatalogViewState(
        status: CatalogViewStatus.ready,
        value: value,
      );
      _notify();
    } on MaterialCatalogFailure catch (failure) {
      if (!_owns(owner, _categoryDetailCancel, _categoryDetailEpoch) ||
          _cancelled(failure)) {
        return;
      }
      selectedCategory = _failureState(failure, selectedCategory.value);
      _authoritativeFailure(failure);
      _notify();
    }
  }

  Future<void> loadMaterial(String id) async {
    if (!_prepareBrowse()) return;
    final owner = _replace(_materialDetailCancel, ++_materialDetailEpoch);
    _materialDetailCancel = owner.signal;
    selectedMaterial = const CatalogViewState(
      status: CatalogViewStatus.loading,
    );
    _notify();
    try {
      final value = await _api.getMaterial(id, owner.signal);
      if (!_owns(owner, _materialDetailCancel, _materialDetailEpoch)) return;
      selectedMaterial = CatalogViewState(
        status: CatalogViewStatus.ready,
        value: value,
      );
      _notify();
    } on MaterialCatalogFailure catch (failure) {
      if (!_owns(owner, _materialDetailCancel, _materialDetailEpoch) ||
          _cancelled(failure)) {
        return;
      }
      selectedMaterial = _failureState(failure, selectedMaterial.value);
      _authoritativeFailure(failure);
      _notify();
    }
  }

  void openCreateCategory([CategoryDraft draft = const CategoryDraft('')]) =>
      _openEditor(CatalogEditorKind.createCategory, draft);
  void openEditCategory(VersionedResource<MaterialCategoryDto> value) =>
      _openEditor(
        CatalogEditorKind.editCategory,
        CategoryDraft(value.value.name),
      );
  void openCreateMaterial(MaterialDraft draft) =>
      _openEditor(CatalogEditorKind.createMaterial, draft);
  void openEditMaterial(VersionedResource<MaterialDto> value) => _openEditor(
    CatalogEditorKind.editMaterial,
    MaterialDraft(
      materialCategoryId: value.value.materialCategoryId,
      name: value.value.name,
      defaultUnit: value.value.defaultUnit,
      specification: value.value.specification,
    ),
  );
  void updateDraft(Object draft) {
    if (!editor.isOpen || !canManage) return;
    editor = CatalogEditorState(kind: editor.kind, draft: draft);
    _notify();
  }

  void closeEditor() {
    _writeCancel?.cancel();
    _writeCancel = null;
    ++_writeEpoch;
    editor = const CatalogEditorState();
    _notify();
  }

  Future<VersionedResource<MaterialCategoryDto>?> createCategory(
    CategoryDraft draft,
  ) async {
    final name = _validated(
      () => MaterialCatalogValidation.categoryName(draft.name),
    );
    if (name == null ||
        !_prepareWrite(CatalogEditorKind.createCategory, draft)) {
      return null;
    }
    return _write(
      () => _api.createCategory(CreateCategoryInput(name: name), _writeCancel!),
      onSuccess: (value) => selectedCategory = CatalogViewState(
        status: CatalogViewStatus.ready,
        value: value,
      ),
    );
  }

  Future<VersionedResource<MaterialCategoryDto>?> patchCategory(
    VersionedResource<MaterialCategoryDto> current,
    CategoryDraft draft,
  ) async {
    final name = _validated(
      () => MaterialCatalogValidation.categoryName(draft.name),
    );
    if (name == null || !_prepareWrite(CatalogEditorKind.editCategory, draft)) {
      return null;
    }
    if (name == current.value.name) {
      _finishNoOp(draft);
      return current;
    }
    return _write(
      () => _api.patchCategory(
        current.value.materialCategoryId,
        current,
        CategoryPatch(name: PatchField.value(name)),
        _writeCancel!,
      ),
      onSuccess: (value) => selectedCategory = CatalogViewState(
        status: CatalogViewStatus.ready,
        value: value,
      ),
    );
  }

  Future<VersionedResource<MaterialDto>?> createMaterial(
    MaterialDraft draft,
  ) async {
    final input = _validated(() => _materialInput(draft));
    if (input == null ||
        !_prepareWrite(CatalogEditorKind.createMaterial, draft)) {
      return null;
    }
    return _write(
      () => _api.createMaterial(input, _writeCancel!),
      onSuccess: (value) => selectedMaterial = CatalogViewState(
        status: CatalogViewStatus.ready,
        value: value,
      ),
    );
  }

  Future<VersionedResource<MaterialDto>?> patchMaterial(
    VersionedResource<MaterialDto> current,
    MaterialDraft draft,
  ) async {
    final input = _validated(() => _materialInput(draft));
    if (input == null ||
        !_prepareWrite(CatalogEditorKind.editMaterial, draft)) {
      return null;
    }
    final categoryChanged =
        input.materialCategoryId != current.value.materialCategoryId;
    final nameChanged = input.name != current.value.name;
    final unitChanged = input.defaultUnit != current.value.defaultUnit;
    final specificationChanged =
        input.specification != current.value.specification;
    if (!categoryChanged &&
        !nameChanged &&
        !unitChanged &&
        !specificationChanged) {
      _finishNoOp(draft);
      return current;
    }
    final patch = MaterialPatch(
      materialCategoryId: categoryChanged
          ? PatchField.value(input.materialCategoryId)
          : const PatchField.omitted(),
      name: nameChanged
          ? PatchField.value(input.name)
          : const PatchField.omitted(),
      defaultUnit: unitChanged
          ? PatchField.value(input.defaultUnit)
          : const PatchField.omitted(),
      specification: specificationChanged
          ? PatchField.value(input.specification)
          : const PatchField.omitted(),
    );
    return _write(
      () => _api.patchMaterial(
        current.value.materialId,
        current,
        patch,
        _writeCancel!,
      ),
      onSuccess: (value) => selectedMaterial = CatalogViewState(
        status: CatalogViewStatus.ready,
        value: value,
      ),
    );
  }

  CreateMaterialInput _materialInput(MaterialDraft d) => CreateMaterialInput(
    materialCategoryId: normalizeUuid(d.materialCategoryId),
    name: MaterialCatalogValidation.materialName(d.name),
    defaultUnit: MaterialCatalogValidation.defaultUnit(d.defaultUnit),
    specification: MaterialCatalogValidation.specification(d.specification),
  );
  T? _validated<T>(T Function() action) {
    try {
      return action();
    } on CatalogValidationException catch (f) {
      _validationFailure(f.field);
    } on FormatException {
      _validationFailure('materialCategoryId');
    }
    return null;
  }

  void _validationFailure(String field) {
    editor = CatalogEditorState(
      kind: editor.kind,
      draft: editor.draft,
      status: CatalogViewStatus.error,
      fieldErrors: {
        field: const ['The supplied value is invalid.'],
      },
    );
    _notify();
  }

  bool _prepareBrowse({bool? categoryFlow}) {
    if (_disposed) return false;
    if (_session.canBrowse) return true;
    final status = _sessionStatus;
    if (categoryFlow == true) categories = CatalogViewState(status: status);
    if (categoryFlow == false) materials = CatalogViewState(status: status);
    _notify();
    return false;
  }

  bool _prepareWrite(CatalogEditorKind kind, Object draft) {
    if (_disposed) return false;
    if (!_session.canManage) {
      editor = CatalogEditorState(
        kind: kind,
        draft: draft,
        status: _sessionStatus,
      );
      _notify();
      return false;
    }
    if (_writeCancel != null) return false;
    _writeCancel = CatalogCancellationSignal();
    editor = CatalogEditorState(
      kind: kind,
      draft: draft,
      status: CatalogViewStatus.submitting,
    );
    _notify();
    return true;
  }

  Future<VersionedResource<T>?> _write<T extends CatalogResource>(
    Future<VersionedResource<T>> Function() action, {
    required void Function(VersionedResource<T>) onSuccess,
  }) async {
    final token = ++_writeEpoch, lifecycle = _lifecycle, signal = _writeCancel!;
    try {
      final value = await action();
      if (!_ownsWrite(token, lifecycle, signal)) return null;
      onSuccess(value);
      editor = const CatalogEditorState();
      _writeCancel = null;
      _notify();
      return value;
    } on MaterialCatalogFailure catch (failure) {
      if (!_ownsWrite(token, lifecycle, signal) || _cancelled(failure)) {
        return null;
      }
      _writeCancel = null;
      final status = switch (failure.kind) {
        MaterialCatalogFailureKind.preconditionFailed ||
        MaterialCatalogFailureKind.preconditionRequired ||
        MaterialCatalogFailureKind.conflict => CatalogViewStatus.conflict,
        MaterialCatalogFailureKind.unauthorized =>
          CatalogViewStatus.sessionExpired,
        MaterialCatalogFailureKind.forbidden =>
          CatalogViewStatus.permissionDenied,
        _ => CatalogViewStatus.error,
      };
      editor = CatalogEditorState(
        kind: editor.kind,
        draft: editor.draft,
        status: status,
        failure: failure,
        fieldErrors: failure.fieldErrors,
        persistenceMayBeUnknown: failure.writeOutcomeMayBeUnknown,
      );
      _authoritativeFailure(failure);
      _notify();
      return null;
    }
  }

  void _finishNoOp(Object draft) {
    _writeCancel = null;
    editor = CatalogEditorState(kind: editor.kind, draft: draft);
    _notify();
  }

  void _openEditor(CatalogEditorKind kind, Object draft) {
    if (!canManage || _disposed) return;
    editor = CatalogEditorState(kind: kind, draft: draft);
    _notify();
  }

  void _authoritativeFailure(MaterialCatalogFailure failure) {
    if (failure.kind != MaterialCatalogFailureKind.unauthorized) return;
    _invalidateAll();
    _clearPrivateState();
    categories = const CatalogViewState(
      status: CatalogViewStatus.sessionExpired,
    );
    materials = const CatalogViewState(
      status: CatalogViewStatus.sessionExpired,
    );
  }

  MaterialCatalogFailure _searchValidationFailure(
    CatalogValidationException error,
  ) => MaterialCatalogFailure(
    kind: MaterialCatalogFailureKind.validation,
    code: 'CATALOG_SEARCH_VALIDATION',
    fieldErrors: {
      error.field: [error.message],
    },
  );

  CatalogViewState<T> _failureState<T>(
    MaterialCatalogFailure failure,
    T? previous,
  ) {
    final status = switch (failure.kind) {
      MaterialCatalogFailureKind.unauthorized =>
        CatalogViewStatus.sessionExpired,
      MaterialCatalogFailureKind.forbidden =>
        CatalogViewStatus.permissionDenied,
      MaterialCatalogFailureKind.conflict ||
      MaterialCatalogFailureKind.preconditionFailed ||
      MaterialCatalogFailureKind.preconditionRequired =>
        CatalogViewStatus.conflict,
      _ => CatalogViewStatus.error,
    };
    return CatalogViewState(status: status, value: previous, failure: failure);
  }

  CatalogViewStatus get _sessionStatus =>
      _session.phase == CatalogSessionPhase.expired ||
          _session.phase == CatalogSessionPhase.anonymous
      ? CatalogViewStatus.sessionExpired
      : CatalogViewStatus.permissionDenied;
  bool _cancelled(MaterialCatalogFailure f) =>
      f.kind == MaterialCatalogFailureKind.cancelled;
  _RequestOwner _replace(CatalogCancellationSignal? current, int epoch) {
    current?.cancel();
    return _RequestOwner(CatalogCancellationSignal(), epoch, _lifecycle);
  }

  bool _owns(_RequestOwner o, CatalogCancellationSignal? current, int epoch) =>
      !_disposed &&
      _lifecycle == o.lifecycle &&
      epoch == o.epoch &&
      identical(current, o.signal) &&
      !o.signal.isCancelled;
  bool _ownsWrite(int epoch, int lifecycle, CatalogCancellationSignal signal) =>
      !_disposed &&
      epoch == _writeEpoch &&
      lifecycle == _lifecycle &&
      identical(signal, _writeCancel) &&
      !signal.isCancelled;
  void _invalidateAll() {
    ++_lifecycle;
    for (final signal in [
      _categoryListCancel,
      _materialListCancel,
      _categoryDetailCancel,
      _materialDetailCancel,
      _categoryOptionsCancel,
      _writeCancel,
    ]) {
      signal?.cancel();
    }
    _categoryListCancel = _materialListCancel = _categoryDetailCancel =
        _materialDetailCancel = _categoryOptionsCancel = _writeCancel = null;
    ++_writeEpoch;
  }

  void _clearPrivateState() {
    categories = const CatalogViewState();
    materials = const CatalogViewState();
    selectedCategory = const CatalogViewState();
    selectedMaterial = const CatalogViewState();
    categoryOptions = const CatalogViewState();
    editor = const CatalogEditorState();
  }

  void _applyUnavailableSession() {
    if (_session.canBrowse) return;
    categories = CatalogViewState(status: _sessionStatus);
    materials = CatalogViewState(status: _sessionStatus);
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    if (_disposed) return;
    _invalidateAll();
    _disposed = true;
    super.dispose();
  }
}

final class _RequestOwner {
  const _RequestOwner(this.signal, this.epoch, this.lifecycle);
  final CatalogCancellationSignal signal;
  final int epoch;
  final int lifecycle;
}
