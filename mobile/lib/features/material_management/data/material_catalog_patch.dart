import 'material_catalog_models.dart';

sealed class PatchField<T> {
  const PatchField();

  const factory PatchField.omitted() = OmittedPatchField<T>;
  const factory PatchField.value(T value) = PresentPatchField<T>;

  bool get isPresent;
  T get value;
}

final class OmittedPatchField<T> extends PatchField<T> {
  const OmittedPatchField();

  @override
  bool get isPresent => false;

  @override
  T get value => throw StateError('The field is omitted.');
}

final class PresentPatchField<T> extends PatchField<T> {
  const PresentPatchField(this._value);
  final T _value;

  @override
  bool get isPresent => true;

  @override
  T get value => _value;
}

final class CategoryPatch {
  CategoryPatch({this.name = const PatchField<String>.omitted()}) {
    if (!name.isPresent) throw ArgumentError('At least one field is required.');
  }

  final PatchField<String> name;

  Map<String, Object?> toJson() => {'name': name.value};
}

final class MaterialPatch {
  MaterialPatch({
    this.materialCategoryId = const PatchField<String>.omitted(),
    this.name = const PatchField<String>.omitted(),
    this.defaultUnit = const PatchField<String>.omitted(),
    this.specification = const PatchField<String?>.omitted(),
  }) {
    if (!materialCategoryId.isPresent &&
        !name.isPresent &&
        !defaultUnit.isPresent &&
        !specification.isPresent) {
      throw ArgumentError('At least one field is required.');
    }
    if (materialCategoryId.isPresent) {
      normalizeUuid(materialCategoryId.value);
    }
  }

  final PatchField<String> materialCategoryId;
  final PatchField<String> name;
  final PatchField<String> defaultUnit;
  final PatchField<String?> specification;

  Map<String, Object?> toJson() => {
    if (materialCategoryId.isPresent)
      'materialCategoryId': normalizeUuid(materialCategoryId.value),
    if (name.isPresent) 'name': name.value,
    if (defaultUnit.isPresent) 'defaultUnit': defaultUnit.value,
    if (specification.isPresent) 'specification': specification.value,
  };
}
