const CATALOG_BOUNDARY_WHITESPACE = new Set([
  ...Array.from({ length: 5 }, (_, index) => String.fromCodePoint(0x0009 + index)),
  "\u0020", "\u0085", "\u00A0", "\u1680",
  ...Array.from({ length: 11 }, (_, index) => String.fromCodePoint(0x2000 + index)),
  "\u2028", "\u2029", "\u202F", "\u205F", "\u3000",
]);
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/iu;
const NIL_UUID = "00000000-0000-0000-0000-000000000000";

export const CATALOG_LIMITS = Object.freeze({
  categoryName: 100,
  materialName: 200,
  defaultUnit: 32,
  specification: 2000,
  pageSize: 100,
});

export class CatalogValidationError extends Error {
  constructor(errors) {
    super("The catalog request contains invalid values.");
    this.name = "CatalogValidationError";
    this.code = "CLIENT_VALIDATION_FAILED";
    this.errors = Object.freeze({ ...errors });
  }
}

function fail(field, message) {
  throw new CatalogValidationError({ [field]: message });
}

function assertUnicodeScalarString(value, field) {
  if (typeof value !== "string") {
    fail(field, "Must be a string.");
  }

  if (value.includes("\u0000")) {
    fail(field, "Must not contain U+0000.");
  }

  for (let index = 0; index < value.length; index += 1) {
    const codeUnit = value.charCodeAt(index);
    if (codeUnit >= 0xD800 && codeUnit <= 0xDBFF) {
      const next = value.charCodeAt(index + 1);
      if (!(next >= 0xDC00 && next <= 0xDFFF)) {
        fail(field, "Must contain valid Unicode scalar values.");
      }
      index += 1;
    } else if (codeUnit >= 0xDC00 && codeUnit <= 0xDFFF) {
      fail(field, "Must contain valid Unicode scalar values.");
    }
  }
}

export function unicodeScalarLength(value) {
  assertUnicodeScalarString(value, "value");
  return [...value].length;
}

export function trimCatalogBoundary(value) {
  assertUnicodeScalarString(value, "value");
  return trimBoundary(value);
}

function trimBoundary(value) {
  const scalars = [...value];
  let start = 0;
  let end = scalars.length;
  while (start < end && CATALOG_BOUNDARY_WHITESPACE.has(scalars[start])) start += 1;
  while (end > start && CATALOG_BOUNDARY_WHITESPACE.has(scalars[end - 1])) end -= 1;
  return scalars.slice(start, end).join("");
}

function normalizeRequiredText(value, field, maximum) {
  assertUnicodeScalarString(value, field);
  const normalized = trimBoundary(value);
  const length = [...normalized].length;

  if (length === 0) {
    fail(field, "Is required.");
  }

  if (length > maximum) {
    fail(field, `Must not exceed ${maximum} Unicode scalar values.`);
  }

  return normalized;
}

export function validateCategoryId(value, field = "materialCategoryId") {
  if (typeof value !== "string" || !UUID.test(value) || value.toLowerCase() === NIL_UUID) {
    fail(field, "Must be a non-empty UUID.");
  }

  return value.toLowerCase();
}

function normalizeSpecification(value) {
  if (value === null) {
    return null;
  }

  assertUnicodeScalarString(value, "specification");
  const normalized = trimBoundary(value);
  if (normalized.length === 0) {
    return null;
  }

  if ([...normalized].length > CATALOG_LIMITS.specification) {
    fail("specification", `Must not exceed ${CATALOG_LIMITS.specification} Unicode scalar values.`);
  }

  return normalized;
}

function normalizeDefaultUnit(value) {
  assertUnicodeScalarString(value, "defaultUnit");
  if ([...value].some((scalar) => {
    const codePoint = scalar.codePointAt(0);
    return codePoint <= 0x001F || (codePoint >= 0x007F && codePoint <= 0x009F);
  })) {
    fail("defaultUnit", "Must not contain C0 or C1 control characters.");
  }

  return normalizeRequiredText(value, "defaultUnit", CATALOG_LIMITS.defaultUnit);
}

function rejectUnknownProperties(input, allowed) {
  if (input === null || typeof input !== "object" || Array.isArray(input)) {
    fail("request", "Must be a JSON object.");
  }

  const unknown = Object.keys(input).find((property) => !allowed.includes(property));
  if (unknown) {
    fail("request", `Unknown property: ${unknown}.`);
  }
}

export function normalizeCategoryCreate(input) {
  rejectUnknownProperties(input, ["name"]);
  return {
    name: normalizeRequiredText(input.name, "name", CATALOG_LIMITS.categoryName),
  };
}

export function normalizeMaterialCreate(input) {
  rejectUnknownProperties(input, ["materialCategoryId", "name", "defaultUnit", "specification"]);
  return {
    materialCategoryId: validateCategoryId(input.materialCategoryId),
    name: normalizeRequiredText(input.name, "name", CATALOG_LIMITS.materialName),
    defaultUnit: normalizeDefaultUnit(input.defaultUnit),
    specification: input.specification === undefined
      ? null
      : normalizeSpecification(input.specification),
  };
}

function ensurePatchHasChanges(patch, current) {
  const properties = Object.keys(patch);
  if (properties.length === 0) {
    fail("request", "At least one field must be supplied.");
  }

  if (current === null || typeof current !== "object" || Array.isArray(current)) {
    fail("request", "The current resource is required to prevent a no-op update.");
  }

  if (properties.every((property) => patch[property] === current[property])) {
    fail("request", "The patch does not change the resource.");
  }
}

export function normalizeCategoryPatch(input, current) {
  rejectUnknownProperties(input, ["name"]);
  const patch = {};
  if (Object.hasOwn(input, "name")) {
    patch.name = normalizeRequiredText(input.name, "name", CATALOG_LIMITS.categoryName);
  }

  ensurePatchHasChanges(patch, current);
  return patch;
}
export function normalizeMaterialPatch(input, current) {
  rejectUnknownProperties(input, ["materialCategoryId", "name", "defaultUnit", "specification"]);
  const patch = {};

  if (Object.hasOwn(input, "materialCategoryId")) {
    patch.materialCategoryId = validateCategoryId(input.materialCategoryId);
  }

  if (Object.hasOwn(input, "name")) {
    patch.name = normalizeRequiredText(input.name, "name", CATALOG_LIMITS.materialName);
  }

  if (Object.hasOwn(input, "defaultUnit")) {
    patch.defaultUnit = normalizeDefaultUnit(input.defaultUnit);
  }

  if (Object.hasOwn(input, "specification")) {
    patch.specification = normalizeSpecification(input.specification);
  }

  ensurePatchHasChanges(patch, current);
  return patch;
}
