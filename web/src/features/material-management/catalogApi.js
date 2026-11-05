import {
  CATALOG_LIMITS,
  CatalogValidationError,
  normalizeCategoryCreate,
  normalizeCategoryPatch,
  normalizeMaterialCreate,
  normalizeMaterialPatch,
  trimCatalogBoundary,
  unicodeScalarLength,
  validateCategoryId,
} from "./catalogValidation.js";

const DEFAULT_TIMEOUT_MS = 12_000;
const STRONG_ETAG = /^"(mc-v1|m-v1)\.[A-Za-z0-9_-]{43}"$/u;
const KNOWN_CODES = new Set([
  "CATALOG_INVALID_REQUEST",
  "CATALOG_UNSUPPORTED_MEDIA_TYPE",
  "CATALOG_REQUEST_TOO_LARGE",
  "CATALOG_VALIDATION_FAILED",
  "ACCESS_DENIED",
  "CATALOG_RESOURCE_NOT_FOUND",
  "CATALOG_CATEGORY_INVALID",
  "MATERIAL_CATEGORY_NAME_CONFLICT",
  "MATERIAL_NAME_CONFLICT",
  "CATALOG_UNAVAILABLE",
  "CATALOG_PRECONDITION_REQUIRED",
  "CATALOG_PRECONDITION_FAILED",
  "MATERIAL_REFERENCED_IMMUTABLE",
  "MATERIAL_CATEGORY_REFERENCED_IMMUTABLE",
]);
const SAFE_ERROR_FIELDS = new Set([
  "request",
  "search",
  "page",
  "pageSize",
  "sort",
  "direction",
  "materialCategoryId",
  "name",
  "defaultUnit",
  "specification",
  "If-Match",
]);

const STATUS_MESSAGES = Object.freeze({
  400: "The catalog request is invalid.",
  401: "Authentication is required.",
  403: "You are not authorized to perform this catalog operation.",
  404: "The requested catalog resource was not found.",
  409: "The catalog change conflicts with existing data.",
  412: "The catalog resource changed. Reload it before trying again.",
  413: "The catalog request is too large.",
  415: "The catalog request media type is unsupported.",
  422: "The catalog values are invalid.",
  428: "A current catalog revision is required.",
  503: "The catalog is temporarily unavailable.",
});

export class CatalogApiError extends Error {
  constructor({ message, status = 0, code = "CATALOG_REQUEST_FAILED", fieldErrors = {}, retryAfter = null }) {
    super(message);
    this.name = "CatalogApiError";
    this.status = status;
    this.code = code;
    this.fieldErrors = Object.freeze(fieldErrors);
    this.retryAfter = retryAfter;
  }
}

