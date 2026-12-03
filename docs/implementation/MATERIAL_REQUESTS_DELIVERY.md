# Material Requests — Branch Delivery Record (Issue #34)

**Status:** IMPLEMENTED ON BRANCH `feature/34-material-requests` (Draft PR #54), **NOT APPROVED**.
Product decisions MR-D01–MR-D07 are owner-approved. The technical decisions are **PROPOSED** (see [contract §11](../design/MATERIAL_REQUEST_CONTRACT.md#11-implementation-proposal--proposed-technical-decisions-pending-alaa452)) and need independent technical/security/database review by @alaa452 before merge. This record does not close Issue #34, #31 or #50. It does not stand in for human review.

## Scope delivered

| Slice | Result |
| --- | --- |
| Domain / Application | `MaterialRequest` aggregate (DRAFT → PENDING_APPROVAL; editable in DRAFT / MODIFICATION_REQUESTED; duplicate-line guard; non-empty submit), exact `RequestedQuantity` grammar, `mr-v1` aggregate revision, and a service that validates input before any store call. |
| Persistence | Additive migration `20261119064048_AddMaterialRequests` plus forward-only correction `20261119133243_CorrectMaterialRequestQuantityScale`. They create `material_requests` and `material_request_items` with RESTRICT FKs, status/quantity/unit/specification CHECKs (quantity scale checked with `scale(q) <= 3`), and `ux_material_request_items_request_material`. The Postgres store uses the documented lock order, and queries use REPEATABLE READ. |
| Catalog detector | Allow-lists `fk_material_request_items_materials` and computes per-Material `EXISTS` references, so referenced Materials become semantically immutable. Unknown inbound FKs still fail closed. |
| API | `GET/POST /projects/{id}/material-requests`, `GET/PATCH /material-requests/{id}`, `POST /material-requests/{id}/items`, `PATCH/DELETE /material-request-items/{id}`, `POST /material-requests/{id}/submit`. It provides strict bodies, mandatory strong `If-Match` after create, `no-store`, concealed 404, the documented error precedence, and OpenAPI with closed request schemas. |
| React Web | Project-scoped list (status filter, paging, create draft) and detail (required date, Catalog picker, exact-string quantities, item edit/remove, confirmed submit). It uses the cookie/CSRF auth transport. Conflicts refresh in the background and keep draft input. |
| Flutter Android | The same list and detail flows over `AuthController.request` (bearer held by the auth owner; no feature token storage). Responses are parsed fail-closed, the native date picker covers the whole representable date range, and draft input is preserved on conflict. |

**Not delivered (by decision):** `task_id` column/FK and non-null `taskId` (wait for #23), `priority` (no vocabulary), approval/rejection/modification commands and decision history (#35), RFQ sourcing (#36), status PATCH, notes, automatic Task copying.

## PR #54 review corrections (2026-11-19)

| Finding | Root cause | Correction | Regression evidence |
| --- | --- | --- | --- |
| F54-01 quantity precision | The column is an unconstrained `numeric`, so PostgreSQL keeps the written scale (`1.0000` has scale 4). The CHECK `q = round(q, 3)` compares numerically (`1.0000 = 1.000`) and accepted it; `RequestedQuantity.FromStored` used the same equality. | CHECK now `q > 0 AND q < 1e15 AND scale(q) <= 3` via a forward-only migration; `FromStored` checks `decimal.Scale`. | Direct SQL UPDATE and INSERT: `1`, `1.5`, `1.234`, `0.001`, `1.000`, `999999999999999.999` accepted with exact text round-trip; `1.0000`, `1.2345`, `0.0010`, `0`, `0.000`, `-1`, `-0.5`, 16-digit integers, `NaN`, `±Infinity` rejected by `ck_material_request_items_quantity`. Unit tests for over-scaled stored values. |
| F54-02 Flutter date range | `showDatePicker` was bounded to 5 years back and 10 years ahead, which the contract never set. A stored date outside that window also broke the picker's `initialDate` assertion, and the display used `formatMediumDate`, which omits the year. | Bounds are the representable wire range `0001-01-01`–`9999-12-31`. Stored dates are parsed from their components (no time-zone conversion). The display uses `formatShortDate`, which shows the year. | Widget tests choose historical (1999), current, future (2090), earliest (0001-01-01) and latest (9999-12-31) dates, and change a stored 2001 date; a unit test checks date-only parsing. |
| F54-03 error precedence | The body resource filter ran before the controller checked `If-Match`, and the service's 422 checks ran before the store's concealment, so an out-of-scope caller could get 400/413/415/422 instead of 404. In the store, Project-not-ACTIVE 409 preceded 412, and the Catalog existence 422 followed 412. | `MaterialRequestWriteAttribute` (resource filter, order −1) resolves scope through `IMaterialRequestStore.AuthorizeWriteAsync`, which shares `ResolveAsync`/`AccessAsync` with the locked command, then validates `If-Match`, and only then runs the query guard, body filter and model binding. The locked command re-checks access, then Catalog 422 → 412 → 409. | Tests for anonymous, policy-denied (Manager, Procurement, Supplier, Admin), out-of-scope (non-member, other tenant), nonexistent and non-UUID targets, and in-scope non-originators. Each is combined with every header/body defect (malformed JSON, oversized, wrong media type, invalid fields, stale tag), followed by the full originator precedence chain. Exact status and code are asserted. |

## Evidence (2026-11-19, local)

| Check | Result |
| --- | --- |
| `dotnet restore` / `dotnet build backend/BuildPro.slnx -c Release` | PASS (0 warnings, 0 errors) |
| Backend unit tests | PASS 203/203 |
| Backend integration tests on an **owned disposable** PostgreSQL 18.6 cluster (private `initdb` data dir, 127.0.0.1:55470, database `buildpro_test_mr34`, plus two `buildpro_test_mr34_upgrade_*` databases that the tests create and drop) | PASS 223/223 (41 Material Request tests). No shared or development database was touched. |
| `dotnet ef migrations has-pending-model-changes` | PASS (no pending changes) |
| Migration upgrade path | PASS. (1) A database at `AddProjectManagement` holding organizations, roles, users, user roles, a Project with a member, a category and a Material was migrated to head. Per-table row counts and full-row digests were identical before and after. The history equals the assembly's migrations, nothing is pending, and the expected PK/FK/CHECK constraints and unique index exist. RESTRICT FKs protect the pre-existing rows. (2) A database at `AddMaterialRequests` holding a `1.0000` quantity: the correction fails with a check violation, is not recorded, the original CHECK stays and the data is unchanged. After explicit remediation it applies. |
| Concurrency (deterministic: separate connections hold row locks, and tests wait on `pg_stat_activity` lock waiters, not on timing) | PASS. Submit vs add-item with the same revision: exactly one wins, the other gets 412; a submitted request never gains a line. Two identical Material additions: one 201, one 412, one row. A raw concurrent insert below the API gets `ux_material_request_items_request_material`. A Catalog mutation in flight makes the line wait and snapshot the committed unit. A reference insertion in flight makes the Catalog rename wait and then return `MATERIAL_REFERENCED_IMMUTABLE`. |
| HTTP 413 | PASS. Exactly 16 384 bytes is accepted. 16 385 bytes with Content-Length is rejected before reading. A chunked 64 MiB stream with no Content-Length is rejected after at most the limit plus transport buffering (less than 1 MiB pulled), on the create and item endpoints. |
| OpenAPI | PASS. All 8 operations: routes, typed UUID path parameters, response codes, cookie(+CSRF)/bearer security, required `If-Match` on exactly the 5 post-create mutations, ETag/Location/Cache-Control headers, list pagination and status enum. Request schemas are closed and list their required fields, quantity pattern, date format and specification length; response schemas list their fields and status enum. |
| Role revocation (MR-D02) | PASS. Removing `SITE_ENGINEER` revokes the user's sessions (401). In a new session a dual-role member keeps Procurement read access but writes get 403. A Site-Engineer-only member loses read and write access (403). With stale claims, the store itself denies under its locks (Forbidden in scope, NotFound when no longer a reader). Membership is unchanged and nothing is written. Membership removal is a separate test. |
| Web `npm ci`, `npm run lint`, `npm test`, `npm run build` | PASS (81 node tests; the 2 lint warnings already exist on `main`) |
| Web `npm run test:browser` (Playwright, synthetic fixtures) | PASS 93/93. Ran with local Google Chrome via `PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH` because Playwright's pinned Chromium is not installed on this workstation. |
| Flutter `flutter pub get`, `flutter analyze` | PASS (no issues) |
| Flutter `flutter test` | PASS 196/196 (19 Material Request tests) |
| Real trusted-HTTPS Web live run for Material Requests | **IMPLEMENTED, NOT RUN in a browser.** `web/e2e/material-requests.live.spec.js` and CI job `web-material-requests-live` are in place (see below). Chromium on this Windows workstation trusts only the OS certificate store, and changing it would be a machine-wide trust change, so the browser run is CI-only. The branch is not pushed, so it has **not run in GitHub Actions**. |
| Android emulator integration test over real HTTPS | **IMPLEMENTED, BLOCKED locally.** `mobile/integration_test/material_requests_e2e_test.dart` and CI job `mobile-material-requests-live` are in place. The local emulator could not start: the AVD needs 4 GB of commit charge and about 2.5 GB was free. It has **not run in GitHub Actions**. |
| Real-HTTPS contract smoke for both transports (local, uncommitted script) | **EXECUTED LOCALLY, PASS 11/11.** The unchanged `ClientAuthFixture` seeder ran on an owned disposable `buildpro_test_clients18` database. The real API was served over HTTPS with a disposable CA (SAN `localhost`, `127.0.0.1`, `10.0.2.2`), and the Web Vite TLS proxy ran on `localhost:55519`. Node verified the CA and hostname throughout. The smoke replayed every API call and status code both specs rely on: setup, session cookie attributes, draft, items, edit, remove, 412/428, submit, 409, missing CSRF 400, scope 404/403/401, and the Bearer create/stale/submit, other-Project 404 and revoked-bearer 401. The OS trust store alone rejected the certificate and a wrong hostname was rejected. No password or cookie value appeared in the backend or proxy logs. Everything created was dropped afterwards. This is API evidence, not browser or device evidence. |
| Docker Local Stack | **NOT RUN.** Run 44521020759 failed fetching Ubuntu packages from `archive.ubuntu.com:80` in the backend runtime image's `apt-get install curl`. No Docker change was made: APT already verifies signed Release files over HTTP, and HTTPS would reach the same host, so it would not address a runner connectivity failure. The run logs could not be inspected from this workstation. |

## Live HTTPS integration (Web and Android)

**Environment.** Both jobs reuse the Material Catalog live infrastructure unchanged:
- **Database:** a fresh `postgres:18` service per job (`buildpro_test_clients18`, `127.0.0.1:55418`).
- **Fixture:** `scripts/client-auth-fixture/start.py` proves the container, owner and data directory, and seeds synthetic `@buildpro.test` accounts with random 32-byte passwords plus 30 Catalog materials.
- **Certificates:** it generates a one-day disposable CA and a server certificate with SANs `localhost`, `127.0.0.1` and `10.0.2.2`, verified with `openssl -x509_strict`.
- **API:** the real API runs over HTTPS on `127.0.0.1:55518`.
- **Projects:** the tests create their own Projects through the real Project API as the Manager (one Project with the Site Engineer as a member, one without), so no extra seeder is needed and runs cannot interfere with each other.
- **Cleanup:** `stop.py` runs with `if: always()`.

| | Web (`web-material-requests-live`) | Android (`mobile-material-requests-live`) |
| --- | --- | --- |
| Test | `web/e2e/material-requests.live.spec.js` via `npm run test:material-requests-live` (`playwright.material-requests.live.config.js`) | `mobile/integration_test/material_requests_e2e_test.dart` via `BUILDPRO_ANDROID_SUITE=material-requests run_android.py` |
| Topology | Chromium → Vite preview `https://localhost:55519` (disposable cert) → CA-verifying proxy → API | API 35 x86_64 emulator → `https://10.0.2.2:55518` (host loopback; SAN match) |
| Trust | CA added to the system store and the Chromium NSS DB for the job only, then removed; `ignoreHTTPSErrors: false` | `SecurityContext(withTrustedRoots: false)` trusting only the disposable CA in the auth-owned client; no `badCertificateCallback`, no cleartext |
| Auth | Real `__Host-` session cookie (Secure, HttpOnly, SameSite=Lax) + `X-CSRF-TOKEN`; no JS-readable session | Bearer issued to `AuthController` / `DeviceCredentialStore`; the feature calls `AuthController.request` |
| Scenarios | Login; Projects → Project → Material Requests; draft; listed; detail; add 2 Catalog items; edit quantity and specification; remove; persisted read-back; concurrent change → 412, input kept, deliberate retry; 412/428 at the API; submit → Pending approval; 409 after submit; every UI write carries CSRF, no Authorization, strong `mr-v1` `If-Match`; missing CSRF → 400 with nothing created; non-member Project 404 (API and UI); non-member Procurement 404; Manager read-only and 403 on write; Supplier 403; anonymous 401 | Same flow through the native UI (Projects, Material Requests, Catalog picker, item edit/remove, stale input kept, submit), plus API checks for 412, 409, other-Project 404 (API and UI), revoked-bearer replay 401, non-member Procurement 404, Manager read and 403 write, Supplier 403 |

Each suite fails if its fixture is missing; neither skips. Playwright refuses to load the spec without the owner-only fixture file, and the Dart test asserts every define. The mocked browser suite now ignores `*.live.spec.js`.

## Remaining before merge

1. Run `web-material-requests-live` and `mobile-material-requests-live` on the exact PR head in GitHub Actions. Both are implemented and neither has run yet.
2. A successful Docker Local Stack run on the exact head, or an explicit owner decision that it is not a gate for #34.
3. Confirmation of the Issue #31 closure reason (see contract §11).
4. Independent review of every PROPOSED row in contract §11.

## Review checklist for @alaa452

1. Accept, amend or reject each PROPOSED row in contract §11. Pay particular attention to the aggregate ETag scope, the lock order, the Catalog detector change, the `taskId`/`priority` staging, the specification policy, the quantity CHECK and the error-precedence implementation.
2. Confirm the error precedence and codes against the Project API conventions, including the placement of the in-scope non-originator 403 at the concealment step.
3. Confirm that the #35 handoff (reuse of the lock order and revision; atomic status plus decision) is acceptable.
4. Require exact-head CI, including the live HTTPS jobs, before human-only merge.
