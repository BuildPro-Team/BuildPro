# Material Catalog React Web — Engineering Knowledge Pack

Issue [#21](https://github.com/BuildPro-Team/BuildPro/issues/21), parent [#12](https://github.com/BuildPro-Team/BuildPro/issues/12), owner `Ahmad501-ai`; reviewer `alaa452`. This document describes the React Web slice only. The merged Material Catalog backend and [SEC-08](../architecture/SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog) remain authoritative. Flutter was delivered later through PR #29 and is documented in the separate [Flutter Knowledge Pack](MATERIAL_CATALOG_FLUTTER.md).

## Implemented result and architecture

The authenticated React workspace now offers a responsive Material Catalog for eligible users. It supports material/category browsing, search, category filtering, allowlisted server sorting, pagination, details, and Procurement Officer create/edit flows. It adds no router, runtime dependency, backend production behavior, migration, database table, `DELETE`, or `SupplierMaterial` workflow.

| Responsibility | Main files |
| --- | --- |
| Authenticated navigation and effective-role projection | [App.jsx](../../web/src/app/App.jsx), [AppLayout.jsx](../../web/src/layouts/AppLayout.jsx), [catalogViewModel.js](../../web/src/features/material-management/catalogViewModel.js) |
| API boundary and response validation | [catalogApi.js](../../web/src/features/material-management/catalogApi.js) |
| Unicode/DTO/PATCH validation | [catalogValidation.js](../../web/src/features/material-management/catalogValidation.js), [catalogFormModel.js](../../web/src/features/material-management/catalogFormModel.js) |
| Browse, request lifecycle and editor ownership | [MaterialCatalogPage.jsx](../../web/src/features/material-management/MaterialCatalogPage.jsx) |
| Accessible create/edit forms | [CatalogEditor.jsx](../../web/src/features/material-management/CatalogEditor.jsx) |
| Feature styling | [materialCatalog.css](../../web/src/features/material-management/materialCatalog.css) |
| Unit and mocked rendered tests | `web/src/features/material-management/*.test.js`, [catalog.spec.js](../../web/e2e/catalog.spec.js) |
| Real HTTPS test and isolated runner | [catalog.live.spec.js](../../web/e2e/catalog.live.spec.js), [live config](../../web/playwright.live.config.js), [CI workflow](../../.github/workflows/ci.yml), [fixture](../../scripts/client-auth-fixture/Program.cs) |

The data flow is `AuthenticationGate → App/AppLayout → MaterialCatalogPage → catalogApi → /api/v1 → merged ASP.NET Core backend → PostgreSQL`. React provides usability hints and safe state transitions; the backend remains the authorization, validation, uniqueness, and concurrency authority.

## API and authentication contract

`catalogApi` validates HTTPS same-origin configuration, uses `credentials: 'same-origin'`, applies bounded timeouts/cancellation, validates DTO/page envelopes, and sanitizes non-success responses. It implements exactly the eight merged operations:

1. `GET /api/v1/material-categories`
2. `GET /api/v1/material-categories/{categoryId}`
3. `POST /api/v1/material-categories`
4. `PATCH /api/v1/material-categories/{categoryId}`
5. `GET /api/v1/materials`
6. `GET /api/v1/materials/{materialId}`
7. `POST /api/v1/materials`
8. `PATCH /api/v1/materials/{materialId}`

Each unsafe request obtains a fresh antiforgery token from `/api/v1/auth/csrf` and sends `X-CSRF-TOKEN`; the HttpOnly session cookie is never read or persisted by JavaScript. Writes are never retried automatically. GET requests and obsolete UI work are abortable. A `401` returns control to existing session revalidation rather than changing Authentication internals.

Strong resource-specific `ETag` values are retained from detail/create responses. PATCH sends exactly one current `If-Match`. Local dirty-field construction preserves omitted fields versus explicit `null` for `specification` and rejects normalized no-op updates. A `412` or `428` offers an explicit refresh of the latest representation/ETag while preserving the draft; it never silently overwrites or resubmits.

## Authorization and lifecycle

The UI projects current server-returned roles according to SEC-08:

| Effective role | Browse | Create/edit |
| --- | --- | --- |
| `MANAGER` | Yes | No |
| `SITE_ENGINEER` | Yes | No |
| `PROCUREMENT_OFFICER` | Yes | Yes |
| `SUPPLIER` | Yes | No |
| `SYSTEM_ADMINISTRATOR` alone | No implicit access | No implicit access |

Multi-role users retain the union allowed by SEC-08, but client controls never grant backend authority. Session revalidation closes an editor and cancels supported pending work when management permission is lost. Late responses cannot restore private/editor state. Losing all browse roles clears catalog content and cancels outstanding reads; retaining a read role leaves the catalog read-only. An already-sent write may still have reached the backend, so the UI does not claim cancellation guarantees rollback.

## Validation, category options, errors and accessibility

Client validation follows the merged contract while leaving the server authoritative: approved boundary trimming; Unicode scalar-value counting; category name 100, material name 200, default unit 32, and nullable specification 2000 scalars; required UUID category; embedded NUL and invalid surrogate rejection; and C0/C1 control rejection for default unit. HTML `maxLength` is deliberately not used because it counts UTF-16 code units and would reject valid astral Unicode prematurely. Input is never silently truncated.

Material forms require a complete category option set. Pages are fetched sequentially within backend limits, published only after every page succeeds, and guarded against stale/aborted responses. Loading, true-empty, failure, retry, and successful recovery are distinct. Later-page failure never advertises partial options as complete; retry preserves the material draft.

Safe UI states cover `400`, `401`, `403`, `404`, `409`, `412`, `413`, `415`, `422`, `428`, `503`, malformed responses, network failures, cancellation, and timeout. Raw ProblemDetails text is not rendered. Recoverable errors preserve input and do not close the editor or duplicate submissions.

Forms use explicit stable labels/IDs, `aria-describedby`, `aria-invalid`, required semantics, status/alert regions, keyboard-operable controls, first-invalid-field focus, server-error focus, and focus restoration after cancel/save where the target remains mounted. Role loss, logout, navigation, and unmount guards prevent focus or late state updates to detached/private UI.

## Test architecture and current evidence

| Layer | Purpose | Current evidence |
| --- | --- | --- |
| Node unit tests | Adapter, envelopes, errors, validation, Unicode, PATCH/no-op, view-model roles and strict live-test ETag matching | **Executed locally 2026-10-28: 49/49 passed** |
| Mocked Playwright | Rendered Authentication/Catalog journeys, accessibility, revocation, category loading, HTTP recovery | **Executed locally 2026-10-28 with installed Chrome: 52/52 passed; exit 0** |
| Vite production build | Compilation/bundling | **Executed locally 2026-10-28: passed** |
| Real HTTPS Playwright | Real cookie/CSRF, eight operations, ETags/conflicts, SEC-08 reads/denials, search/filter/sort/pagination | **GitHub Actions 2026-10-28: 5/5 passed against PostgreSQL 18 and verified Chromium HTTPS** |

The verified feature revision is [`05bf545d3ea941cea2b1fdd9478fa4e8d2cabc17`](https://github.com/BuildPro-Team/BuildPro/commit/05bf545d3ea941cea2b1fdd9478fa4e8d2cabc17). [BuildPro CI run 40689392420](https://github.com/BuildPro-Team/BuildPro/actions/runs/40689392420) completed Backend, Web, and Web Material Catalog Live HTTPS successfully; its Mobile Android integration remained **IN PROGRESS** at the last evidence check. [AI Setup run 40689392506](https://github.com/BuildPro-Team/BuildPro/actions/runs/40689392506) completed successfully. This is not evidence that the still-running Mobile check passed.

The live job uses a PostgreSQL 18 service database named `buildpro_test_clients18`, verifies the service-container identity/owner/version/data directory through the existing guarded fixture, applies existing migrations, and seeds only random `@buildpro.test` identities plus disposable categories/materials. Roles cover Manager, Site Engineer, Procurement Officer, Supplier, System Administrator, and a Manager/Procurement multi-role user. The fixture refuses a nonempty database and remains restricted to GitHub Actions; it must not be invoked locally by spoofing its guards.

The job generates a one-day private CA/server certificate, verifies its chain, validity and `localhost` hostname, imports only that disposable CA into Chromium's Linux NSS trust database, and serves Web/API over HTTPS without certificate-verification bypasses. Run 40689392420 proved successful Chromium navigation, then removed the OS/NSS trust entry and stopped the owned API process in always-run cleanup. Fixture files are owner-only. Credential-bearing traces, screenshots, and video are disabled. Assertions retain only safe cookie metadata and safe request booleans; they do not collect session values, passwords, CSRF tokens, Authorization headers, or full request headers.

The mocked suite is not real integration evidence. The five passing live scenarios separately verify real HttpOnly cookie authentication and revocation, CSRF-protected POST/PATCH, strong resource-specific ETag/`If-Match` handling and stale-write protection, catalog reads/search/filter/sort/pagination, and server-authoritative SEC-08 reads and write denials. Flutter Material Catalog remained outside this React PR and was delivered later through PR #29; post-merge combined evidence is recorded in the [final delivery report](MATERIAL_CATALOG_DELIVERY.md).

## Known boundaries and review gates

- Real HTTPS E2E passed 5/5 in run 40689392420, but the same commit's Mobile job remains in progress; final all-checks CI evidence is therefore pending.
- The existing `useApiHealth.js` Oxlint warning predates this feature and is not expanded here.
- The UI design system remains PROPOSED; this implementation reuses existing tokens without claiming formal approval.
- No `DELETE`, SupplierMaterial, offline writes, React router, Flutter catalog, backend production code, or database schema change is included.
- Issue #21 and parent #12 must remain open for the separately delivered Flutter work and complete end-to-end evidence.
- Required GitHub checks and `alaa452` review must pass before any human merge.

## Graduation-defense questions

1. **Why is UI role handling not sufficient authorization?** The UI only improves usability. Every GET/POST/PATCH reaches the merged backend, which validates the current server session and SEC-08 role; live tests also submit direct forbidden writes for read-only roles.
2. **Why count Unicode scalar values instead of JavaScript string length or HTML `maxLength`?** JavaScript/HTML length counts UTF-16 code units, so astral characters count twice. Iterating Unicode scalars matches the backend contract and prevents rejecting valid names or truncating user input.
3. **How are concurrent edits prevented from silently overwriting data?** Detail/create captures a strong resource-bound ETag, PATCH requires that exact `If-Match`, and stale/missing preconditions produce reconciliation UI without automatic replay.
4. **Why load every category page before enabling a material write?** Material creation/moves need a complete valid choice set. Publishing partial pages as complete could hide a valid category or cause a wrong selection; the UI therefore fails the whole option load closed and offers retry while preserving the draft.
5. **How is CSRF different from authentication here?** The HttpOnly cookie authenticates the browser session, while a fresh identity-bound antiforgery token authorizes the unsafe browser request context. SameSite is defense in depth, not a replacement for CSRF validation.
6. **What do the tests prove, and what remains unproved?** Unit and mocked browser tests prove client contracts and rendered lifecycles locally. The completed GitHub Actions live job proves five Web scenarios against the real HTTPS ASP.NET Core/PostgreSQL 18 fixture, including cookie/CSRF, ETag concurrency and SEC-08. Later post-merge CI proves combined Web and Flutter Catalog jobs; manual cross-device UX inspection remains separate evidence.