function isPlainObject(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

function assertUuid(value, field) {
  return validateCategoryId(value, field);
}

function responseUuid(value) {
  try {
    return validateCategoryId(value);
  } catch {
    throw invalidResponse();
  }
}

function parseCategory(value) {
  if (!isPlainObject(value)) {
    throw invalidResponse();
  }

  try {
    const parsed = {
      materialCategoryId: responseUuid(value.materialCategoryId),
      name: requiredResponseString(value.name),
    };
    if (normalizeCategoryCreate({ name: parsed.name }).name !== parsed.name) throw invalidResponse();
    return Object.freeze(parsed);
  } catch {
    throw invalidResponse();
  }
}

function parseMaterial(value) {
  if (!isPlainObject(value)) {
    throw invalidResponse();
  }

  if (value.specification !== null && typeof value.specification !== "string") {
    throw invalidResponse();
  }

  try {
    const parsed = {
      materialId: responseUuid(value.materialId),
      materialCategoryId: responseUuid(value.materialCategoryId),
      materialCategoryName: requiredResponseString(value.materialCategoryName),
      name: requiredResponseString(value.name),
      defaultUnit: requiredResponseString(value.defaultUnit),
      specification: value.specification,
    };
    const normalized = normalizeMaterialCreate({
      materialCategoryId: parsed.materialCategoryId,
      name: parsed.name,
      defaultUnit: parsed.defaultUnit,
      specification: parsed.specification,
    });
    if (normalized.name !== parsed.name || normalized.defaultUnit !== parsed.defaultUnit
        || normalized.specification !== parsed.specification
        || normalizeCategoryCreate({ name: parsed.materialCategoryName }).name !== parsed.materialCategoryName) {
      throw invalidResponse();
    }
    return Object.freeze(parsed);
  } catch {
    throw invalidResponse();
  }
}

function requiredResponseString(value) {
  if (typeof value !== "string" || value.length === 0) {
    throw invalidResponse();
  }

  return value;
}

function parsePage(value, itemParser) {
  if (!isPlainObject(value) || !Array.isArray(value.data) || !isPlainObject(value.page)) {
    throw invalidResponse();
  }

  const { number, size, totalItems, totalPages } = value.page;
  if (![number, size, totalItems, totalPages].every(Number.isSafeInteger)
      || number < 1 || size < 1 || size > CATALOG_LIMITS.pageSize
      || totalItems < 0 || totalPages < 0) {
    throw invalidResponse();
  }

  return Object.freeze({
    data: Object.freeze(value.data.map(itemParser)),
    page: Object.freeze({ number, size, totalItems, totalPages }),
  });
}

function invalidResponse() {
  return new CatalogApiError({
    message: "The catalog service returned an invalid response.",
    code: "INVALID_RESPONSE",
  });
}

function parseStrongEtag(response, prefix) {
  const etag = response.headers.get("ETag");
  const match = etag?.match(STRONG_ETAG);
  if (!match || match[1] !== prefix) {
    throw invalidResponse();
  }

  return etag;
}

function assertStrongEtag(etag, prefix) {
  const match = typeof etag === "string" ? etag.match(STRONG_ETAG) : null;
  if (!match || match[1] !== prefix) {
    throw new CatalogValidationError({ ifMatch: "A single strong ETag is required." });
  }

  return etag;
}

function safeFieldErrors(problem) {
  if (!isPlainObject(problem?.errors)) {
    return {};
  }

  return Object.fromEntries(Object.keys(problem.errors)
    .filter((field) => SAFE_ERROR_FIELDS.has(field))
    .map((field) => [field, "The supplied value is invalid."]));
}

async function parseFailure(response) {
  let problem = null;
  try {
    problem = await response.json();
  } catch {
    // Non-JSON errors are deliberately reduced to the status-safe message.
  }

  const code = typeof problem?.code === "string" && KNOWN_CODES.has(problem.code)
    ? problem.code
    : "CATALOG_REQUEST_FAILED";
  const retryAfterHeader = response.headers.get("Retry-After");

  return new CatalogApiError({
    message: STATUS_MESSAGES[response.status] ?? "The catalog request failed.",
    status: response.status,
    code,
    fieldErrors: safeFieldErrors(problem),
    retryAfter: retryAfterHeader && /^\d+$/u.test(retryAfterHeader)
      ? Number.parseInt(retryAfterHeader, 10)
      : null,
  });
}

function queryString(query, type) {
  const parameters = new URLSearchParams();
  const page = query.page ?? 1;
  const pageSize = query.pageSize ?? 25;
  const sort = query.sort ?? "name";
  const direction = query.direction ?? "asc";
  const allowedSorts = type === "materials" ? ["name", "categoryName"] : ["name"];

  if (!Number.isInteger(page) || page < 1) {
    throw new CatalogValidationError({ page: "Must be a positive integer." });
  }
  if (!Number.isInteger(pageSize) || pageSize < 1 || pageSize > CATALOG_LIMITS.pageSize) {
    throw new CatalogValidationError({ pageSize: `Must be between 1 and ${CATALOG_LIMITS.pageSize}.` });
  }
  if (!allowedSorts.includes(sort)) {
    throw new CatalogValidationError({ sort: "Uses an unsupported catalog sort." });
  }
  if (direction !== "asc" && direction !== "desc") {
    throw new CatalogValidationError({ direction: "Must be asc or desc." });
  }
  if (query.search !== undefined && query.search !== null) {
    let search;
    try {
      search = trimCatalogBoundary(query.search);
    } catch {
      throw new CatalogValidationError({ search: "Uses an invalid catalog search value." });
    }
    if (unicodeScalarLength(search) > (type === "materials" ? 200 : 100)) {
      throw new CatalogValidationError({ search: "Uses an invalid catalog search value." });
    }
    if (search.length > 0) {
      parameters.set("search", search);
    }
  }
  if (type === "materials" && query.materialCategoryId !== undefined && query.materialCategoryId !== null) {
    parameters.set("materialCategoryId", validateCategoryId(query.materialCategoryId));
  }

  parameters.set("page", String(page));
  parameters.set("pageSize", String(pageSize));
  parameters.set("sort", sort);
  parameters.set("direction", direction);
  return parameters.toString();
}

function checkedOrigin(origin) {
  const parsed = new URL(origin);
  if (parsed.protocol !== "https:" || parsed.username || parsed.password) {
    throw new Error("Catalog API requests require a trusted HTTPS origin.");
  }
  return parsed.origin;
}

export function createCatalogApi({
  fetchImpl = globalThis.fetch,
  origin = globalThis.location?.origin,
  timeoutMs = DEFAULT_TIMEOUT_MS,
} = {}) {
  if (typeof fetchImpl !== "function" || typeof origin !== "string") {
    throw new Error("Catalog API transport is unavailable.");
  }
  const apiOrigin = checkedOrigin(origin);

  async function request(path, { method = "GET", body, signal } = {}) {
    const timeoutSignal = AbortSignal.timeout(timeoutMs);
    const requestSignal = signal ? AbortSignal.any([signal, timeoutSignal]) : timeoutSignal;
    const headers = { Accept: "application/json" };

    if (body !== undefined) {
      headers["Content-Type"] = "application/json";
    }
    try {
      const response = await fetchImpl(`${apiOrigin}${path}`, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        credentials: "same-origin",
        cache: "no-store",
        redirect: "error",
        signal: requestSignal,
      });
      if (!response.ok) {
        throw await parseFailure(response);
      }
      return response;
    } catch (error) {
      if (error instanceof CatalogApiError || error instanceof CatalogValidationError) {
        throw error;
      }
      if (signal?.aborted) {
        throw signal.reason;
      }
      if (timeoutSignal.aborted) {
        throw new CatalogApiError({ message: "The catalog request timed out.", code: "TIMEOUT" });
      }
      throw new CatalogApiError({ message: "The catalog service could not be reached.", code: "NETWORK_ERROR" });
    }
  }

  async function csrfToken(signal) {
    const response = await request("/api/v1/auth/csrf", { signal });
    let payload;
    try {
      payload = await response.json();
    } catch {
      throw invalidResponse();
    }
    if (!isPlainObject(payload) || typeof payload.requestToken !== "string" || payload.requestToken.length === 0) {
      throw invalidResponse();
    }
    return payload.requestToken;
  }

  async function write(path, method, body, parser, prefix, { etag, signal } = {}) {
    const validatedEtag = etag === undefined ? undefined : assertStrongEtag(etag, prefix);
    const token = await csrfToken(signal);
    const timeoutSignal = AbortSignal.timeout(timeoutMs);
    const requestSignal = signal ? AbortSignal.any([signal, timeoutSignal]) : timeoutSignal;
    const headers = {
      Accept: "application/json",
      "Content-Type": "application/json",
      "X-CSRF-TOKEN": token,
    };
    if (validatedEtag !== undefined) {
      headers["If-Match"] = validatedEtag;
    }

    let response;
    try {
      response = await fetchImpl(`${apiOrigin}${path}`, {
        method,
        headers,
        body: JSON.stringify(body),
        credentials: "same-origin",
        cache: "no-store",
        redirect: "error",
        signal: requestSignal,
      });
    } catch {
      if (signal?.aborted) throw signal.reason;
      if (timeoutSignal.aborted) {
        throw new CatalogApiError({ message: "The catalog request timed out.", code: "TIMEOUT" });
      }
      throw new CatalogApiError({ message: "The catalog service could not be reached.", code: "NETWORK_ERROR" });
    }
    if (!response.ok) throw await parseFailure(response);

    let payload;
    try {
      payload = await response.json();
    } catch {
      throw invalidResponse();
    }
    return Object.freeze({ resource: parser(payload), etag: parseStrongEtag(response, prefix) });
  }

  async function readResource(path, parser, prefix, signal) {
    const response = await request(path, { signal });
    let payload;
    try {
      payload = await response.json();
    } catch {
      throw invalidResponse();
    }
    return Object.freeze({ resource: parser(payload), etag: parseStrongEtag(response, prefix) });
  }

  async function readPage(path, parser, signal) {
    const response = await request(path, { signal });
    let payload;
    try {
      payload = await response.json();
    } catch {
      throw invalidResponse();
    }
    return parsePage(payload, parser);
  }

  return Object.freeze({
    listCategories: (query = {}, signal) => readPage(
      `/api/v1/material-categories?${queryString(query, "categories")}`,
      parseCategory,
      signal,
    ),
    getCategory: (categoryId, signal) => readResource(
      `/api/v1/material-categories/${encodeURIComponent(assertUuid(categoryId, "categoryId"))}`,
      parseCategory,
      "mc-v1",
      signal,
    ),
    createCategory: (input, signal) => write(
      "/api/v1/material-categories",
      "POST",
      normalizeCategoryCreate(input),
      parseCategory,
      "mc-v1",
      { signal },
    ),
    patchCategory: (categoryId, input, etag, current, signal) => write(
      `/api/v1/material-categories/${encodeURIComponent(assertUuid(categoryId, "categoryId"))}`,
      "PATCH",
      normalizeCategoryPatch(input, current),
      parseCategory,
      "mc-v1",
      { etag, signal },
    ),
    listMaterials: (query = {}, signal) => readPage(
      `/api/v1/materials?${queryString(query, "materials")}`,
      parseMaterial,
      signal,
    ),
    getMaterial: (materialId, signal) => readResource(
      `/api/v1/materials/${encodeURIComponent(assertUuid(materialId, "materialId"))}`,
      parseMaterial,
      "m-v1",
      signal,
    ),
    createMaterial: (input, signal) => write(
      "/api/v1/materials",
      "POST",
      normalizeMaterialCreate(input),
      parseMaterial,
      "m-v1",
      { signal },
    ),
    patchMaterial: (materialId, input, etag, current, signal) => write(
      `/api/v1/materials/${encodeURIComponent(assertUuid(materialId, "materialId"))}`,
      "PATCH",
      normalizeMaterialPatch(input, current),
      parseMaterial,
      "m-v1",
      { etag, signal },
    ),
  });
}
