# Material Requests — Branch Delivery Record (Issue #34)

**Status:** IMPLEMENTED ON BRANCH `feature/34-material-requests`, **NOT APPROVED**.
Product decisions MR-D01–MR-D07 are owner-approved. The technical decisions are **PROPOSED** (see [contract §11](../design/MATERIAL_REQUEST_CONTRACT.md#11-implementation-proposal--proposed-technical-decisions-pending-alaa452)) and need independent technical/security/database review by @alaa452 before merge. This record does not close Issue #34, #31 or #50. It does not stand in for human review.

## Scope delivered

| Slice | Result |
| --- | --- |
| Domain / Application | `MaterialRequest` aggregate (DRAFT → PENDING_APPROVAL; editable in DRAFT / MODIFICATION_REQUESTED; duplicate-line guard; non-empty submit), exact `RequestedQuantity` grammar, `mr-v1` aggregate revision, and a service that validates input before any store call. |
| Persistence | Additive migration `20261119064048_AddMaterialRequests`. It adds `material_requests` and `material_request_items` with RESTRICT FKs, status/quantity/unit/specification CHECKs, and `ux_material_request_items_request_material`. The Postgres store uses the documented lock order, and queries use REPEATABLE READ. |
| Catalog detector | Allow-lists `fk_material_request_items_materials` and computes per-Material `EXISTS` references, so referenced Materials become semantically immutable. Unknown inbound FKs still fail closed. |
| API | `GET/POST /projects/{id}/material-requests`, `GET/PATCH /material-requests/{id}`, `POST /material-requests/{id}/items`, `PATCH/DELETE /material-request-items/{id}`, `POST /material-requests/{id}/submit`. It provides strict bodies, mandatory strong `If-Match` after create, `no-store`, concealed 404, and OpenAPI. |
| React Web | Project-scoped list (status filter, paging, create draft) and detail (required date, Catalog picker, exact-string quantities, item edit/remove, confirmed submit). It uses the cookie/CSRF auth transport. Conflicts refresh in the background and keep draft input. |
| Flutter Android | The same list and detail flows over `AuthController.request` (bearer held by the auth owner; no feature token storage). Responses are parsed fail-closed, the date picker is native, and draft input is preserved on conflict. |

**Not delivered (by decision):** `task_id` column/FK and non-null `taskId` (wait for #23), `priority` (no vocabulary), approval/rejection/modification commands and decision history (#35), RFQ sourcing (#36), status PATCH, notes, automatic Task copying.

## Evidence (2026-11-19, local)

| Check | Result |
| --- | --- |
| `dotnet build BuildPro.slnx -c Release` | PASS (0 warnings, 0 errors) |
| Backend unit tests | PASS 194/194 |
| Backend integration tests on an **owned disposable** PostgreSQL 18.6 cluster (private `initdb` data dir, 127.0.0.1:55470, database `buildpro_test_mr34`) | PASS 210/210 (28 new Material Request API tests). No shared or development database was touched. |
| `dotnet ef migrations has-pending-model-changes` | PASS (no pending changes) |
| Web `npm run check` (oxlint, node tests, build) | PASS (81 node tests; lint warnings are only those already on `main`) |
| Web `npm run test:browser` (Playwright, synthetic fixtures) | PASS 93/93 (12 new). Ran with local Google Chrome via `PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH` because Playwright's pinned Chromium is not installed on this workstation. |
| Flutter `flutter analyze` | PASS (no issues) |
| Flutter `flutter test` | PASS 189/189 (12 new) |
| Real trusted-HTTPS Web live run | NOT RUN (CI-only) |
| Android emulator integration test | NOT RUN. No Material Request `integration_test` was added yet. |
| Upgrade-path migration on a database holding prior data | NOT RUN separately. The fresh migration ran on the disposable database. |
| Concurrent submit/edit race tests | NOT RUN as a dedicated stress test. Stale-revision (412) handling is covered. |

## Review checklist for @alaa452

1. Accept, amend or reject each PROPOSED row in contract §11. Pay particular attention to the aggregate ETag scope, the lock order, the Catalog detector change, the `taskId`/`priority` staging, and the specification policy.
2. Confirm the error precedence and codes against the Project API conventions.
3. Confirm that the #35 handoff (reuse of the lock order and revision; atomic status plus decision) is acceptable.
4. Require exact-head CI, including the live HTTPS jobs, before human-only merge.
