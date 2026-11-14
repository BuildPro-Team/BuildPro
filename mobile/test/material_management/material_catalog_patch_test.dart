import 'package:buildpro_mobile/features/material_management/data/material_catalog_patch.dart';
import 'package:flutter_test/flutter_test.dart';

const categoryId = '11111111-1111-7111-8111-111111111111';

void main() {
  test('category patch requires a present non-null typed field', () {
    expect(() => CategoryPatch(), throwsArgumentError);
    expect(CategoryPatch(name: const PatchField.value('Concrete')).toJson(), {
      'name': 'Concrete',
    });
  });

  test(
    'material patch distinguishes omitted specification from explicit null',
    () {
      final rename = MaterialPatch(name: const PatchField.value('Steel'));
      expect(rename.toJson(), {'name': 'Steel'});
      expect(rename.toJson().containsKey('specification'), isFalse);

      final clear = MaterialPatch(
        specification: const PatchField<String?>.value(null),
      );
      expect(clear.toJson().containsKey('specification'), isTrue);
      expect(clear.toJson()['specification'], isNull);
    },
  );

  test(
    'material patch rejects empty patches and invalid category identifiers',
    () {
      expect(() => MaterialPatch(), throwsArgumentError);
      expect(
        () => MaterialPatch(
          materialCategoryId: const PatchField.value('not-a-uuid'),
        ),
        throwsFormatException,
      );
    },
  );

  test('material patch preserves all typed present values', () {
    final json = MaterialPatch(
      materialCategoryId: const PatchField.value(categoryId),
      name: const PatchField.value('Rebar'),
      defaultUnit: const PatchField.value('m'),
      specification: const PatchField<String?>.value('12 mm'),
    ).toJson();
    expect(json, {
      'materialCategoryId': categoryId,
      'name': 'Rebar',
      'defaultUnit': 'm',
      'specification': '12 mm',
    });
  });
}
