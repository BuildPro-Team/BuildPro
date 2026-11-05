import assert from "node:assert/strict";
import test from "node:test";

import { CatalogApiError, createCatalogApi } from "./catalogApi.js";
import { CatalogValidationError } from "./catalogValidation.js";

const ORIGIN = "https://localhost:5173";
const CATEGORY_ID = "0199f2cf-5a5a-7abc-8def-0123456789ab";
const MATERIAL_ID = "0199f2d0-6b6b-7abc-8def-0123456789ab";
const CATEGORY_ETAG = '"mc-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"';
const MATERIAL_ETAG = '"m-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"';

const category = Object.freeze({ materialCategoryId: CATEGORY_ID, name: "Stone" });
const material = Object.freeze({
  materialId: MATERIAL_ID,
  materialCategoryId: CATEGORY_ID,
  materialCategoryName: "Stone",
  name: "Limestone",
  defaultUnit: "kg",
  specification: null,
});

function jsonResponse(body, { status = 200, headers = {} } = {}) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", ...headers },
  });
}

test("encodes list query, pagination and category filtering", async () => {
  const calls = [];
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async (url, options) => {
      calls.push({ url, options });
      return jsonResponse({ data: [material], page: { number: 2, size: 10, totalItems: 11, totalPages: 2 } });
    },
  });

  const result = await api.listMaterials({
    search: "steel & stone",
    materialCategoryId: CATEGORY_ID,
    page: 2,
    pageSize: 10,
    sort: "categoryName",
    direction: "desc",
  });

  assert.equal(result.data[0].materialId, MATERIAL_ID);
  assert.deepEqual(result.page, { number: 2, size: 10, totalItems: 11, totalPages: 2 });
  const url = new URL(calls[0].url);
  assert.equal(url.searchParams.get("search"), "steel & stone");
  assert.equal(url.searchParams.get("materialCategoryId"), CATEGORY_ID);
  assert.equal(url.searchParams.get("page"), "2");
  assert.equal(url.searchParams.get("pageSize"), "10");
  assert.equal(url.searchParams.get("sort"), "categoryName");
  assert.equal(url.searchParams.get("direction"), "desc");
  assert.equal(calls[0].options.credentials, "same-origin");
});

test("parses successful Category list and Material detail operations", async () => {
  const calls = [];
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async (url, options) => {
      calls.push({ url, options });
      if (url.includes("/api/v1/material-categories?")) {
        return jsonResponse({
          data: [category],
          page: { number: 1, size: 25, totalItems: 1, totalPages: 1 },
        });
      }
      return jsonResponse(material, { headers: { ETag: MATERIAL_ETAG } });
    },
  });

  const categories = await api.listCategories();
  const detail = await api.getMaterial(MATERIAL_ID);

  assert.deepEqual(categories.data[0], category);
  assert.deepEqual(detail.resource, material);
  assert.equal(detail.etag, MATERIAL_ETAG);
  for (const call of calls) {
    assert.equal(Object.hasOwn(call.options.headers, "Cookie"), false);
    assert.equal(Object.hasOwn(call.options.headers, "Authorization"), false);
    assert.equal(call.options.credentials, "same-origin");
  }
});

test("validates list envelopes and resource DTOs", async () => {
  const malformedPage = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async () => jsonResponse({ data: [category], page: { number: 0, size: 25, totalItems: 1, totalPages: 1 } }),
  });
  await assert.rejects(malformedPage.listCategories(), (error) => error.code === "INVALID_RESPONSE");

  const malformedResource = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async () => jsonResponse(
      { ...material, materialId: "not-a-guid" },
      { headers: { ETag: MATERIAL_ETAG } },
    ),
  });
  await assert.rejects(malformedResource.getMaterial(MATERIAL_ID), (error) => error.code === "INVALID_RESPONSE");
});

test("detail reads preserve the strong response ETag", async () => {
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async () => jsonResponse(category, { headers: { ETag: CATEGORY_ETAG } }),
  });
  const result = await api.getCategory(CATEGORY_ID);
  assert.deepEqual(result.resource, category);
  assert.equal(result.etag, CATEGORY_ETAG);
});

test("writes bootstrap CSRF and use same-origin cookie transport", async () => {
  const calls = [];
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async (url, options) => {
      calls.push({ url, options });
      if (url.endsWith("/api/v1/auth/csrf")) return jsonResponse({ requestToken: "csrf-token" });
      return jsonResponse(category, { status: 201, headers: { ETag: CATEGORY_ETAG } });
    },
  });

  const result = await api.createCategory({ name: " Stone " });
  assert.equal(result.etag, CATEGORY_ETAG);
  assert.equal(calls.length, 2);
  assert.equal(calls[0].url, `${ORIGIN}/api/v1/auth/csrf`);
  assert.equal(calls[0].options.credentials, "same-origin");
  assert.equal(calls[1].options.credentials, "same-origin");
  assert.equal(calls[1].options.headers["X-CSRF-TOKEN"], "csrf-token");
  assert.equal(calls[1].options.body, JSON.stringify({ name: "Stone" }));
});

