import assert from "node:assert/strict";
import test from "node:test";

import {
  CatalogValidationError,
  normalizeCategoryCreate,
  normalizeCategoryPatch,
  normalizeMaterialCreate,
  normalizeMaterialPatch,
  trimCatalogBoundary,
  unicodeScalarLength,
  validateCategoryId,
} from "./catalogValidation.js";

const CATEGORY_ID = "0199f2cf-5a5a-7abc-8def-0123456789ab";

test("counts Unicode scalars and uses the approved boundary whitespace", () => {
  assert.equal(unicodeScalarLength("a😀b"), 3);
  assert.equal(trimCatalogBoundary("\u3000\u00A0 Stone \u202F"), "Stone");
  assert.equal(normalizeCategoryCreate({ name: ` ${"😀".repeat(100)} ` }).name.length, 200);
  assert.throws(
    () => normalizeCategoryCreate({ name: "😀".repeat(101) }),
    CatalogValidationError,
  );
});

test("rejects NUL and invalid Unicode scalar sequences", () => {
  for (const name of ["bad\u0000name", "bad\uD800name", "bad\uDC00name"]) {
    assert.throws(() => normalizeCategoryCreate({ name }), CatalogValidationError);
  }
});

test("validates required identifiers, required fields and exact length limits", () => {
  assert.equal(validateCategoryId(CATEGORY_ID), CATEGORY_ID);
  for (const value of [null, "", "00000000-0000-0000-0000-000000000000", "not-a-guid"]) {
    assert.throws(() => validateCategoryId(value), CatalogValidationError);
  }

  assert.deepEqual(normalizeMaterialCreate({
    materialCategoryId: CATEGORY_ID,
    name: "N".repeat(200),
    defaultUnit: "U".repeat(32),
  }), {
    materialCategoryId: CATEGORY_ID,
    name: "N".repeat(200),
    defaultUnit: "U".repeat(32),
    specification: null,
  });

  assert.throws(() => normalizeMaterialCreate({
    materialCategoryId: CATEGORY_ID,
    name: "N".repeat(201),
    defaultUnit: "kg",
  }), CatalogValidationError);

  const astral = "\u{1F600}";
  assert.deepEqual(normalizeMaterialCreate({
    materialCategoryId: CATEGORY_ID,
    name: astral.repeat(200),
    defaultUnit: astral.repeat(32),
    specification: astral.repeat(2000),
  }), {
    materialCategoryId: CATEGORY_ID,
    name: astral.repeat(200),
    defaultUnit: astral.repeat(32),
    specification: astral.repeat(2000),
  });

  for (const input of [
    { name: "N".repeat(201), defaultUnit: "kg" },
    { name: "Steel", defaultUnit: "U".repeat(33) },
    { name: "Steel", defaultUnit: "kg", specification: "S".repeat(2001) },
  ]) {
    assert.throws(() => normalizeMaterialCreate({ materialCategoryId: CATEGORY_ID, ...input }), CatalogValidationError);
  }
});

test("rejects all C0 and C1 controls in DefaultUnit", () => {
  for (const codePoint of [0x00, 0x09, 0x1F, 0x7F, 0x85, 0x9F]) {
    assert.throws(() => normalizeMaterialCreate({
      materialCategoryId: CATEGORY_ID,
      name: "Steel",
      defaultUnit: `kg${String.fromCodePoint(codePoint)}`,
    }), CatalogValidationError);
  }
});

test("normalizes nullable specification and enforces its scalar limit", () => {
  assert.equal(normalizeMaterialCreate({
    materialCategoryId: CATEGORY_ID,
    name: "Steel",
    defaultUnit: "kg",
    specification: " \u3000 ",
  }).specification, null);

  assert.equal(normalizeMaterialCreate({
    materialCategoryId: CATEGORY_ID,
    name: "Steel",
    defaultUnit: "kg",
    specification: "😀".repeat(2000),
  }).specification.length, 4000);

  assert.throws(() => normalizeMaterialCreate({
    materialCategoryId: CATEGORY_ID,
    name: "Steel",
    defaultUnit: "kg",
    specification: "😀".repeat(2001),
  }), CatalogValidationError);
});

test("PATCH keeps omitted fields distinct from explicit null", () => {
  assert.deepEqual(normalizeMaterialPatch(
    { specification: null },
    { specification: "ASTM", name: "Steel", defaultUnit: "kg", materialCategoryId: CATEGORY_ID },
  ), { specification: null });

  assert.deepEqual(normalizeMaterialPatch(
    { name: " New name " },
    { specification: null, name: "Old", defaultUnit: "kg", materialCategoryId: CATEGORY_ID },
  ), { name: "New name" });

  assert.throws(() => normalizeMaterialPatch({ name: null }), CatalogValidationError);
  assert.throws(() => normalizeMaterialPatch({ materialCategoryId: null }), CatalogValidationError);
  assert.throws(() => normalizeMaterialPatch({ defaultUnit: null }), CatalogValidationError);
});

test("PATCH rejects empty, unknown and normalized no-op payloads", () => {
  assert.throws(() => normalizeCategoryPatch({}, { name: "Stone" }), CatalogValidationError);
  assert.throws(() => normalizeCategoryPatch({ unknown: true }), CatalogValidationError);
  assert.throws(
    () => normalizeCategoryPatch({ name: "\u3000Stone " }, { name: "Stone" }),
    CatalogValidationError,
  );
  assert.throws(
    () => normalizeMaterialPatch({ specification: " \u3000" }, { specification: null }),
    CatalogValidationError,
  );
});