test("PATCH sends exactly one strong If-Match and preserves conditional payload semantics", async () => {
  const calls = [];
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async (url, options) => {
      calls.push({ url, options });
      if (url.endsWith("/api/v1/auth/csrf")) return jsonResponse({ requestToken: "csrf-token" });
      return jsonResponse({ ...material, specification: null }, {
        headers: { ETag: '"m-v1.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"' },
      });
    },
  });

  await api.patchMaterial(MATERIAL_ID, { specification: null }, MATERIAL_ETAG, { ...material, specification: "ASTM" });
  assert.equal(calls[1].options.headers["If-Match"], MATERIAL_ETAG);
  assert.equal(calls[1].options.body, JSON.stringify({ specification: null }));

  for (const invalid of ["*", "W/\"weak\"", '"one", "two"', "unquoted"]) {
    await assert.rejects(
      api.patchMaterial(MATERIAL_ID, { name: "New" }, invalid, material),
      CatalogValidationError,
    );
  }
});

test("supports Material POST and Category PATCH with their resource-bound ETags", async () => {
  const calls = [];
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async (url, options) => {
      calls.push({ url, options });
      if (url.endsWith("/api/v1/auth/csrf")) return jsonResponse({ requestToken: "csrf-token" });
      if (url.endsWith("/api/v1/materials")) {
        return jsonResponse(material, { status: 201, headers: { ETag: MATERIAL_ETAG } });
      }
      return jsonResponse({ ...category, name: "Aggregate" }, {
        headers: { ETag: '"mc-v1.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"' },
      });
    },
  });

  const created = await api.createMaterial({
    materialCategoryId: CATEGORY_ID,
    name: " Limestone ",
    defaultUnit: " kg ",
  });
  const patched = await api.patchCategory(
    CATEGORY_ID,
    { name: "Aggregate" },
    CATEGORY_ETAG,
    category,
  );

  assert.equal(created.resource.materialId, MATERIAL_ID);
  assert.equal(created.etag, MATERIAL_ETAG);
  assert.equal(patched.resource.name, "Aggregate");
  assert.equal(calls[1].options.body, JSON.stringify({
    materialCategoryId: CATEGORY_ID,
    name: "Limestone",
    defaultUnit: "kg",
    specification: null,
  }));
  assert.equal(calls[3].options.headers["If-Match"], CATEGORY_ETAG);
});

test("does not call the network for empty or normalized no-op PATCH", async () => {
  let calls = 0;
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async () => { calls += 1; return jsonResponse({}); },
  });
  assert.throws(() => api.patchCategory(CATEGORY_ID, {}, CATEGORY_ETAG, category), CatalogValidationError);
  assert.throws(
    () => api.patchCategory(CATEGORY_ID, { name: " \u3000Stone" }, CATEGORY_ETAG, category),
    CatalogValidationError,
  );
  assert.equal(calls, 0);
});

test("maps approved HTTP errors without exposing server detail", async () => {
  const statuses = [400, 401, 403, 404, 409, 412, 413, 415, 422, 428, 503];
  const actualCodes = new Map([
    [412, "CATALOG_PRECONDITION_FAILED"],
    [413, "CATALOG_REQUEST_TOO_LARGE"],
    [415, "CATALOG_UNSUPPORTED_MEDIA_TYPE"],
  ]);
  for (const status of statuses) {
    const marker = `secret-${status}`;
    const actualCode = actualCodes.get(status) ?? "UNKNOWN_INTERNAL_CODE";
    const api = createCatalogApi({
      origin: ORIGIN,
      fetchImpl: async () => jsonResponse({
        status,
        title: marker,
        detail: marker,
        code: actualCode,
        errors: { name: [marker], internalSql: [marker] },
      }, { status }),
    });

    await assert.rejects(api.listCategories(), (error) => {
      assert.ok(error instanceof CatalogApiError);
      assert.equal(error.status, status);
      assert.equal(error.message.includes(marker), false);
      assert.equal(JSON.stringify(error.fieldErrors).includes(marker), false);
      assert.equal(Object.hasOwn(error.fieldErrors, "internalSql"), false);
      assert.equal(error.code, actualCodes.get(status) ?? "CATALOG_REQUEST_FAILED");
      return true;
    });
  }
});

test("reports network and timeout failures safely", async () => {
  const networkApi = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async () => { throw new Error("socket contained a secret"); },
  });
  await assert.rejects(
    networkApi.listCategories(),
    (error) => error.code === "NETWORK_ERROR" && !error.message.includes("secret"),
  );

  const timeoutApi = createCatalogApi({
    origin: ORIGIN,
    timeoutMs: 5,
    fetchImpl: async (_url, { signal }) => new Promise((_resolve, reject) => {
      signal.addEventListener("abort", () => reject(signal.reason), { once: true });
    }),
  });
  await assert.rejects(timeoutApi.listCategories(), (error) => error.code === "TIMEOUT");
});

test("preserves caller cancellation for GET requests", async () => {
  const controller = new AbortController();
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async (_url, { signal }) => new Promise((_resolve, reject) => {
      signal.addEventListener("abort", () => reject(signal.reason), { once: true });
    }),
  });
  const request = api.getMaterial(MATERIAL_ID, controller.signal);
  controller.abort(new DOMException("cancelled", "AbortError"));
  await assert.rejects(request, (error) => error.name === "AbortError");
});

test("rejects insecure origins and invalid response ETags", async () => {
  assert.throws(() => createCatalogApi({ origin: "http://localhost:5173", fetchImpl: async () => {} }));
  const api = createCatalogApi({
    origin: ORIGIN,
    fetchImpl: async () => jsonResponse(category, { headers: { ETag: 'W/"weak"' } }),
  });
  await assert.rejects(api.getCategory(CATEGORY_ID), (error) => error.code === "INVALID_RESPONSE");
});
